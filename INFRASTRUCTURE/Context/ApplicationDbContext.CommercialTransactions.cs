using DOMAIN.Entities.CommercialTransactions;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<CommercialTransaction> CommercialTransactions => Set<CommercialTransaction>();
    public DbSet<CommercialTransactionPackingList> CommercialTransactionPackingLists => Set<CommercialTransactionPackingList>();
    public DbSet<CommercialTransactionLine> CommercialTransactionLines => Set<CommercialTransactionLine>();

    public DbSet<CommercialTransactionRevision> CommercialTransactionRevisions => Set<CommercialTransactionRevision>();

    private static void ConfigureCommercialTransactions(ModelBuilder builder)
    {
        var transaction = builder.Entity<CommercialTransaction>();
        transaction.HasQueryFilter(item => item.DeletedAt == null);
        transaction.Property(item => item.Version).IsConcurrencyToken();
        transaction.HasIndex(item => item.Code).IsUnique();
        transaction.HasIndex(item => new { item.CustomerId, item.Status });
        transaction.HasIndex(item => item.PfiCode).IsUnique().HasFilter("\"PfiCode\" IS NOT NULL");
        transaction.HasIndex(item => item.InvoiceCode).IsUnique().HasFilter("\"InvoiceCode\" IS NOT NULL");
        transaction.HasOne(item => item.Customer).WithMany().HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
        transaction.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        transaction.HasMany(item => item.PackingLists).WithOne(item => item.CommercialTransaction)
            .HasForeignKey(item => item.CommercialTransactionId).OnDelete(DeleteBehavior.Cascade);
        transaction.HasMany(item => item.Lines).WithOne(item => item.CommercialTransaction)
            .HasForeignKey(item => item.CommercialTransactionId).OnDelete(DeleteBehavior.Cascade);
        transaction.HasMany(item => item.Revisions).WithOne(item => item.CommercialTransaction)
            .HasForeignKey(item => item.CommercialTransactionId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<CommercialTransactionRevision>().HasIndex(item => new { item.CommercialTransactionId, item.RevisionNumber }).IsUnique();
        var list = builder.Entity<CommercialTransactionPackingList>();
        // A packing list belongs to at most one live transaction.
        list.HasIndex(item => item.AllocateProductionOrderId).IsUnique().HasFilter("\"ReleasedAt\" IS NULL")
            .HasDatabaseName("IX_CommercialTransactionPackingLists_OneLive");
        list.HasOne(item => item.AllocateProductionOrder).WithMany().HasForeignKey(item => item.AllocateProductionOrderId).OnDelete(DeleteBehavior.Restrict);
        var line = builder.Entity<CommercialTransactionLine>();
        line.Property(item => item.Quantity).HasPrecision(29, 10);
        line.Property(item => item.UnitPrice).HasPrecision(29, 10);
        line.Property(item => item.DiscountPercent).HasPrecision(9, 4);
        line.Property(item => item.Amount).HasPrecision(29, 10);
        line.HasIndex(item => new { item.CommercialTransactionId, item.AllocateProductionOrderId, item.ProductId, item.ProductPackingId }).IsUnique();
    }
}
