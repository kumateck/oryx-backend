using DOMAIN.Entities.FinishedGoods;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<FinishedGoodsException> FinishedGoodsExceptions => Set<FinishedGoodsException>();
    public DbSet<ReturnedGoodsShipment> ReturnedGoodsShipments => Set<ReturnedGoodsShipment>();
    public DbSet<ReturnedGoodsShipmentLine> ReturnedGoodsShipmentLines => Set<ReturnedGoodsShipmentLine>();
    public DbSet<CustomerStockTransfer> CustomerStockTransfers => Set<CustomerStockTransfer>();

    private static void ConfigureFinishedGoodsExceptions(ModelBuilder builder)
    {
        var exception = builder.Entity<FinishedGoodsException>();
        exception.HasQueryFilter(item => item.DeletedAt == null);
        exception.HasIndex(item => item.Code).IsUnique();
        exception.Ignore(item => item.RestrictedPacks);
        exception.Property(item => item.Packs).HasPrecision(29, 10);
        exception.Property(item => item.UnitsPerPack).HasPrecision(29, 10);
        exception.Property(item => item.WithDepartmentPacks).HasPrecision(29, 10);
        exception.Property(item => item.ReadyPacks).HasPrecision(29, 10);
        exception.Property(item => item.LoadedPacks).HasPrecision(29, 10);
        exception.Property(item => item.SentBackPacks).HasPrecision(29, 10);
        exception.Property(item => item.DestroyedPacks).HasPrecision(29, 10);
        exception.Property(item => item.ReturnedToDepartmentPacks).HasPrecision(29, 10);
        exception.HasOne(item => item.BatchManufacturingRecord).WithMany().HasForeignKey(item => item.BatchManufacturingRecordId).OnDelete(DeleteBehavior.Restrict);
        exception.HasOne(item => item.FinishedGoodsTransferNote).WithMany().HasForeignKey(item => item.FinishedGoodsTransferNoteId).OnDelete(DeleteBehavior.Restrict);
        exception.HasOne(item => item.Customer).WithMany().HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
        exception.HasOne(item => item.AllocateProductionOrder).WithMany().HasForeignKey(item => item.AllocateProductionOrderId).OnDelete(DeleteBehavior.Restrict);
        exception.HasOne(item => item.RecallRecovery).WithMany().HasForeignKey(item => item.RecallRecoveryId).OnDelete(DeleteBehavior.Restrict);
        exception.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);

        var shipment = builder.Entity<ReturnedGoodsShipment>();
        shipment.HasQueryFilter(item => item.DeletedAt == null);
        shipment.HasIndex(item => item.Code).IsUnique();
        shipment.HasIndex(item => item.WaybillCode).IsUnique();
        shipment.HasOne(item => item.Customer).WithMany().HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
        shipment.HasOne(item => item.LoadingSupervisor).WithMany().HasForeignKey(item => item.LoadingSupervisorId).OnDelete(DeleteBehavior.Restrict);
        shipment.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        shipment.HasMany(item => item.Lines).WithOne(item => item.ReturnedGoodsShipment).HasForeignKey(item => item.ReturnedGoodsShipmentId).OnDelete(DeleteBehavior.Cascade);
        var line = builder.Entity<ReturnedGoodsShipmentLine>();
        line.Property(item => item.Packs).HasPrecision(29, 10);
        line.HasOne(item => item.FinishedGoodsException).WithMany().HasForeignKey(item => item.FinishedGoodsExceptionId).OnDelete(DeleteBehavior.Restrict);

        var transfer = builder.Entity<CustomerStockTransfer>();
        transfer.HasQueryFilter(item => item.DeletedAt == null);
        transfer.HasIndex(item => item.Code).IsUnique();
        transfer.Property(item => item.Packs).HasPrecision(29, 10);
        transfer.HasOne(item => item.BatchManufacturingRecord).WithMany().HasForeignKey(item => item.BatchManufacturingRecordId).OnDelete(DeleteBehavior.Restrict);
        transfer.HasOne(item => item.FinishedGoodsTransferNote).WithMany().HasForeignKey(item => item.FinishedGoodsTransferNoteId).OnDelete(DeleteBehavior.Restrict);
        transfer.HasOne(item => item.FromCustomer).WithMany().HasForeignKey(item => item.FromCustomerId).OnDelete(DeleteBehavior.Restrict);
        transfer.HasOne(item => item.ToCustomer).WithMany().HasForeignKey(item => item.ToCustomerId).OnDelete(DeleteBehavior.Restrict);
        transfer.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}
