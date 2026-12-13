using DOMAIN.Entities.StockEntries;
using APP.Services.Approvals;
using APP.Services.Inventory;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.ItemTransactionLogs;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class InventoryProcurementRepository
{
    public async Task<Result> ApproveItem(Guid stockEntryId, Guid actor)
    {
        var entry = await context.StockEntries.Include(e => e.Item).FirstOrDefaultAsync(e => e.Id == stockEntryId);
        if (entry == null) return Error.NotFound("StockEntry.NotFound", "Stock entry not found.");
        var balance = await NewBalance(entry);
        if (balance.IsFailure) return balance.Error;
        var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.StoreReceipt, stockEntryId, actor, ApprovalStatus.Approved);
        if (decided.IsFailure) return decided.Error;
        if (decided.Value) Post(entry, balance.Value);
        return await InventoryCommit.Save(context);
    }

    /// <summary>
    /// Puts new receipts into stock when Settings has no workflow for them. One that cannot be posted, because the item's ledger
    /// does not agree with its balance, stays in the receiving area for a person.
    /// </summary>
    private async Task ReceiveAutomatically(IEnumerable<Guid> stockEntryIds, Guid? receivedBy)
    {
        if (await DirectApprovals.Configured(context, DirectApprovalTypes.StoreReceipt)) return;
        foreach (var id in stockEntryIds)
        {
            var entry = await context.StockEntries.Include(e => e.Item).FirstAsync(e => e.Id == id);
            var balance = await NewBalance(entry);
            if (balance.IsFailure) continue;
            await DirectApprovals.Automatic(context, DirectApprovalTypes.StoreReceipt, id, receivedBy);
            Post(entry, balance.Value);
            await InventoryCommit.Save(context);
        }
    }

    /// <summary>The item's balance after this receipt, or why it cannot be posted.</summary>
    private async Task<Result<int>> NewBalance(StockEntry entry)
    {
        if (entry.Status != ApprovalStatus.Pending)
            return Error.Validation("StockEntry.State", "Only pending stock entries can be approved.");
        if (entry.Quantity <= 0 || entry.Quantity != decimal.Truncate(entry.Quantity))
            return Error.Validation("StockEntry.Quantity", "Stock receipt quantity must be a positive whole number.");
        var ledger = await InventoryLedger.Balance(context, entry.Item);
        if (ledger.IsFailure) return ledger.Error;
        var balance = ledger.Value + entry.Quantity;
        if (balance > int.MaxValue) return Error.Validation("StockEntry.Overflow", "The receipt exceeds the supported stock balance.");
        return (int)balance;
    }

    private void Post(StockEntry entry, int balance)
    {
        context.ItemTransactionLogs.Add(new ItemTransactionLog {
            Id = Guid.NewGuid(), ItemCode = entry.Item.Code, TransactionType = TransactionType.Purchased,
            Credit = entry.Quantity, Debit = 0, TotalBalance = balance
        });
        entry.Status = ApprovalStatus.Approved;
        entry.Item.AvailableQuantity = balance;
        // One SaveChanges transaction commits the receipt, stock row and ledger together.
        // Keep entry.Quantity as the received quantity, not the cumulative balance.
    }

    public async Task<Result> RejectItem(Guid stockEntryId, Guid actor)
    {
        var entry = await context.StockEntries.FirstOrDefaultAsync(e => e.Id == stockEntryId);
        if (entry == null) return Error.NotFound("StockEntry.NotFound", "Stock entry not found.");
        if (entry.Status != ApprovalStatus.Pending)
            return Error.Validation("StockEntry.State", "Only pending stock entries can be rejected.");
        var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.StoreReceipt, stockEntryId, actor, ApprovalStatus.Rejected);
        if (decided.IsFailure) return decided.Error;
        entry.Status = ApprovalStatus.Rejected;
        return await InventoryCommit.Save(context);
    }
}
