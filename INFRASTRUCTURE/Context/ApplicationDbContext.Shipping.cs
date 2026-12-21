using DOMAIN.Entities.Shipping;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<LoadingRecord> LoadingRecords => Set<LoadingRecord>();
    public DbSet<LoadingRecordLine> LoadingRecordLines => Set<LoadingRecordLine>();
    public DbSet<ShipmentWaybill> ShipmentWaybills => Set<ShipmentWaybill>();
    public DbSet<ShipmentWaybillLine> ShipmentWaybillLines => Set<ShipmentWaybillLine>();
    public DbSet<BatchSubstitution> BatchSubstitutions => Set<BatchSubstitution>();

    private static void ConfigureShipping(ModelBuilder builder)
    {
        var loading = builder.Entity<LoadingRecord>();
        loading.HasQueryFilter(item => item.DeletedAt == null);
        loading.HasIndex(item => item.Code).IsUnique();
        loading.HasOne(item => item.CommercialTransaction).WithMany().HasForeignKey(item => item.CommercialTransactionId).OnDelete(DeleteBehavior.Restrict);
        loading.HasOne(item => item.Customer).WithMany().HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
        loading.HasOne(item => item.LoadingSupervisor).WithMany().HasForeignKey(item => item.LoadingSupervisorId).OnDelete(DeleteBehavior.Restrict);
        loading.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        loading.HasMany(item => item.Lines).WithOne(item => item.LoadingRecord).HasForeignKey(item => item.LoadingRecordId).OnDelete(DeleteBehavior.Cascade);
        var loadingLine = builder.Entity<LoadingRecordLine>();
        loadingLine.Property(item => item.PlannedPacks).HasPrecision(29, 10);
        loadingLine.Property(item => item.LoadedPacks).HasPrecision(29, 10);
        loadingLine.Property(item => item.DamagedPacks).HasPrecision(29, 10);
        loadingLine.Property(item => item.UnitsPerPack).HasPrecision(29, 10);
        loadingLine.HasOne(item => item.AllocateProductionOrder).WithMany().HasForeignKey(item => item.AllocateProductionOrderId).OnDelete(DeleteBehavior.Restrict);
        loadingLine.HasOne(item => item.Product).WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
        loadingLine.HasOne(item => item.ProductPacking).WithMany().HasForeignKey(item => item.ProductPackingId).OnDelete(DeleteBehavior.Restrict);
        loadingLine.HasOne(item => item.FinishedGoodsTransferNote).WithMany().HasForeignKey(item => item.FinishedGoodsTransferNoteId).OnDelete(DeleteBehavior.Restrict);

        var waybill = builder.Entity<ShipmentWaybill>();
        waybill.HasQueryFilter(item => item.DeletedAt == null);
        waybill.HasIndex(item => item.Code).IsUnique();
        // One waybill per loading record.
        waybill.HasIndex(item => item.LoadingRecordId).IsUnique().HasFilter("\"DeletedAt\" IS NULL");
        waybill.HasOne(item => item.LoadingRecord).WithMany().HasForeignKey(item => item.LoadingRecordId).OnDelete(DeleteBehavior.Restrict);
        waybill.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        waybill.HasMany(item => item.Lines).WithOne(item => item.ShipmentWaybill).HasForeignKey(item => item.ShipmentWaybillId).OnDelete(DeleteBehavior.Cascade);
        var waybillLine = builder.Entity<ShipmentWaybillLine>();
        waybillLine.Property(item => item.LoadedPacks).HasPrecision(29, 10);
        waybillLine.Property(item => item.DeliveredPacks).HasPrecision(29, 10);
        waybillLine.HasOne(item => item.LoadingRecordLine).WithMany().HasForeignKey(item => item.LoadingRecordLineId).OnDelete(DeleteBehavior.Restrict);

        var substitution = builder.Entity<BatchSubstitution>();
        substitution.HasQueryFilter(item => item.DeletedAt == null);
        substitution.HasIndex(item => item.Code).IsUnique();
        substitution.Property(item => item.Packs).HasPrecision(29, 10);
        substitution.HasOne(item => item.AllocateProductionOrder).WithMany().HasForeignKey(item => item.AllocateProductionOrderId).OnDelete(DeleteBehavior.Restrict);
        substitution.HasOne(item => item.OriginalNote).WithMany().HasForeignKey(item => item.OriginalNoteId).OnDelete(DeleteBehavior.Restrict);
        substitution.HasOne(item => item.ReplacementNote).WithMany().HasForeignKey(item => item.ReplacementNoteId).OnDelete(DeleteBehavior.Restrict);
        substitution.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}
