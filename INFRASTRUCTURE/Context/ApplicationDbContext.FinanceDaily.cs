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
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace INFRASTRUCTURE.Context;

/// <summary>
/// Keeps what finance must hear about daily work, in the same save as that work. It sits here, beside the other rules of a save,
/// so no screen, import or later feature can forget it. A write that goes around the tracker is found by the nightly check.
/// </summary>
public partial class ApplicationDbContext
{
    public DbSet<FinanceDailyLink> FinanceDailyLinks => Set<FinanceDailyLink>();
    public DbSet<FinanceDailyFact> FinanceDailyFacts => Set<FinanceDailyFact>();
    public DbSet<FinanceBatchHours> FinanceBatchHours => Set<FinanceBatchHours>();
    public DbSet<FinanceDailyCheck> FinanceDailyChecks => Set<FinanceDailyCheck>();

    /// <summary>Follows the FinanceLedger:Enabled setting. While it is off a save does not even look.</summary>
    public static bool KeepsFinanceDailyFacts { get; set; }

    private IQueryable<FinanceDailyLink> LiveFinanceLinks(DateOnly today) => FinanceDailyLinks.AsNoTracking().Where(link => link.SwitchedOffAt == null && link.FromDate <= today);

    /// <summary>
    /// Saves daily work with what finance must hear about it. When finance cannot keep its part, daily work is saved without it and
    /// answers exactly as it does with finance switched off. The check finds what is missing.
    /// </summary>
    private int SaveWithFinanceDailyFacts()
    {
        var kept = KeepFinanceDailyFacts();
        if (kept.Count == 0) return base.SaveChanges();
        try { return base.SaveChanges() - kept.Count; }
        catch (DbUpdateException error) when (FinanceDailyRefused(error)) { Forget(kept); return base.SaveChanges(); }
    }

    private async Task<int> SaveWithFinanceDailyFactsAsync(CancellationToken cancellationToken)
    {
        var kept = await KeepFinanceDailyFactsAsync(cancellationToken);
        if (kept.Count == 0) return await base.SaveChangesAsync(cancellationToken);
        try { return await base.SaveChangesAsync(cancellationToken) - kept.Count; }
        catch (DbUpdateException error) when (FinanceDailyRefused(error)) { Forget(kept); }
        return await base.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The save failed at a finance row, or without saying where. EF took the whole save back, so it can be done again.</summary>
    private static bool FinanceDailyRefused(DbUpdateException error) => error is not DbUpdateConcurrencyException && (error.Entries.Count == 0 || error.Entries.Any(entry => entry.Entity is FinanceDailyFact));

    private void Forget(List<FinanceDailyFact> facts) { foreach (var fact in facts) Entry(fact).State = EntityState.Detached; }

    private const string FinanceSavepoint = "finance_daily_links";

    private List<FinanceDailyFact> KeepFinanceDailyFacts()
    {
        if (FinanceDailyChanges() is not { Count: > 0 } facts) return [];
        // Inside a transaction a query that fails would spoil the daily work in it, so it can be taken back alone.
        var around = Database.CurrentTransaction is { SupportsSavepoints: true } transaction ? transaction : null;
        try
        {
            around?.CreateSavepoint(FinanceSavepoint);
            var links = LiveFinanceLinks(DateOnly.FromDateTime(DateTime.UtcNow)).ToList();
            around?.ReleaseSavepoint(FinanceSavepoint);
            return AddFinanceDailyFacts(facts, links);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            try { around?.RollbackToSavepoint(FinanceSavepoint); } catch (Exception) { /* The daily save says what is wrong with its transaction. */ }
            return [];
        }
    }

    private async Task<List<FinanceDailyFact>> KeepFinanceDailyFactsAsync(CancellationToken cancellationToken)
    {
        if (FinanceDailyChanges() is not { Count: > 0 } facts) return [];
        var around = Database.CurrentTransaction is { SupportsSavepoints: true } transaction ? transaction : null;
        try
        {
            if (around is not null) await around.CreateSavepointAsync(FinanceSavepoint, cancellationToken);
            var links = await LiveFinanceLinks(DateOnly.FromDateTime(DateTime.UtcNow)).ToListAsync(cancellationToken);
            if (around is not null) await around.ReleaseSavepointAsync(FinanceSavepoint, cancellationToken);
            return AddFinanceDailyFacts(facts, links);
        }
        catch (Exception error) when (error is not (OutOfMemoryException or OperationCanceledException))
        {
            try { if (around is not null) await around.RollbackToSavepointAsync(FinanceSavepoint, cancellationToken); } catch (Exception) { /* The daily save says what is wrong with its transaction. */ }
            return [];
        }
    }

    private List<FinanceDailyFact> AddFinanceDailyFacts(List<FinanceDailyFact> facts, List<FinanceDailyLink> links)
    {
        var kept = new List<FinanceDailyFact>();
        var now = DateTime.UtcNow;
        foreach (var fact in facts)
            // The database allows one live link for each area.
            if (links.FirstOrDefault(link => link.Area == fact.Area) is { } link)
            {
                // A microsecond apart, the smallest step the database keeps, so they are read in the order they happened.
                var at = now.AddTicks(kept.Count * TimeSpan.TicksPerMicrosecond);
                (fact.Id, fact.CompanyId, fact.Date, fact.CreatedAt, fact.NextAttemptAt, fact.CreatedById) = (Guid.NewGuid(), link.CompanyId, DateOnly.FromDateTime(now), at, now, currentUserService.UserId);
                kept.Add(fact);
            }
        FinanceDailyFacts.AddRange(kept);
        return kept;
    }

    /// <summary>What this save changes that finance must hear about. Trouble here never stops the save: the check lists what is missing.</summary>
    private List<FinanceDailyFact> FinanceDailyChanges()
    {
        if (!KeepsFinanceDailyFacts) return null;
        try
        {
            var facts = new List<FinanceDailyFact>();
            HashSet<Guid> changedInvoices = null;
            foreach (var entry in ChangeTracker.Entries().ToList())
            {
                // Left from an earlier save of this context that failed. This one looks again.
                if (entry is { Entity: FinanceDailyFact { AddedLate: false }, State: EntityState.Added }) { entry.State = EntityState.Detached; continue; }
                if (entry.State is EntityState.Added or EntityState.Modified) FinanceDailyChange(entry, facts, ref changedInvoices);
            }
            foreach (var id in changedInvoices ?? [])
                if (ShipmentInvoices.Local.FirstOrDefault(invoice => invoice.Id == id) is not { } invoice) facts.Add(FinanceDailyRecords.InvoiceChanged(id, null));
                else if (Entry(invoice).State != EntityState.Added) facts.Add(FinanceDailyRecords.InvoiceChanged(id, invoice.Code));
            return facts;
        }
        catch (Exception error) when (error is not OutOfMemoryException) { return null; }
    }

    private static void FinanceDailyChange(EntityEntry entry, List<FinanceDailyFact> facts, ref HashSet<Guid> changedInvoices)
    {
        var added = entry.State == EntityState.Added;
        T Was<T>(string property) => (T)entry.Property(property).OriginalValue;
        void Keep(FinanceDailyFact fact) { if (fact is not null) facts.Add(fact); }

        switch (entry.Entity)
        {
            case MaterialBatch batch:
                var received = batch.GrnId is not null && (added || Was<Guid?>(nameof(MaterialBatch.GrnId)) is null);
                if (received) Keep(FinanceDailyRecords.Received(batch));
                if (added) break;
                // Until its receipt is saved the quantity of a checked batch is still a draft.
                var change = batch.TotalQuantity - Was<decimal>(nameof(MaterialBatch.TotalQuantity));
                if (change != 0 && !received && (batch.GrnId is not null || batch.ChecklistId is null)) Keep(FinanceDailyRecords.Counted(batch, change));
                var before = Was<BatchStatus>(nameof(MaterialBatch.Status));
                if (batch.Status != before && FinanceDailyRecords.Decided(batch.Status) && !(FinanceDailyRecords.Released(before) && FinanceDailyRecords.Released(batch.Status)))
                    Keep(FinanceDailyRecords.Decision(batch));
                break;
            case MaterialBatchEvent { Type: EventType.Consumed, Quantity: not 0 } used when added: Keep(FinanceDailyRecords.Used(used)); break;
            case ShipmentInvoice { Kind: ShipmentInvoiceKind.Standard } invoice:
                if (added) Keep(FinanceDailyRecords.Invoiced(invoice));
                else if (invoice.DeletedAt is not null && Was<DateTime?>(nameof(ShipmentInvoice.DeletedAt)) is null || Was<Guid?>(nameof(ShipmentInvoice.SupplierId)) != invoice.SupplierId) (changedInvoices ??= []).Add(invoice.Id);
                break;
            case ShipmentInvoiceItem item when added || item.DeletedAt is not null && Was<DateTime?>(nameof(ShipmentInvoiceItem.DeletedAt)) is null
                || Was<decimal>(nameof(ShipmentInvoiceItem.Price)) != item.Price || Was<decimal>(nameof(ShipmentInvoiceItem.ReceivedQuantity)) != item.ReceivedQuantity
                || Was<Guid?>(nameof(ShipmentInvoiceItem.CurrencyId)) != item.CurrencyId || Was<string>(nameof(ShipmentInvoiceItem.PriceUoM)) != item.PriceUoM:
                (changedInvoices ??= []).Add(item.ShipmentInvoiceId); break;
            case LandedCost cost:
                if (added) Keep(FinanceDailyRecords.Costed(cost));
                else if (cost.CancelledAt is not null && Was<DateTime?>(nameof(LandedCost.CancelledAt)) is null) Keep(FinanceDailyRecords.CostCancelled(cost));
                break;
            case LandedCostTopUp topUp when added: Keep(FinanceDailyRecords.ToppedUp(topUp)); break;
            case InventoryLedger { FinishedGoodsTransferNoteId: not null, ChangeAmount: not 0 } move when added && FinanceDailyRecords.GoodsMoves.Contains(move.TransactionType): Keep(FinanceDailyRecords.Moved(move)); break;
            case FinishedGoodsException { CustomerId: null } record when !added && record.DestroyedPacks > Was<decimal>(nameof(FinishedGoodsException.DestroyedPacks)):
                Keep(FinanceDailyRecords.Destroyed(record, record.DestroyedPacks - Was<decimal>(nameof(FinishedGoodsException.DestroyedPacks)))); break;
            case AllocateProductionOrder { DeliveredAt: not null, DeliveryLines.Count: > 0 } list when added || Was<DateTime?>(nameof(AllocateProductionOrder.DeliveredAt)) is null:
                Keep(FinanceDailyRecords.Delivered(list)); Keep(FinanceDailyRecords.Short(list)); break;
            case ShipmentWaybill { PodRecordedAt: not null } waybill when !added && Was<DateTime?>(nameof(ShipmentWaybill.PodRecordedAt)) != waybill.PodRecordedAt:
                Keep(FinanceDailyRecords.Delivered(waybill)); Keep(FinanceDailyRecords.Short(waybill)); break;
            case Invoice invoice when added ? !invoice.Voided : invoice.Voided && !Was<bool>(nameof(Invoice.Voided)): Keep(FinanceDailyRecords.Issued(invoice)); break;
            case CommercialTransaction transaction:
                var code = added ? null : Was<string>(nameof(CommercialTransaction.InvoiceCode));
                if (transaction.InvoiceCode != code && (transaction.InvoiceCode is null || code is null)) Keep(FinanceDailyRecords.Issued(transaction, transaction.InvoiceCode ?? code));
                break;
            case CreditNote note when !added:
                var status = Was<CreditNoteStatus>(nameof(CreditNote.Status));
                if (note.Status != status && (note.Status == CreditNoteStatus.Approved || note.Status == CreditNoteStatus.Cancelled && status == CreditNoteStatus.Approved)) Keep(FinanceDailyRecords.Credited(note));
                break;
            case Payment { Status: PaymentStatus.Approved } payment when added || Was<PaymentStatus>(nameof(Payment.Status)) != PaymentStatus.Approved: Keep(FinanceDailyRecords.Paid(payment)); break;
        }
    }

    private static void ConfigureFinanceDaily(ModelBuilder builder)
    {
        builder.Entity<FinanceDailyLink>(link =>
        {
            // One live link for each area in the whole system: daily work does not say which company it is for.
            link.HasIndex(item => item.Area).IsUnique().HasFilter("\"SwitchedOffAt\" IS NULL").HasDatabaseName("IX_FinanceDailyLinks_OneLivePerArea");
            link.HasIndex(item => new { item.CompanyId, item.Area });
            link.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.SwitchedOnBy).WithMany().HasForeignKey(item => item.SwitchedOnById).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.SwitchedOffBy).WithMany().HasForeignKey(item => item.SwitchedOffById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceDailyFact>(fact =>
        {
            KeepAsJson(fact, item => item.Facts);
            fact.Property(item => item.Says).IsRequired().HasColumnType("jsonb").HasConversion(
                item => System.Text.Json.JsonSerializer.Serialize(item, System.Text.Json.JsonSerializerOptions.Web), text => System.Text.Json.JsonSerializer.Deserialize<FinanceDailyDetails>(text, System.Text.Json.JsonSerializerOptions.Web),
                new ValueComparer<FinanceDailyDetails>((left, right) => ReferenceEquals(left, right), item => item.GetHashCode(), item => item));
            // Not unique on purpose: nothing about finance may refuse a daily save. The ledger fact's key keeps an action from posting twice.
            fact.HasIndex(item => new { item.CompanyId, item.Kind, item.SourceId });
            fact.HasIndex(item => item.SubjectId);
            fact.HasIndex(item => item.NextAttemptAt).HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceDailyFacts_Due");
            fact.HasIndex(item => new { item.CompanyId, item.Status, item.Date });
            fact.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            // The person is not a link the database checks, so an unknown one cannot refuse a daily save.
            fact.HasOne(item => item.SettledBy).WithMany().HasForeignKey(item => item.SettledById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceBatchHours>(hours =>
        {
            hours.Property(item => item.Hours).HasPrecision(29, 10);
            hours.ToTable(table => table.HasCheckConstraint("CK_FinanceBatchHours_Hours", "\"Hours\" > 0"));
            hours.HasIndex(item => new { item.CompanyId, item.Status, item.Date });
            hours.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            hours.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            hours.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceDailyCheck>(check =>
        {
            KeepAsJson(check, item => item.Findings);
            check.HasIndex(item => new { item.CompanyId, item.Day }).IsUnique().HasFilter("\"RanById\" IS NULL").HasDatabaseName("IX_FinanceDailyChecks_OneEachNight");
            check.HasIndex(item => new { item.CompanyId, item.RanAt });
            check.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            check.HasOne(item => item.RanBy).WithMany().HasForeignKey(item => item.RanById).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
