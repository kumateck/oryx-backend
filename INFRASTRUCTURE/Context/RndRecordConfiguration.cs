using DOMAIN.Entities.RndAnalyticalMethods;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace INFRASTRUCTURE.Context;

/// <summary>
/// Table rules for R&amp;D documents, deviations, materials, methods, stability and transfer. As with trials, nothing
/// cascades on delete, and the tables that hold raw entries are add-only by database trigger.
/// </summary>
internal static class RndRecordConfiguration
{
    internal sealed class Project : IEntityTypeConfiguration<RndProject>
    {
        public void Configure(EntityTypeBuilder<RndProject> builder)
        {
            builder.HasIndex(item => item.Code).IsUnique();
            builder.HasOne(item => item.RequestingDepartment).WithMany().HasForeignKey(item => item.RequestingDepartmentId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Document : IEntityTypeConfiguration<RndDocument>
    {
        public void Configure(EntityTypeBuilder<RndDocument> builder)
        {
            builder.HasIndex(item => new { item.Code, item.Version }).IsUnique();
            builder.HasIndex(item => new { item.RndProjectId, item.Kind });
            // Draft, in review or reviewed: one at a time, so two people cannot write rival versions.
            builder.HasIndex(item => item.Code, "IX_RndDocuments_OneOpen").IsUnique().HasFilter("\"Status\" IN (0, 1, 2) AND \"LockedAt\" IS NULL AND \"DeletedAt\" IS NULL");
            builder.HasOne(item => item.RndProject).WithMany().HasForeignKey(item => item.RndProjectId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Supersedes).WithMany().HasForeignKey(item => item.SupersedesId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndFormulation).WithMany().HasForeignKey(item => item.RndFormulationId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTechnologyTransfer).WithMany().HasForeignKey(item => item.RndTechnologyTransferId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Author).WithMany().HasForeignKey(item => item.AuthorId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.ReviewedBy).WithMany().HasForeignKey(item => item.ReviewedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.ApprovedBy).WithMany().HasForeignKey(item => item.ApprovedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class StageEntry : IEntityTypeConfiguration<RndStageEntry>
    {
        public void Configure(EntityTypeBuilder<RndStageEntry> builder)
        {
            builder.HasIndex(item => new { item.RndTrialStageId, item.Number }).IsUnique();
            builder.HasOne(item => item.RndTrialStage).WithMany(item => item.Entries).HasForeignKey(item => item.RndTrialStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Corrects).WithMany().HasForeignKey(item => item.CorrectsId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RecordedBy).WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Deviation : IEntityTypeConfiguration<RndDeviation>
    {
        public void Configure(EntityTypeBuilder<RndDeviation> builder)
        {
            builder.HasIndex(item => item.Code).IsUnique();
            builder.HasOne(item => item.RndProject).WithMany().HasForeignKey(item => item.RndProjectId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTrialBatch).WithMany().HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTrialStage).WithMany().HasForeignKey(item => item.RndTrialStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndStabilityStudy).WithMany().HasForeignKey(item => item.RndStabilityStudyId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTechnologyTransfer).WithMany().HasForeignKey(item => item.RndTechnologyTransferId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RaisedBy).WithMany().HasForeignKey(item => item.RaisedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.AssessedBy).WithMany().HasForeignKey(item => item.AssessedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.ClosedBy).WithMany().HasForeignKey(item => item.ClosedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Lot : IEntityTypeConfiguration<RndMaterialLot>
    {
        public void Configure(EntityTypeBuilder<RndMaterialLot> builder)
        {
            builder.HasIndex(item => item.Status);
            builder.HasOne(item => item.RndTrialBatch).WithMany().HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Material).WithMany().HasForeignKey(item => item.MaterialId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.MaterialBatch).WithMany().HasForeignKey(item => item.MaterialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.SourceShelf).WithMany().HasForeignKey(item => item.SourceShelfId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Warehouse).WithMany().HasForeignKey(item => item.WarehouseId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.UoM).WithMany().HasForeignKey(item => item.UoMId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RequestedBy).WithMany().HasForeignKey(item => item.RequestedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.IssuedBy).WithMany().HasForeignKey(item => item.IssuedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.ReconciledBy).WithMany().HasForeignKey(item => item.ReconciledById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Weighing : IEntityTypeConfiguration<RndWeighing>
    {
        public void Configure(EntityTypeBuilder<RndWeighing> builder)
        {
            builder.HasOne(item => item.RndMaterialLot).WithMany(item => item.Weighings).HasForeignKey(item => item.RndMaterialLotId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Corrects).WithMany().HasForeignKey(item => item.CorrectsId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.WeighedBy).WithMany().HasForeignKey(item => item.WeighedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class WeighingCheck : IEntityTypeConfiguration<RndWeighingCheck>
    {
        public void Configure(EntityTypeBuilder<RndWeighingCheck> builder)
        {
            builder.HasOne(item => item.RndWeighing).WithOne(item => item.Check).HasForeignKey<RndWeighingCheck>(item => item.RndWeighingId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.CheckedBy).WithMany().HasForeignKey(item => item.CheckedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class MethodRequirement : IEntityTypeConfiguration<RndMethodRequirement>
    {
        public void Configure(EntityTypeBuilder<RndMethodRequirement> builder)
        {
            builder.HasQueryFilter(item => item.DeletedAt == null);
            builder.HasOne(item => item.RndAnalyticalMethod).WithMany(item => item.Requirements).HasForeignKey(item => item.RndAnalyticalMethodId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class MethodResult : IEntityTypeConfiguration<RndMethodResult>
    {
        public void Configure(EntityTypeBuilder<RndMethodResult> builder)
        {
            builder.HasIndex(item => new { item.RndMethodRequirementId, item.EntryNumber }).IsUnique();
            builder.HasOne(item => item.RndMethodRequirement).WithMany(item => item.Results).HasForeignKey(item => item.RndMethodRequirementId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RecordedBy).WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Study : IEntityTypeConfiguration<RndStabilityStudy>
    {
        public void Configure(EntityTypeBuilder<RndStabilityStudy> builder)
        {
            builder.HasIndex(item => item.Code).IsUnique();
            builder.HasOne(item => item.RndProject).WithMany().HasForeignKey(item => item.RndProjectId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTrialBatch).WithMany().HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Protocol).WithMany().HasForeignKey(item => item.ProtocolId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.ClosedBy).WithMany().HasForeignKey(item => item.ClosedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Pull : IEntityTypeConfiguration<RndStabilityPullPoint>
    {
        public void Configure(EntityTypeBuilder<RndStabilityPullPoint> builder)
        {
            builder.HasIndex(item => new { item.RndStabilityStudyId, item.ConditionKey, item.TimePointMonths }).IsUnique();
            builder.HasIndex(item => item.DueDate);
            builder.HasOne(item => item.RndStabilityStudy).WithMany(item => item.PullPoints).HasForeignKey(item => item.RndStabilityStudyId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndStabilityChamber).WithMany().HasForeignKey(item => item.RndStabilityChamberId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.PulledBy).WithMany().HasForeignKey(item => item.PulledById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTestRequest).WithMany().HasForeignKey(item => item.RndTestRequestId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Transfer : IEntityTypeConfiguration<RndTechnologyTransfer>
    {
        public void Configure(EntityTypeBuilder<RndTechnologyTransfer> builder)
        {
            builder.HasIndex(item => item.Code).IsUnique();
            builder.HasOne(item => item.RndProject).WithMany().HasForeignKey(item => item.RndProjectId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndFormulation).WithMany().HasForeignKey(item => item.RndFormulationId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Procedure).WithMany().HasForeignKey(item => item.ProcedureId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.ExecutionStartedBy).WithMany().HasForeignKey(item => item.ExecutionStartedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.CompletedBy).WithMany().HasForeignKey(item => item.CompletedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Draft : IEntityTypeConfiguration<RndProductionDraft>
    {
        public void Configure(EntityTypeBuilder<RndProductionDraft> builder)
        {
            builder.HasIndex(item => new { item.RndTechnologyTransferId, item.Kind }).IsUnique();
            builder.HasOne(item => item.RndTechnologyTransfer).WithMany(item => item.Drafts).HasForeignKey(item => item.RndTechnologyTransferId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Product).WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.ProductionApprovedBy).WithMany().HasForeignKey(item => item.ProductionApprovedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.QualityApprovedBy).WithMany().HasForeignKey(item => item.QualityApprovedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RejectedBy).WithMany().HasForeignKey(item => item.RejectedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.BillOfMaterial).WithMany().HasForeignKey(item => item.BillOfMaterialId).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
