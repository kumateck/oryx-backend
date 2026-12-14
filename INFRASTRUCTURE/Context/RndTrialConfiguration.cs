using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace INFRASTRUCTURE.Context;

/// <summary>
/// Table rules for R&amp;D trials and their test requests. Nothing here cascades on delete: a trial record is kept whole.
/// The event, signature and result tables are also protected by database triggers, added in the migration.
/// </summary>
internal static class RndTrialConfiguration
{
    internal sealed class Trial : IEntityTypeConfiguration<RndTrialBatch>
    {
        public void Configure(EntityTypeBuilder<RndTrialBatch> builder)
        {
            builder.HasIndex(item => item.BatchCode).IsUnique();
            builder.HasOne(item => item.Procedure).WithMany().HasForeignKey(item => item.ProcedureId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTechnologyTransfer).WithMany().HasForeignKey(item => item.RndTechnologyTransferId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.StartedBy).WithMany().HasForeignKey(item => item.StartedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.EndedBy).WithMany().HasForeignKey(item => item.EndedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RecordReviewedBy).WithMany().HasForeignKey(item => item.RecordReviewedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Formulation : IEntityTypeConfiguration<RndFormulation>
    {
        public void Configure(EntityTypeBuilder<RndFormulation> builder)
        {
            builder.HasIndex(item => new { item.RndProjectId, item.Version }).IsUnique();
            builder.HasOne(item => item.Supersedes).WithMany().HasForeignKey(item => item.SupersedesId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    /// <summary>Editing a draft replaces its lines; the replaced ones are kept, marked deleted, and must not be read back.</summary>
    internal sealed class FormulationItem : IEntityTypeConfiguration<RndFormulationItem>
    {
        public void Configure(EntityTypeBuilder<RndFormulationItem> builder) => builder.HasQueryFilter(item => item.DeletedAt == null);
    }

    internal sealed class FormulationItemSubstitute : IEntityTypeConfiguration<RndFormulationItemSubstitute>
    {
        public void Configure(EntityTypeBuilder<RndFormulationItemSubstitute> builder) =>
            builder.HasQueryFilter(item => item.DeletedAt == null && item.RndFormulationItem.DeletedAt == null);
    }

    internal sealed class Stage : IEntityTypeConfiguration<RndTrialStage>
    {
        public void Configure(EntityTypeBuilder<RndTrialStage> builder)
        {
            builder.HasOne(item => item.RndTrialBatch).WithMany(item => item.Stages).HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RepeatsStage).WithMany().HasForeignKey(item => item.RepeatsStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.StartedBy).WithMany().HasForeignKey(item => item.StartedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.FinishedBy).WithMany().HasForeignKey(item => item.FinishedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasIndex(item => item.RndTrialBatchId, "IX_RndTrialStages_OneRunning").IsUnique()
                .HasFilter("\"Status\" = 1 AND \"DeletedAt\" IS NULL");
        }
    }

    internal sealed class FormulaLine : IEntityTypeConfiguration<RndTrialFormulaLine>
    {
        public void Configure(EntityTypeBuilder<RndTrialFormulaLine> builder)
        {
            builder.HasOne(item => item.RndTrialBatch).WithMany(item => item.FormulaLines).HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.Material).WithMany().HasForeignKey(item => item.MaterialId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Event : IEntityTypeConfiguration<RndEvent>
    {
        public void Configure(EntityTypeBuilder<RndEvent> builder)
        {
            builder.HasOne(item => item.RndTrialBatch).WithMany().HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndProject).WithMany().HasForeignKey(item => item.RndProjectId).OnDelete(DeleteBehavior.Restrict);
            builder.HasIndex(item => new { item.Subject, item.SubjectId });
            builder.HasOne(item => item.Actor).WithMany().HasForeignKey(item => item.ActorId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<RndTrialStage>().WithMany().HasForeignKey(item => item.RndTrialStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne<RndTestRequest>().WithMany().HasForeignKey(item => item.RndTestRequestId).OnDelete(DeleteBehavior.Restrict);
            builder.HasIndex(item => new { item.RndTrialBatchId, item.OccurredAt });
        }
    }

    internal sealed class Signature : IEntityTypeConfiguration<RndSignature>
    {
        public void Configure(EntityTypeBuilder<RndSignature> builder)
        {
            builder.HasOne(item => item.RndTrialBatch).WithMany().HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTestRequest).WithMany().HasForeignKey(item => item.RndTestRequestId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndProject).WithMany().HasForeignKey(item => item.RndProjectId).OnDelete(DeleteBehavior.Restrict);
            builder.HasIndex(item => new { item.Subject, item.SubjectId });
            builder.HasOne(item => item.SignedBy).WithMany().HasForeignKey(item => item.SignedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class TestRequest : IEntityTypeConfiguration<RndTestRequest>
    {
        public void Configure(EntityTypeBuilder<RndTestRequest> builder)
        {
            builder.HasIndex(item => item.Code).IsUnique();
            builder.HasIndex(item => item.ArNumber).IsUnique();
            builder.HasIndex(item => item.Status);
            builder.HasOne(item => item.RndTrialBatch).WithMany().HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndTrialStage).WithMany().HasForeignKey(item => item.RndTrialStageId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndStabilityStudy).WithMany().HasForeignKey(item => item.RndStabilityStudyId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.SampleUoM).WithMany().HasForeignKey(item => item.SampleUoMId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RequestedBy).WithMany().HasForeignKey(item => item.RequestedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.SampledBy).WithMany().HasForeignKey(item => item.SampledById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.ReceivedBy).WithMany().HasForeignKey(item => item.ReceivedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedById).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class Test : IEntityTypeConfiguration<RndTestRequestTest>
    {
        public void Configure(EntityTypeBuilder<RndTestRequestTest> builder)
        {
            builder.HasOne(item => item.RndTestRequest).WithMany(item => item.Tests).HasForeignKey(item => item.RndTestRequestId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RndAnalyticalMethod).WithMany().HasForeignKey(item => item.RndAnalyticalMethodId).OnDelete(DeleteBehavior.Restrict);
        }
    }

    internal sealed class TestResult : IEntityTypeConfiguration<RndTestResult>
    {
        public void Configure(EntityTypeBuilder<RndTestResult> builder)
        {
            builder.HasIndex(item => new { item.RndTestRequestTestId, item.EntryNumber }).IsUnique();
            builder.HasOne(item => item.RndTestRequestTest).WithMany(item => item.Results).HasForeignKey(item => item.RndTestRequestTestId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.CorrectsResult).WithMany().HasForeignKey(item => item.CorrectsResultId).OnDelete(DeleteBehavior.Restrict);
            builder.HasOne(item => item.RecordedBy).WithMany().HasForeignKey(item => item.RecordedById).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
