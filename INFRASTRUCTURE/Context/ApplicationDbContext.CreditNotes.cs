using DOMAIN.Entities.Costing;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();
    public DbSet<CreditNoteLine> CreditNoteLines => Set<CreditNoteLine>();

    private static void ConfigureCreditNotes(ModelBuilder builder)
    {
        var note = builder.Entity<CreditNote>();
        note.HasQueryFilter(item => item.DeletedAt == null);
        note.Property(item => item.Version).IsConcurrencyToken();
        note.Property(item => item.TotalAmount).HasPrecision(29, 10);
        note.HasIndex(item => new { item.SerialYear, item.Serial }).IsUnique().HasFilter("\"Serial\" IS NOT NULL");
        note.HasIndex(item => item.Status);
        note.HasOne(item => item.Customer).WithMany().HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
        note.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        note.HasMany(item => item.Lines).WithOne(item => item.CreditNote).HasForeignKey(item => item.CreditNoteId).OnDelete(DeleteBehavior.Cascade);
        var line = builder.Entity<CreditNoteLine>();
        line.HasIndex(item => new { item.AllocateProductionOrderId, item.FinishedGoodsTransferNoteId });
        line.Property(item => item.Quantity).HasPrecision(29, 10);
        line.Property(item => item.UnitPrice).HasPrecision(29, 10);
        line.Property(item => item.Amount).HasPrecision(29, 10);
    }
}
