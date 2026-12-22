using DOMAIN.Entities.Costing;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<LandedCost> LandedCosts => Set<LandedCost>();
    public DbSet<LandedCostLine> LandedCostLines => Set<LandedCostLine>();
    public DbSet<LandedCostCharge> LandedCostCharges => Set<LandedCostCharge>();
    public DbSet<LandedCostTopUp> LandedCostTopUps => Set<LandedCostTopUp>();
    public DbSet<LandedCostTopUpBatch> LandedCostTopUpBatches => Set<LandedCostTopUpBatch>();
    public DbSet<FreeZonesRate> FreeZonesRates => Set<FreeZonesRate>();

    private static void ConfigureLandedCosts(ModelBuilder builder)
    {
        var cost = builder.Entity<LandedCost>();
        cost.HasQueryFilter(item => item.DeletedAt == null);
        cost.Property(item => item.Version).IsConcurrencyToken();
        // An invoice has one landed cost at a time; a cancelled one stays as history.
        cost.HasIndex(item => item.ShipmentInvoiceId).IsUnique().HasFilter("\"CancelledAt\" IS NULL AND \"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_LandedCosts_OnePerInvoice");
        cost.HasOne(item => item.ShipmentInvoice).WithMany().HasForeignKey(item => item.ShipmentInvoiceId).OnDelete(DeleteBehavior.Restrict);
        cost.HasOne(item => item.InvoiceCurrency).WithMany().HasForeignKey(item => item.InvoiceCurrencyId).OnDelete(DeleteBehavior.Restrict);
        cost.HasMany(item => item.Lines).WithOne(item => item.LandedCost).HasForeignKey(item => item.LandedCostId).OnDelete(DeleteBehavior.Cascade);
        cost.HasMany(item => item.Charges).WithOne(item => item.LandedCost).HasForeignKey(item => item.LandedCostId).OnDelete(DeleteBehavior.Cascade);
        cost.HasMany(item => item.TopUps).WithOne(item => item.LandedCost).HasForeignKey(item => item.LandedCostId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<LandedCostLine>().HasIndex(item => item.MaterialId);
        var charge = builder.Entity<LandedCostCharge>();
        charge.HasIndex(item => new { item.LandedCostId, item.BillingSheetChargeId }).IsUnique().HasFilter("\"BillingSheetChargeId\" IS NOT NULL");
        charge.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        charge.HasOne(item => item.TopUp).WithMany().HasForeignKey(item => item.TopUpId).OnDelete(DeleteBehavior.Restrict);
        var topUp = builder.Entity<LandedCostTopUp>();
        topUp.HasQueryFilter(item => item.DeletedAt == null);
        topUp.HasIndex(item => item.Month);
        topUp.HasMany(item => item.Batches).WithOne(item => item.TopUp).HasForeignKey(item => item.TopUpId).OnDelete(DeleteBehavior.Cascade);
        var batch = builder.Entity<LandedCostTopUpBatch>();
        batch.HasIndex(item => item.MaterialBatchId);
        batch.HasOne(item => item.Line).WithMany().HasForeignKey(item => item.LineId).OnDelete(DeleteBehavior.Restrict);
        var rate = builder.Entity<FreeZonesRate>();
        rate.HasQueryFilter(item => item.DeletedAt == null);
        rate.HasIndex(item => item.EffectiveDate).IsUnique().HasFilter("\"DeletedAt\" IS NULL");
        rate.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        foreach (var type in new[] { typeof(LandedCost), typeof(LandedCostLine), typeof(LandedCostCharge), typeof(LandedCostTopUp), typeof(LandedCostTopUpBatch), typeof(FreeZonesRate) })
            foreach (var property in type.GetProperties().Where(property => property.PropertyType == typeof(decimal)))
                builder.Entity(type).Property(property.Name).HasPrecision(29, 10);
    }
}
