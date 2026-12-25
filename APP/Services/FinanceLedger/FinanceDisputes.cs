using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Invoices a customer does not agree with. A dispute never changes the books; the credit note or the receipt that ends it does.</summary>
public sealed class FinanceDisputes(ApplicationDbContext db)
{
    private static readonly Error NoDispute = Error.NotFound("FinanceLedger.Dispute", "The dispute was not found.");
    private static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "Someone changed this dispute. Refresh and try again.");
    private static readonly Error NoOwner = Error.Validation("FinanceLedger.DisputeOwner", "Choose a person who has access to this company.");

    public async Task<Result<FinanceDisputesDto>> List(Guid companyId, Guid? partyId, FinanceDisputeStatus? status, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await db.FinanceDisputes.AsNoTracking().Include(item => item.Party).Include(item => item.Currency).Include(item => item.Owner).Include(item => item.CreatedBy).Include(item => item.SettledBy).Include(item => item.EntryLine)
            .Where(item => item.CompanyId == companyId && (partyId == null || item.PartyId == partyId) && (status == null || item.Status == status)).OrderBy(item => item.Status).ThenByDescending(item => item.OpenedOn).ThenBy(item => item.Id).Take(500).ToListAsync();
        var open = (await FinanceMatching.Items(db, companyId, rows.Select(item => item.EntryLineId).Distinct().ToList())).ToDictionary(item => item.Id, item => item.CurrencyOpen);
        return new FinanceDisputesDto
        {
            Rows = rows.Select(item => new FinanceDisputeDto
            {
                Id = item.Id, PartyId = item.PartyId, Customer = item.Party.Name, EntryLineId = item.EntryLineId, Document = item.EntryLine.Document, Amount = item.Amount, Open = open.GetValueOrDefault(item.EntryLineId), Currency = FinanceCreditWork.Option(item.Currency),
                OpenedOn = item.OpenedOn, Reason = item.Reason, OwnerId = item.OwnerId, Owner = FinanceCreditWork.Name(item.Owner), Status = item.Status, Version = item.Version, CreatedBy = FinanceCreditWork.Name(item.CreatedBy),
                Outcome = item.Outcome, OutcomeText = item.OutcomeText, SettledOn = item.SettledOn, SettledBy = FinanceCreditWork.Name(item.SettledBy),
            }).ToList(),
            People = await db.FinanceCompanyMembers.Where(item => item.CompanyId == companyId).OrderBy(item => item.User.FirstName).ThenBy(item => item.User.LastName)
                .Select(item => new FinanceSettingPersonDto { Id = item.UserId, Name = item.User.FirstName + " " + item.User.LastName }).ToListAsync(),
        };
    }

    public Task<Result<Guid>> Open(Guid companyId, OpenFinanceDisputeRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceDispute, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return FinanceCreditWork.NoRequest;
            if (await db.FinanceDisputes.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if ((FinanceCreditWork.Text(reason, 1000, "FinanceLedger.Reason", "Give the reason.") ?? FinanceCreditWork.Amount(request.Amount)) is { } refused) return refused;
            var item = await Invoice(db, companyId, request.EntryLineId);
            if (item is null) return Error.NotFound("FinanceLedger.Item", "The invoice was not found, or nothing is open on it.");
            if (request.Amount > item.CurrencyOpen) return Error.Validation("FinanceLedger.DisputeAmount", $"Only {FinanceCreditWork.Money(item.CurrencyOpen)} is open on this invoice.");
            if (request.OpenedOn < item.Date || request.OpenedOn > FinanceCreditWork.Today) return Error.Validation("FinanceLedger.DisputeDate", "Choose the day the customer said so, from the day of the invoice to today.");
            if (!await FinanceLedgerWork.IsMember(db, companyId, request.OwnerId)) return NoOwner;
            if (await db.FinanceDisputes.AnyAsync(other => other.EntryLineId == item.Id && other.Status == FinanceDisputeStatus.Open)) return Error.Conflict("FinanceLedger.Dispute", "This invoice already has an open dispute.");
            var made = new FinanceDispute
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, PartyId = item.PartyId!.Value, EntryLineId = item.Id, Amount = request.Amount, CurrencyId = item.CurrencyId, OpenedOn = request.OpenedOn, Reason = reason, OwnerId = request.OwnerId,
                CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceDisputes.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    /// <summary>An invoice of a named customer with something open on it, or null.</summary>
    internal static async Task<FinanceItemState> Invoice(ApplicationDbContext db, Guid companyId, Guid line) =>
        (await FinanceMatching.States(db, companyId, lines => lines.Where(item => item.Id == line && item.Account.Control == FinanceAccountRole.Customers && item.Debit > 0 && item.PartyId != null))).FirstOrDefault(item => item.CurrencyOpen > 0);

    public Task<Result<Guid>> Assign(Guid companyId, Guid id, AssignFinanceDisputeRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanAssignFinanceDispute, actor, companyId, async () =>
        {
            var item = await db.FinanceDisputes.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return NoDispute;
            if (item.Status != FinanceDisputeStatus.Open) return Settled;
            if (item.Version != request.Version) return Changed;
            if (!await FinanceLedgerWork.IsMember(db, companyId, request.OwnerId)) return NoOwner;
            item.OwnerId = request.OwnerId; item.Version++;
            await db.SaveChangesAsync();
            return item.Id;
        });

    public Task<Result<Guid>> Settle(Guid companyId, Guid id, SettleFinanceDisputeRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanSettleFinanceDispute, actor, companyId, async () =>
        {
            var text = request.OutcomeText?.Trim();
            if (!Enum.IsDefined(request.Outcome)) return Error.Validation("FinanceLedger.DisputeOutcome", "Choose how it ended.");
            if (FinanceCreditWork.Text(text, 1000, "FinanceLedger.DisputeOutcome", "Say what was agreed.") is { } refused) return refused;
            var item = await db.FinanceDisputes.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return NoDispute;
            if (item.Status != FinanceDisputeStatus.Open) return Settled;
            if (item.Version != request.Version) return Changed;
            if (request.SettledOn < item.OpenedOn || request.SettledOn > FinanceCreditWork.Today) return Error.Validation("FinanceLedger.DisputeDate", "Choose the day it was agreed, from the day it was opened to today.");
            (item.Status, item.Outcome, item.OutcomeText, item.SettledOn, item.SettledAt, item.SettledById) = (FinanceDisputeStatus.Settled, request.Outcome, text, request.SettledOn, DateTime.UtcNow, actor);
            item.Version++;
            await db.SaveChangesAsync();
            return item.Id;
        });

    private static readonly Error Settled = Error.Conflict("FinanceLedger.Dispute", "This dispute is already settled.");
}
