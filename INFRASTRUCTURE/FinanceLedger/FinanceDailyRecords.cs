using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.InventoryLedgers;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Shipping;
using ShipmentStatus = DOMAIN.Entities.Shipping.ShipmentStatus;

namespace INFRASTRUCTURE.FinanceLedger;

/// <summary>
/// What each daily record says to finance. The save and the nightly check both use these, so a fact brought in later is the
/// same as one kept at the time. Nothing here reads the database.
/// </summary>
public static class FinanceDailyRecords
{
    /// <summary>
    /// Finished goods moves that change what a company owns. A dispatch is not one: goods stay the company's until the customer signs.
    /// Packs damaged in loading go to repackaging, and packs held, released or recovered from a customer were sold or are still in stock.
    /// </summary>
    public static readonly string[] GoodsMoves = ["FgReceipt", "FgReceiptAdjustment", "FgReceiptQuarantine", "FgAdjustment", "FgReconciliation", "FgRecallStockDisposal"];

    /// <summary>Quality has released these. Moving between them changes nothing for finance.</summary>
    public static bool Released(BatchStatus status) => status is BatchStatus.Approved or BatchStatus.Available or BatchStatus.Consumed;
    public static bool Decided(BatchStatus status) => Released(status) || status == BatchStatus.Rejected;

    public static FinanceDailyFact Received(MaterialBatch batch) =>
        Fact(FinanceDailyArea.Materials, FinanceDailyKind.MaterialReceived, batch.Id, batch.BatchNumber, batch.Id, new() { Quantity = batch.TotalQuantity, OtherId = batch.GrnId });

    /// <summary>The quantity is what is left of the batch, because only that can still be accepted or lost.</summary>
    public static FinanceDailyFact Decision(MaterialBatch batch) =>
        Fact(FinanceDailyArea.Materials, FinanceDailyKind.MaterialDecided, batch.Id, batch.BatchNumber, batch.Id,
            new() { Quantity = batch.TotalQuantity - batch.ConsumedQuantity, Status = batch.Status == BatchStatus.Rejected ? "Rejected" : "Accepted" });

    public static FinanceDailyFact Counted(MaterialBatch batch, decimal change) =>
        Fact(FinanceDailyArea.Materials, FinanceDailyKind.MaterialCounted, batch.Id, batch.BatchNumber, batch.Id, new() { Quantity = change });

    /// <summary>Below zero, material came back from the production batch.</summary>
    public static FinanceDailyFact Used(MaterialBatchEvent used) =>
        Fact(FinanceDailyArea.Production, FinanceDailyKind.MaterialUsed, used.Id, null, used.ProductionScheduleProductId, new() { Quantity = used.Quantity, OtherId = used.BatchId });

    public static FinanceDailyFact Invoiced(ShipmentInvoice invoice) => Fact(FinanceDailyArea.SupplierInvoices, FinanceDailyKind.SupplierInvoiced, invoice.Id, invoice.Code);
    public static FinanceDailyFact InvoiceChanged(Guid invoice, string code) => Fact(FinanceDailyArea.SupplierInvoices, FinanceDailyKind.SupplierInvoiceChanged, invoice, code);

    public static FinanceDailyFact Costed(LandedCost cost) => Fact(FinanceDailyArea.LandedCosts, FinanceDailyKind.LandedCostPosted, cost.Id, cost.InvoiceCode, cost.ShipmentInvoiceId);
    public static FinanceDailyFact ToppedUp(LandedCostTopUp topUp) => Fact(FinanceDailyArea.LandedCosts, FinanceDailyKind.LandedCostToppedUp, topUp.Id, null, topUp.LandedCostId);
    public static FinanceDailyFact CostCancelled(LandedCost cost) => Fact(FinanceDailyArea.LandedCosts, FinanceDailyKind.LandedCostCancelled, cost.Id, cost.InvoiceCode, cost.ShipmentInvoiceId);

    public static FinanceDailyFact Moved(InventoryLedger move) =>
        Fact(FinanceDailyArea.FinishedGoods, FinanceDailyKind.GoodsMoved, move.Id, null, move.FinishedGoodsTransferNoteId, new() { Quantity = move.ChangeAmount, Status = move.TransactionType });

    /// <param name="packs">Packs of the company's own stock destroyed now. Packs a customer returned were sold already.</param>
    public static FinanceDailyFact Destroyed(FinishedGoodsException record, decimal packs) =>
        Fact(FinanceDailyArea.FinishedGoods, FinanceDailyKind.GoodsDestroyed, record.Id, record.Code, record.FinishedGoodsTransferNoteId, new() { Quantity = packs * record.UnitsPerPack });

    public static FinanceDailyFact Delivered(AllocateProductionOrder list) =>
        Fact(FinanceDailyArea.Sales, FinanceDailyKind.Delivered, list.Id, list.Code, list.Id,
            new() { Lines = [.. list.DeliveryLines.Select(line => new FinanceDailyLine { Id = line.FinishedGoodsTransferNoteId, Quantity = line.AcceptedYield })] });

    /// <summary>What was dispatched and not accepted, still at cost in stock until a person says what became of it. Null when nothing is.</summary>
    public static FinanceDailyFact Short(AllocateProductionOrder list) =>
        Short(list.Id, list.Code, list.DeliveryLines.Select(line => new FinanceDailyLine { Id = line.FinishedGoodsTransferNoteId, Quantity = line.DamagedYield + line.ShortYield }));

    /// <summary>A proof of delivery can be recorded again, so this holds the whole of what was delivered so far.</summary>
    public static FinanceDailyFact Delivered(ShipmentWaybill waybill) =>
        Fact(FinanceDailyArea.Sales, FinanceDailyKind.WaybillDelivered, waybill.Id, waybill.Code, waybill.Id,
            new() { Lines = [.. waybill.Lines.Select(line => new FinanceDailyLine { Id = line.Id, Quantity = line.DeliveredPacks ?? 0 })] });

    /// <summary>Only a closed waybill can no longer be corrected.</summary>
    public static FinanceDailyFact Short(ShipmentWaybill waybill) => waybill.ShipmentStatus != ShipmentStatus.Closed ? null
        : Short(waybill.Id, waybill.Code, waybill.Lines.Where(line => line.LoadingRecordLine is not null)
            .Select(line => new FinanceDailyLine { Id = line.LoadingRecordLine.FinishedGoodsTransferNoteId, Quantity = (line.LoadedPacks - (line.DeliveredPacks ?? 0)) * line.LoadingRecordLine.UnitsPerPack }));

    private static FinanceDailyFact Short(Guid source, string code, IEnumerable<FinanceDailyLine> lines)
    {
        var missing = lines.Where(line => line.Quantity > 0).GroupBy(line => line.Id).Select(group => new FinanceDailyLine { Id = group.Key, Quantity = group.Sum(line => line.Quantity) }).ToList();
        return missing.Count == 0 ? null : Fact(FinanceDailyArea.Sales, FinanceDailyKind.DeliveryShort, source, code, source, new() { Lines = missing });
    }

    public static FinanceDailyFact Issued(Invoice invoice) => Fact(FinanceDailyArea.Sales, invoice.Voided ? FinanceDailyKind.InvoiceVoided : FinanceDailyKind.InvoiceIssued, invoice.Id, invoice.Code, invoice.ProformaInvoiceId);
    public static FinanceDailyFact Issued(CommercialTransaction transaction, string code) =>
        Fact(FinanceDailyArea.Sales, transaction.InvoiceCode is null ? FinanceDailyKind.InvoiceVoided : FinanceDailyKind.InvoiceIssued, transaction.Id, code, transaction.Id);

    public static FinanceDailyFact Credited(CreditNote note) =>
        Fact(FinanceDailyArea.Sales, note.Status == CreditNoteStatus.Cancelled ? FinanceDailyKind.CreditNoteCancelled : FinanceDailyKind.CreditNoteApproved, note.Id, note.Number, note.CustomerId);

    public static FinanceDailyFact Paid(Payment payment) => Fact(FinanceDailyArea.Payments, FinanceDailyKind.PaymentApproved, payment.Id, string.IsNullOrWhiteSpace(payment.Reference) ? null : payment.Reference, payment.PayableId);

    private static FinanceDailyFact Fact(FinanceDailyArea area, FinanceDailyKind kind, Guid source, string reference, Guid? subject = null, FinanceDailyDetails says = null) => new()
    {
        Area = area, Kind = kind, SourceId = source, SubjectId = subject, Says = says ?? new(), Reference = reference is { Length: > 100 } ? reference[..100] : reference,
    };
}
