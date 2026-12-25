using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Shipping;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Asked before goods leave. Null lets them go.</summary>
public interface IDeliveryCredit { Task<Error> Refused(FinanceDeliveryKind kind, Guid id); }

/// <summary>
/// The only link from dispatch to credit. It works on its own connection and never longer than a few seconds, and whatever goes wrong
/// in finance lets the goods leave as they always did.
/// </summary>
public sealed class FinanceDeliveryCredit(IServiceScopeFactory scopes, IOptions<FinanceLedgerOptions> options, ILogger<FinanceDeliveryCredit> logger) : IDeliveryCredit
{
    internal TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(5);

    public async Task<Error> Refused(FinanceDeliveryKind kind, Guid id)
    {
        if (!options.Value.Enabled) return null;
        using var late = new CancellationTokenSource();
        try
        {
            return await Look(kind, id, late.Token).WaitAsync(Patience);
        }
        catch (Exception error)
        {
            late.Cancel();
            logger.LogError(error, "The credit check of delivery {Delivery} did not finish, so the goods may leave", id);
            return null;
        }
    }

    private async Task<Error> Look(FinanceDeliveryKind kind, Guid id, CancellationToken late)
    {
        // The rest runs apart from the caller, so a slow database cannot hold the dispatch longer than the wait above.
        await Task.Yield();
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FinanceCreditChecks>().Meet(kind, id, late);
    }
}

/// <summary>What the credit rule says about one delivery.</summary>
public sealed class FinanceCreditChecks(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private sealed record Seen(FinanceCompany Company, FinanceCreditRule Rule, Guid? PartyId, string Customer, string Document, FinanceExposures.Found Found);

    /// <summary>Checks a delivery that leaves now, and keeps what was found when the customer is on hold.</summary>
    internal async Task<Error> Meet(FinanceDeliveryKind kind, Guid id, CancellationToken late)
    {
        if (await Look(kind, id) is not { } seen) return null;
        var (hold, release) = (seen.Found.Exposure.OnHold, seen.Found.Release);
        if (!hold && !seen.Found.Unknown) return null;
        var outcome = !hold ? FinanceCreditOutcome.NotWorkedOut : release is not null ? FinanceCreditOutcome.Released : seen.Rule.Action == FinanceDeliveryAction.Stop ? FinanceCreditOutcome.Stopped : FinanceCreditOutcome.Warned;
        var detail = string.Join(" ", seen.Found.Exposure.Reasons);
        db.ChangeTracker.Clear();
        db.FinanceCreditChecks.Add(new()
        {
            Id = Guid.NewGuid(), CompanyId = seen.Company.Id, PartyId = seen.PartyId, Customer = seen.Customer.Length > 200 ? seen.Customer[..200] : seen.Customer, Document = seen.Document, DocumentId = id, CheckedAt = DateTime.UtcNow,
            Outcome = outcome, ReleaseId = outcome == FinanceCreditOutcome.Released ? release.Id : null, Detail = detail.Length > 1000 ? detail[..1000] : detail,
        });
        late.ThrowIfCancellationRequested();
        await db.SaveChangesAsync(late);
        return outcome == FinanceCreditOutcome.Stopped ? Error.Conflict("FinanceLedger.CreditHold", $"{string.Join(" ", seen.Found.Plain)} These goods cannot leave until finance releases the customer.") : null;
    }

    /// <summary>What the person who dispatches should know first. It names no amount.</summary>
    public async Task<Result<FinanceDeliveryCreditDto>> Preview(FinanceDeliveryKind kind, Guid id)
    {
        if (await Look(kind, id) is not { } seen || !seen.Found.Exposure.OnHold || seen.Found.Release is not null) return new FinanceDeliveryCreditDto();
        return new FinanceDeliveryCreditDto
        {
            Action = seen.Rule.Action,
            Detail = $"{string.Join(" ", seen.Found.Plain)} {(seen.Rule.Action == FinanceDeliveryAction.Stop ? "These goods cannot leave until finance releases the customer." : "You can still dispatch. Finance will see that it left.")}",
        };
    }

    private async Task<Seen> Look(FinanceDeliveryKind kind, Guid id)
    {
        var today = FinanceCreditWork.Today;
        var companies = await db.FinanceCreditRules.AsNoTracking().Where(item => item.Status == FinanceDecision.Approved && item.FromDate <= today && item.Action != FinanceDeliveryAction.Off).Select(item => item.CompanyId).Distinct().ToListAsync();
        foreach (var companyId in companies)
        {
            var rule = await FinanceCreditSetup.Rule(db, companyId, today);
            if (rule.Action == FinanceDeliveryAction.Off || await Goods(kind, id) is not { } goods) continue;
            var key = $"{FinanceCredit.DailyCustomer}{goods.CustomerId}";
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var party = await db.FinanceParties.AsNoTracking().Where(item => item.CompanyId == companyId && item.Key == key).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();
            var found = await new FinanceExposures(db, ledger).Of(company, rule, [(key, party, goods.CustomerId)], today, new(kind, id));
            return new(company, rule, party, goods.Customer, goods.Document, found[key]);
        }
        return null;
    }

    /// <summary>Whose goods they are, or null when they cannot leave yet anyway: dispatch itself says why.</summary>
    private async Task<(Guid CustomerId, string Customer, string Document)?> Goods(FinanceDeliveryKind kind, Guid id)
    {
        if (kind == FinanceDeliveryKind.Waybill)
        {
            var waybill = await db.ShipmentWaybills.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == id && item.DeletedAt == null && item.Status == ShipmentWaybillStatus.ReadyForDispatch
                && item.LoadingRecord.CommercialTransaction.Status == CommercialTransactionStatus.Approved).Select(item => new { item.Code, item.LoadingRecord.CustomerId, item.LoadingRecord.Customer.Name }).FirstOrDefaultAsync();
            return waybill is null ? null : (waybill.CustomerId, waybill.Name ?? "Customer", waybill.Code ?? id.ToString());
        }
        var list = await db.AllocateProductionOrders.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == id && item.DeletedAt == null && item.CancelledAt == null && item.DispatchedAt == null && item.CommercialClearedAt != null)
            .Select(item => new { item.Code, item.ProductionOrder.CustomerId, item.ProductionOrder.Customer.Name }).FirstOrDefaultAsync();
        return list is null ? null : (list.CustomerId, list.Name ?? "Customer", list.Code ?? id.ToString());
    }
}
