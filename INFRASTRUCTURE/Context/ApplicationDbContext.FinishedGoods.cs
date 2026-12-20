using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.ProductionOrders;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<FinishedGoodsRecall> FinishedGoodsRecalls { get; set; }
    public DbSet<FinishedGoodsRecallContact> FinishedGoodsRecallContacts { get; set; }
    public DbSet<FinishedGoodsRecallRecovery> FinishedGoodsRecallRecoveries { get; set; }
    public DbSet<FinishedGoodsRecallSettlement> FinishedGoodsRecallSettlements { get; set; }
    public DbSet<DOMAIN.Entities.Customers.CustomerQuotationHold> CustomerQuotationHolds { get; set; }
    public DbSet<FinishedGoodsReceiptAdjustment> FinishedGoodsReceiptAdjustments { get; set; }
    private static void ConfigureFinishedGoodsControls(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FinishedGoodsRecall>().HasIndex(r => r.Code).IsUnique();
        modelBuilder.Entity<FinishedGoodsRecall>().HasIndex(r => r.BatchManufacturingRecordId).IsUnique();
        modelBuilder.Entity<FinishedGoodsRecallContact>().HasIndex(r => new { r.FinishedGoodsRecallId, r.AllocationId }).IsUnique();
        modelBuilder.Entity<AllocateProductionOrder>().OwnsMany(a => a.DeliveryLines);
        modelBuilder.Entity<AllocateProductionOrder>().OwnsMany(a => a.CostingLines);
        modelBuilder.Entity<FinishedGoodsRecallSettlement>().HasIndex(s => new { s.FinishedGoodsRecallId, s.Reference }).IsUnique();
        modelBuilder.Entity<DOMAIN.Entities.Invoices.Invoice>().HasIndex(i => i.Code).IsUnique().HasFilter("\"Code\" IS NOT NULL");
        modelBuilder.Entity<DOMAIN.Entities.Invoices.Invoice>().Property(i => i.Code).HasMaxLength(100);
        modelBuilder.Entity<DOMAIN.Entities.Materials.Batch.FinishedGoodsTransferNote>().Property(n => n.PackingStyleSnapshot).HasMaxLength(1000);
        modelBuilder.Entity<DOMAIN.Entities.Customers.CustomerQuotation>().HasMany(q => q.Holds).WithOne().HasForeignKey(h => h.CustomerQuotationId);
        modelBuilder.Entity<DepartmentProductionOrder>().HasIndex(o => new { o.CustomerQuotationId, o.DepartmentId }).IsUnique()
            .HasFilter("\"CustomerQuotationId\" IS NOT NULL AND \"DeletedAt\" IS NULL");
        modelBuilder.Entity<FinishedGoodsReceiptAdjustment>().Property(a => a.Reason).HasMaxLength(500);
        modelBuilder.Entity<FinishedGoodsReceiptAdjustment>().HasIndex(a => a.FinishedGoodsTransferNoteId);
        modelBuilder.Entity<FinishedGoodsReceiptAdjustment>().HasOne<DOMAIN.Entities.Materials.Batch.FinishedGoodsTransferNote>()
            .WithMany(n => n.ReceiptAdjustments).HasForeignKey(a => a.FinishedGoodsTransferNoteId);
    }
}
