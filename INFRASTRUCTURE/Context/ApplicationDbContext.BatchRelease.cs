using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Users;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    private static void ConfigureBatchRelease(ModelBuilder builder)
    {
        builder.Entity<ProductionActivityStep>(step =>
        {
            step.HasOne(item => item.StartedBy).WithMany().HasForeignKey(item => item.StartedById).OnDelete(DeleteBehavior.Restrict);
            step.HasOne(item => item.CompletedBy).WithMany().HasForeignKey(item => item.CompletedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ProductReleaseTestRevision>(revision =>
        {
            revision.HasIndex(item => new { item.ProductId, item.Number }).IsUnique();
            revision.HasOne(item => item.Product).WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
            revision.HasOne(item => item.ChangedBy).WithMany().HasForeignKey(item => item.ChangedById).OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Records who started and who completed a production step. Issue, requisitions, packing, transfers and test results
    /// all move steps on, so it is done here, where no route can leave it out. Work done by the system names nobody.
    /// </summary>
    private void RecordProductionStepPeople()
    {
        foreach (var entry in ChangeTracker.Entries<ProductionActivityStep>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            var step = entry.Entity;
            bool Became(ProductionStatus status) => step.Status == status
                && (entry.State == EntityState.Added || entry.Property(item => item.Status).OriginalValue != status);
            bool Dated(DateTime? now, string property) => now.HasValue
                && (entry.State == EntityState.Added || (DateTime?)entry.Property(property).OriginalValue != now);

            if (Became(ProductionStatus.InProgress) || Dated(step.StartedAt, nameof(step.StartedAt))) step.StartedById = CurrentActorId;
            if (Became(ProductionStatus.Completed) || Dated(step.CompletedAt, nameof(step.CompletedAt))) step.CompletedById = CurrentActorId;
        }
    }
}
