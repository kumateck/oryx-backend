using System.Text.Json;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.CommercialTransactions;

public sealed partial class CommercialTransactionService
{
    private sealed record ReplacedLine(Guid PackingListId, Guid ProductId, Guid ProductPackingId, decimal Packs, decimal UnitPrice, decimal DiscountPercent, decimal Amount, Guid CurrencyId);

    /// <summary>
    /// Whether a packing list in a transaction can still be edited: until the customer's PO is matched, and not while damaged
    /// packs are still owed to it.
    /// </summary>
    internal static async Task<Error> EditingProblem(ApplicationDbContext db, Guid packingListId)
    {
        if (await DamagedPacks(db, [packingListId]) is { } owed) return owed;
        var transaction = await LiveFor(db, packingListId);
        return transaction is null || transaction.Status != CommercialTransactionStatus.Approved && !transaction.CustomerPoReconciledAt.HasValue ? null
            : Error.Validation("AllocateProductionOrder.Locked", $"The customer's PO is already matched to {transaction.Code}, so its packing lists can no longer change.");
    }

    /// <summary>Packs damaged while loading are off their packing list until replaced: until then it is neither edited nor priced.</summary>
    private static async Task<Error> DamagedPacks(ApplicationDbContext db, IReadOnlyCollection<Guid> packingListIds)
    {
        var owed = await db.FinishedGoodsRepackagings.Where(item => item.Source == DOMAIN.Entities.FinishedGoods.FinishedGoodsRepackagingSource.Loading
                && item.AllocateProductionOrderId != null && packingListIds.Contains(item.AllocateProductionOrderId.Value) && item.DamagedQuantity > item.ReplacedPacks * item.UnitsPerPack)
            .Select(item => item.AllocateProductionOrder.Code).Distinct().ToListAsync();
        return owed.Count == 0 ? null
            : Error.Validation("CommercialTransaction.DamagedPacks", $"Packs of {string.Join(", ", owed)} were damaged while loading and not replaced yet. Replace them on a loading record first.");
    }

    /// <summary>An edited packing list makes its transaction's prices, PFI, invoice and approval out of date. The caller saves.</summary>
    internal static async Task RequireRecost(ApplicationDbContext db, Guid packingListId)
    {
        if (await LiveFor(db, packingListId) is not { } transaction) return;
        transaction.Status = CommercialTransactionStatus.RecostRequired;
        transaction.Version++; transaction.UpdatedAt = DateTime.UtcNow; transaction.LastUpdatedById = db.CurrentActorId;
    }

    private static Task<CommercialTransaction> LiveFor(ApplicationDbContext db, Guid packingListId) =>
        db.CommercialTransactions.FirstOrDefaultAsync(item => item.Status != CommercialTransactionStatus.Cancelled
            && item.PackingLists.Any(list => list.AllocateProductionOrderId == packingListId && list.ReleasedAt == null));

    /// <summary>
    /// "Cost again": prices the packing lists as they are now, at today's prices. The PFI and invoice it replaces are kept, and
    /// new ones must be generated, approved and sent.
    /// </summary>
    public Task<Result<CommercialTransactionCreatedDto>> Recost(Guid id, CommercialTransactionStepRequest request) =>
        Step(id, request, PermissionKeys.CanCreateCommercialTransaction, async transaction =>
        {
            if (transaction.Status is not (CommercialTransactionStatus.RecostRequired or CommercialTransactionStatus.Rejected))
                return Error.Conflict("CommercialTransaction.Recost", "Cost again only after a packing list was edited or the documents were rejected.");
            if (await ChangedLists(transaction) is { } changed) return changed;
            var lists = await Load(transaction.PackingLists.Where(item => item.ReleasedAt == null).Select(item => item.AllocateProductionOrderId).ToList());
            var waiting = lists.Where(list => list.SubmittedAt is null || !list.Approved).Select(Reference).ToList();
            if (waiting.Count > 0)
                return Error.Validation("CommercialTransaction.ListApproval", $"Packing list {string.Join(", ", waiting)} must be submitted to Costing and approved again first.");
            // Damaged packs are off the packing list until they are replaced; pricing it now would leave them out of the order.
            if (await DamagedPacks(context, lists.Select(list => list.Id).ToList()) is { } owed) return owed;
            var now = Now;
            var priced = await PriceLines(lists, now);
            var blocked = priced.Values.SelectMany(lines => lines).FirstOrDefault(line => line.Row.Problem != null);
            if (blocked is not null)
                return Error.Validation("CommercialTransaction.Price", $"{blocked.Row.PackingListReference}: {blocked.Row.ProductName} ({blocked.Row.PackingStyle}) — {blocked.Row.Problem}");
            if (transaction.PfiCode is not null)
            {
                context.CommercialTransactionRevisions.Add(new CommercialTransactionRevision
                {
                    Id = Guid.NewGuid(), CommercialTransactionId = id, RevisionNumber = transaction.RevisionNumber, PfiCode = transaction.PfiCode, PfiGeneratedAt = transaction.PfiGeneratedAt,
                    InvoiceCode = transaction.InvoiceCode, InvoiceGeneratedAt = transaction.InvoiceGeneratedAt, DocumentsApprovedAt = transaction.DocumentsApprovedAt,
                    PfiSentAt = transaction.PfiSentAt, PfiSentTo = transaction.PfiSentTo, PricedAt = transaction.PricedAt, SupersededAt = now, SupersededById = context.CurrentActorId,
                    LinesJson = JsonSerializer.Serialize(transaction.Lines.Select(line => new ReplacedLine(line.AllocateProductionOrderId, line.ProductId, line.ProductPackingId,
                        line.Quantity, line.UnitPrice, line.DiscountPercent, line.Amount, line.CurrencyId))),
                });
                transaction.RevisionNumber++;
            }
            // Removed first: a line is unique per packing list and packing style.
            context.CommercialTransactionLines.RemoveRange(transaction.Lines);
            await context.SaveChangesAsync();
            context.CommercialTransactionLines.AddRange(Lines(id, priced));
            (transaction.PfiCode, transaction.PfiGeneratedAt, transaction.PfiGeneratedById) = (null, null, null);
            (transaction.InvoiceCode, transaction.InvoiceGeneratedAt, transaction.InvoiceGeneratedById) = (null, null, null);
            (transaction.PfiSentAt, transaction.PfiSentById, transaction.PfiSentTo) = (null, null, null);
            (transaction.DocumentsApprovedAt, transaction.RejectedAt, transaction.RejectionReason) = (null, null, null);
            (transaction.PricedAt, transaction.Status) = (now, CommercialTransactionStatus.Priced);
            return Result.Success(new CommercialTransactionCreatedDto { Id = id, Code = transaction.Code });
        });

    private static List<CommercialTransactionLine> Lines(Guid transactionId, Dictionary<Guid, List<PricedLine>> priced) =>
        priced.Values.SelectMany(lines => lines).Select(line => new CommercialTransactionLine
        {
            Id = Guid.NewGuid(), CommercialTransactionId = transactionId, AllocateProductionOrderId = line.Row.PackingListId, ProductId = line.Row.ProductId,
            ProductPackingId = line.Row.ProductPackingId, Quantity = line.Row.Packs, UnitPrice = line.Row.UnitPrice!.Value,
            DiscountPercent = line.Row.DiscountPercent, Amount = line.Row.Amount!.Value, CurrencyId = line.Row.CurrencyId!.Value,
            PriceSource = line.Row.PriceSource!.Value, CustomerPricingAgreementId = line.AgreementId, PriceListRevisionId = line.RevisionId,
        }).ToList();

    private async Task<List<CommercialTransactionRevisionDto>> Revisions(Guid id)
    {
        var rows = await context.CommercialTransactionRevisions.AsNoTracking().Where(item => item.CommercialTransactionId == id).OrderByDescending(item => item.RevisionNumber).ToListAsync();
        if (rows.Count == 0) return [];
        var people = await People(rows.Select(row => row.SupersededById));
        var currencies = await CustomerPricingResolver.CurrencyLabelsAsync(context);
        return rows.Select(row =>
        {
            var lines = JsonSerializer.Deserialize<List<ReplacedLine>>(row.LinesJson) ?? [];
            return new CommercialTransactionRevisionDto
            {
                RevisionNumber = row.RevisionNumber, PfiCode = row.PfiCode, InvoiceCode = row.InvoiceCode, PricedAt = row.PricedAt, PfiSentAt = row.PfiSentAt, PfiSentTo = row.PfiSentTo,
                SupersededAt = row.SupersededAt, SupersededBy = Name(people, row.SupersededById), TotalPacks = lines.Sum(line => line.Packs),
                Totals = lines.GroupBy(line => line.CurrencyId).Select(group =>
                {
                    var currency = CustomerPricingResolver.Label(currencies, group.Key);
                    return new CommercialCurrencyTotalDto { CurrencyId = group.Key, CurrencySymbol = currency?.Symbol, CurrencyName = currency?.Name, Amount = group.Sum(line => line.Amount) };
                }).OrderBy(total => total.CurrencyName).ToList(),
            };
        }).ToList();
    }
}
