using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>An invented story for one kind of business: facts, not finished entries, so it goes through the same rules as real work.</summary>
public sealed record FinanceSample(string Industry, List<FinanceSampleRate> Rates, List<FinanceSampleEvent> Events, List<FinanceSampleProductionRate> ProductionRates = null)
{
    public static readonly IReadOnlyDictionary<string, FinanceSample> All = Read();

    private static Dictionary<string, FinanceSample> Read()
    {
        var assembly = typeof(FinanceSample).Assembly;
        return assembly.GetManifestResourceNames().Where(name => name.StartsWith("FinanceSamples/")).Select(name =>
        {
            using var file = assembly.GetManifestResourceStream(name)!;
            return JsonSerializer.Deserialize<FinanceSample>(file, FinancePacks.FileOptions);
        }).ToDictionary(sample => sample.Industry);
    }
}

/// <summary>Months count from the company's first period. One of the two rates is given.</summary>
public sealed record FinanceSampleRate(int Month, int Day, decimal? OtherForOneLedger = null, decimal? LedgerForOneOther = null);
public sealed record FinanceSampleEvent(FinanceEventType Type, int Month, int Day, string Reference, string Description, List<FinanceSampleAmount> Amounts,
    string Party = null, int? DueInDays = null, List<string> Settles = null, FinanceEventStock Stock = null);
/// <summary>In the ledger currency, from the company's first day.</summary>
public sealed record FinanceSampleProductionRate(FinanceProductionCost Kind, string WorkCentre, decimal MonthlyCost, decimal NormalHours);
public sealed record FinanceSampleAmount(string Name, decimal Amount, bool InOther = false);

/// <summary>Fills a practice company with its sample story, and empties one again. Neither can touch an official company.</summary>
public sealed class FinancePractice(ApplicationDbContext db, FinanceEvents events)
{
    private static readonly Error NotPractice = Error.Conflict("FinanceLedger.NotPractice", "Only a practice company can do this.");
    private static readonly Error Connected = Error.Conflict("FinanceLedger.DailyConnected", "Daily work feeds this company. Switch every area of daily work off first.");

    public Task<Result<int>> LoadSample(Guid companyId, LoadFinanceSampleRequest request, Guid actor) =>
        FinanceLedgerWork.Write<int>(db, PermissionKeys.CanLoadFinanceSampleData, actor, companyId, async () =>
        {
            var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.Periods).SingleAsync(item => item.Id == companyId);
            if (company.Kind != FinanceCompanyKind.Practice) return NotPractice;
            if (await FinanceDailyWork.Connected(db, companyId)) return Connected;
            if (company.IndustryPack is null || !FinanceSample.All.TryGetValue(company.IndustryPack, out var sample))
                return Error.Conflict("FinanceLedger.Sample", "There is a sample only for a company that uses an industry pack.");
            if (!await db.FinancePostingRules.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved))
                return Error.Conflict("FinanceLedger.Sample", "This company has no posting rules yet. Apply the newest industry pack first.");
            if (await db.FinanceEvents.AnyAsync(item => item.CompanyId == companyId) || await db.FinanceEntries.AnyAsync(item => item.CompanyId == companyId) || await db.FinanceRates.AnyAsync(item => item.CompanyId == companyId) || await db.FinanceProductionRates.AnyAsync(item => item.CompanyId == companyId))
                return Error.Conflict("FinanceLedger.Sample", "The sample needs an empty company. Reset this one first, or create another.");
            var other = request.OtherCurrencyId;
            if (other == company.LedgerCurrencyId || !await db.Currencies.AnyAsync(item => item.Id == other))
                return Error.Validation("FinanceLedger.Currency", "Choose a second currency, different from the one the books are kept in.");
            var first = company.Periods.Min(item => item.StartDate);
            DateOnly Day(int month, int day) => first.AddMonths(month - 1).AddDays(Math.Min(day, DateTime.DaysInMonth(first.AddMonths(month - 1).Year, first.AddMonths(month - 1).Month)) - 1);
            var now = DateTime.UtcNow;
            db.FinanceRates.AddRange(sample.Rates.Select(item => new FinanceRate
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Date = Day(item.Month, item.Day), Source = "Sample story, an invented rate", IsSample = true,
                BaseCurrencyId = item.LedgerForOneOther is null ? company.LedgerCurrencyId : other, QuoteCurrencyId = item.LedgerForOneOther is null ? other : company.LedgerCurrencyId,
                Rate = item.LedgerForOneOther ?? item.OtherForOneLedger!.Value, Status = FinanceDecision.Approved, CreatedAt = now, CreatedById = actor, DecidedAt = now,
            }));
            db.FinanceProductionRates.AddRange((sample.ProductionRates ?? []).Select(item => new FinanceProductionRate
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Kind = item.Kind, WorkCentre = item.WorkCentre, MonthlyCost = item.MonthlyCost, NormalHours = item.NormalHours, FromDate = first,
                IsSample = true, Status = FinanceDecision.Approved, CreatedAt = now, CreatedById = actor, DecidedAt = now,
            }));
            await db.SaveChangesAsync();
            for (var i = 0; i < sample.Events.Count; i++)
            {
                var item = sample.Events[i];
                await events.Record(new FinanceEvent
                {
                    CompanyId = companyId, Type = item.Type, SourceKey = $"sample:{item.Reference}", EffectKey = $"sample:{item.Reference}", Date = Day(item.Month, item.Day),
                    Reference = item.Reference, Description = item.Description, CreatedAt = now.AddMilliseconds(i), NextAttemptAt = now, CreatedById = actor,
                    PartyKey = item.Party is null ? null : $"sample:{item.Party}", PartyName = item.Party, DueDate = item.DueInDays is { } days ? Day(item.Month, item.Day).AddDays(days) : null,
                    Settles = (item.Settles ?? []).Select(reference => new FinanceEventSettles { SourceKey = $"sample:{reference}" }).ToList(),
                    Stock = item.Stock,
                    Amounts = (item.Amounts ?? []).Select(amount => new FinanceEventAmount { Name = amount.Name, Amount = amount.Amount, CurrencyId = amount.InOther ? other : company.LedgerCurrencyId }).ToList(),
                });
            }
            return sample.Events.Count;
        });

    /// <summary>
    /// Removes every entry, match, batch, rate, closing, payment, receipt, bank statement, asset, lease, budget, facility, loan, credit and fact of a practice company, with the names the facts brought and what was
    /// kept from daily work, and opens its months again. Accounts, cost centres, rules, settings, types of expense, people and names added by hand stay. The database allows it for this one company, in this one transaction, and never for an official one.
    /// </summary>
    public Task<Result<Guid>> Reset(Guid companyId, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanResetFinancePracticeCompany, actor, companyId, async () =>
        {
            var company = await db.FinanceCompanies.Include(item => item.Periods).SingleAsync(item => item.Id == companyId);
            if (company.Kind != FinanceCompanyKind.Practice) return NotPractice;
            // The books of the other company would keep their side, and the two would no longer agree.
            if (await db.FinanceDealings.AnyAsync(item => item.ClaimCompanyId == companyId || item.DebtCompanyId == companyId) || await db.FinanceOwnershipChanges.AnyAsync(item => item.EntryId != null && item.Entry.CompanyId == companyId))
                return Error.Conflict("FinanceLedger.InGroup", "This company has dealings or shares in its group. Remove the practice group first.");
            if (await FinanceDailyWork.Connected(db, companyId)) return Connected;
            var id = companyId.ToString();
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('oryx.finance_reset', {id}, true)");
            await db.FinancePeriodReopenings.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinancePeriodClosings.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceCloseSignatures.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceRebateCredits.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceRebateChanges.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceRebateClaims.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceRebateAgreements.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            // Tax codes and the labels of accounts are setup and stay.
            await db.FinanceTaxReturnLines.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceTaxPayments.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceTaxReturns.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceIncomeTaxPapers.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceTaxLines.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceTaxParties.Where(item => item.CompanyId == companyId && !item.Party.Key.StartsWith(FinanceParty.ByHand)).ExecuteDeleteAsync();
            await db.FinanceBankReconciliations.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceBankMatchLines.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceBankMatches.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceMoneyRequests.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceBankStatementLines.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceBankStatements.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceReceipts.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinancePaymentItems.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinancePayments.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinancePaymentRuns.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinancePaymentHolds.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await FinanceExpenseSetup.Empty(db, companyId);
            await FinanceAssetLedger.Clear(db, companyId);
            await db.FinanceCommitments.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceBudgetLines.Where(item => item.Budget.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceBudgets.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceCovenantTests.Where(item => item.Covenant.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceCovenants.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFundingPayments.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFundingMoves.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFundingSteps.Where(item => item.CompanyId == companyId && item.UndoesStepId != null).ExecuteDeleteAsync();
            await db.FinanceFundingSteps.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFundingDocuments.Where(item => item.Funding.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFundingOrders.Where(item => item.Funding.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFundingTerms.Where(item => item.Funding.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFundings.Where(item => item.CompanyId == companyId && item.PaysId != null).ExecuteDeleteAsync();
            await db.FinanceFundings.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFacilityLimits.Where(item => item.Facility.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceFacilities.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceStockMoves.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceGroupGoodsLinks.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceLots.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceProductionRates.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinancePayrolls.Where(item => item.CompanyId == companyId && item.CorrectsId != null).ExecuteDeleteAsync();
            await db.FinancePayrolls.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceStaffProvisions.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            // Limits of names a person added stay, like those names. The rule for holds, the loss rates and the reminder texts are setup.
            await db.FinanceWriteOffRecoveries.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceWriteOffs.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceLossRuns.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceDisputes.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceReminders.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceCollectionNotes.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceCreditChecks.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceCreditReleases.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceCreditLimits.Where(item => item.CompanyId == companyId && !item.Party.Key.StartsWith(FinanceParty.ByHand)).ExecuteDeleteAsync();
            await db.FinanceMatchLines.Where(item => item.Match.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceMatches.Where(item => item.CompanyId == companyId && item.UndoesMatchId != null).ExecuteDeleteAsync();
            await db.FinanceMatches.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceEntryLines.Where(item => item.Entry.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceEntries.Where(item => item.CompanyId == companyId && item.ReversesEntryId != null).ExecuteDeleteAsync();
            await db.FinanceEntries.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceEvents.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceDailyFacts.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceDailyChecks.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceBatchHours.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceDailyLinks.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            await db.FinanceRates.Where(item => item.CompanyId == companyId).ExecuteDeleteAsync();
            // Names a person added are setup and stay, like the accounts. The bank accounts stay too, and so do the bank details of those names.
            await db.FinancePartyBankDetails.Where(item => item.CompanyId == companyId && !item.Party.Key.StartsWith(FinanceParty.ByHand)).ExecuteDeleteAsync();
            await db.FinanceParties.Where(item => item.CompanyId == companyId && !item.Key.StartsWith(FinanceParty.ByHand)).ExecuteDeleteAsync();
            company.LastEntryNumber = 0;
            foreach (var period in company.Periods) period.Status = FinancePeriodStatus.Open;
            await db.SaveChangesAsync();
            return companyId;
        });
}
