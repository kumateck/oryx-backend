using DOMAIN.Entities.Ehs;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<EhsReport> EhsReports => Set<EhsReport>();
    public DbSet<EhsReportType> EhsReportTypes => Set<EhsReportType>();
    public DbSet<EhsReportSite> EhsReportSites => Set<EhsReportSite>();
    public DbSet<EhsIncidentCost> EhsIncidentCosts => Set<EhsIncidentCost>();
    public DbSet<EhsPerson> EhsPeople => Set<EhsPerson>();
    public DbSet<EhsPersonInjury> EhsPersonInjuries => Set<EhsPersonInjury>();
    public DbSet<EhsInspection> EhsInspections => Set<EhsInspection>();
    public DbSet<EhsInspectionSite> EhsInspectionSites => Set<EhsInspectionSite>();
    public DbSet<EhsInspectionQuestion> EhsInspectionQuestions => Set<EhsInspectionQuestion>();
    public DbSet<EhsAudit> EhsAudits => Set<EhsAudit>();
    public DbSet<EhsAuditMember> EhsAuditMembers => Set<EhsAuditMember>();
    public DbSet<EhsAuditOutsider> EhsAuditOutsiders => Set<EhsAuditOutsider>();
    public DbSet<EhsFinding> EhsFindings => Set<EhsFinding>();
    public DbSet<EhsFindingSite> EhsFindingSites => Set<EhsFindingSite>();
    public DbSet<EhsFindingItem> EhsFindingItems => Set<EhsFindingItem>();
    public DbSet<EhsAction> EhsActions => Set<EhsAction>();
    public DbSet<EhsComment> EhsComments => Set<EhsComment>();
    public DbSet<EhsHistory> EhsHistory => Set<EhsHistory>();
    public DbSet<EhsFile> EhsFiles => Set<EhsFile>();
    public DbSet<EhsListItem> EhsListItems => Set<EhsListItem>();
    public DbSet<EhsRules> EhsRules => Set<EhsRules>();
    public DbSet<EhsHours> EhsHours => Set<EhsHours>();

    public DbSet<EhsChecklist> EhsChecklists => Set<EhsChecklist>();
    public DbSet<EhsChecklistQuestion> EhsChecklistQuestions => Set<EhsChecklistQuestion>();

    public DbSet<EhsRegulation> EhsRegulations => Set<EhsRegulation>();
    public DbSet<EhsRegulationType> EhsRegulationTypes => Set<EhsRegulationType>();
    public DbSet<EhsRegulationSite> EhsRegulationSites => Set<EhsRegulationSite>();
    public DbSet<EhsAssessment> EhsAssessments => Set<EhsAssessment>();
    public DbSet<EhsLicence> EhsLicences => Set<EhsLicence>();
    public DbSet<EhsLicenceSite> EhsLicenceSites => Set<EhsLicenceSite>();
    public DbSet<EhsLicenceTerm> EhsLicenceTerms => Set<EhsLicenceTerm>();

    private static void ConfigureEhs(ModelBuilder builder)
    {
        const string OneOwner = "(\"ReportId\" IS NULL) <> (\"InspectionId\" IS NULL)";
        const string Live = "\"DeletedAt\" IS NULL";

        builder.Entity<EhsReport>(report =>
        {
            report.HasQueryFilter(item => !item.DeletedAt.HasValue);
            report.Property(item => item.Version).IsConcurrencyToken();
            report.HasIndex(item => item.Number).IsUnique();
            report.HasIndex(item => new { item.Kind, item.Status, item.HappenedAt });
            report.HasOne(item => item.Site).WithMany().HasForeignKey(item => item.SiteId).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(item => item.Department).WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            // Every report has a reporter. It is optional here so that a deleted account does not take the report out of the lists with it.
            report.HasOne(item => item.ReportedBy).WithMany().HasForeignKey(item => item.ReportedById).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(item => item.ReportedFor).WithMany().HasForeignKey(item => item.ReportedForId).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(item => item.Severity).WithMany().HasForeignKey(item => item.SeverityId).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(item => item.ClosureRequestedBy).WithMany().HasForeignKey(item => item.ClosureRequestedById).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(item => item.ClosedBy).WithMany().HasForeignKey(item => item.ClosedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsReportType>(link =>
        {
            link.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Report.DeletedAt.HasValue);
            link.HasIndex(item => new { item.ReportId, item.TypeId }).IsUnique().HasFilter(Live);
            link.HasOne(item => item.Report).WithMany(item => item.Types).HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Type).WithMany().HasForeignKey(item => item.TypeId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsReportSite>(link =>
        {
            link.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Report.DeletedAt.HasValue);
            link.HasIndex(item => new { item.ReportId, item.SiteId }).IsUnique().HasFilter(Live);
            link.HasOne(item => item.Report).WithMany(item => item.OtherSites).HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Site).WithMany().HasForeignKey(item => item.SiteId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsIncidentCost>(cost =>
        {
            cost.ToTable("EhsIncidentCosts", table => table.HasCheckConstraint("CK_EhsIncidentCosts_Amounts", "\"Rate\" > 0 AND \"Quantity\" > 0 AND \"Total\" > 0"));
            cost.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Report.DeletedAt.HasValue);
            cost.Property(item => item.Rate).HasPrecision(18, 4);
            cost.Property(item => item.Quantity).HasPrecision(18, 4);
            cost.Property(item => item.Total).HasPrecision(24, 2);
            cost.HasOne(item => item.Report).WithMany(item => item.Costs).HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
            cost.HasOne(item => item.Type).WithMany().HasForeignKey(item => item.TypeId).OnDelete(DeleteBehavior.Restrict);
            cost.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            cost.HasOne(item => item.Action).WithMany().HasForeignKey(item => item.ActionId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsPerson>(person =>
        {
            person.ToTable("EhsPeople", table => 
            {
                table.HasCheckConstraint("CK_EhsPeople_Named", "\"EmployeeId\" IS NOT NULL OR \"Name\" IS NOT NULL");
                table.HasCheckConstraint("CK_EhsPeople_Days", "\"DaysAway\" >= 0 AND \"DaysRestricted\" >= 0");
            });
            person.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Report.DeletedAt.HasValue);
            person.HasOne(item => item.Report).WithMany(item => item.People).HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
            person.HasOne(item => item.Employee).WithMany().HasForeignKey(item => item.EmployeeId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsPersonInjury>(injury =>
        {
            injury.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Person.DeletedAt.HasValue && !item.Person.Report.DeletedAt.HasValue);
            injury.HasIndex(item => new { item.PersonId, item.InjuryTypeId }).IsUnique().HasFilter(Live);
            injury.HasOne(item => item.Person).WithMany(item => item.Injuries).HasForeignKey(item => item.PersonId).OnDelete(DeleteBehavior.Restrict);
            injury.HasOne(item => item.InjuryType).WithMany().HasForeignKey(item => item.InjuryTypeId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsInspection>(inspection =>
        {
            inspection.HasQueryFilter(item => !item.DeletedAt.HasValue);
            inspection.Property(item => item.Version).IsConcurrencyToken();
            inspection.HasIndex(item => item.Number).IsUnique();
            inspection.HasIndex(item => new { item.Kind, item.Status, item.DueDate });
            inspection.HasOne(item => item.Checklist).WithMany().HasForeignKey(item => item.ChecklistId).OnDelete(DeleteBehavior.Restrict);
            // Every inspection has an inspector. It is optional here so that a deleted account does not take the inspection out of the lists with it.
            inspection.HasOne(item => item.Inspector).WithMany().HasForeignKey(item => item.InspectorId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
            inspection.HasOne(item => item.ClosureRequestedBy).WithMany().HasForeignKey(item => item.ClosureRequestedById).OnDelete(DeleteBehavior.Restrict);
            inspection.HasOne(item => item.ClosedBy).WithMany().HasForeignKey(item => item.ClosedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsAudit>(audit =>
        {
            audit.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Inspection.DeletedAt.HasValue);
            audit.HasIndex(item => item.InspectionId).IsUnique();
            audit.HasOne(item => item.Inspection).WithOne(item => item.Audit).HasForeignKey<EhsAudit>(item => item.InspectionId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsAuditMember>(member =>
        {
            member.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Audit.DeletedAt.HasValue && !item.Audit.Inspection.DeletedAt.HasValue);
            member.HasIndex(item => new { item.AuditId, item.UserId }).IsUnique().HasFilter(Live);
            member.HasOne(item => item.Audit).WithMany(item => item.Members).HasForeignKey(item => item.AuditId).OnDelete(DeleteBehavior.Restrict);
            // Optional for the same reason as the inspector.
            member.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsAuditOutsider>(outsider =>
        {
            outsider.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Audit.DeletedAt.HasValue && !item.Audit.Inspection.DeletedAt.HasValue);
            outsider.HasOne(item => item.Audit).WithMany(item => item.Outsiders).HasForeignKey(item => item.AuditId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsInspectionSite>(link =>
        {
            link.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Inspection.DeletedAt.HasValue);
            link.HasIndex(item => new { item.InspectionId, item.SiteId }).IsUnique().HasFilter(Live);
            link.HasOne(item => item.Inspection).WithMany(item => item.Sites).HasForeignKey(item => item.InspectionId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Site).WithMany().HasForeignKey(item => item.SiteId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsInspectionQuestion>(question =>
        {
            question.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Inspection.DeletedAt.HasValue);
            question.HasIndex(item => new { item.InspectionId, item.Order });
            question.HasOne(item => item.Inspection).WithMany(item => item.Questions).HasForeignKey(item => item.InspectionId).OnDelete(DeleteBehavior.Restrict);
            question.HasOne(item => item.AnsweredBy).WithMany().HasForeignKey(item => item.AnsweredById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsFinding>(finding =>
        {
            finding.ToTable(table => table.HasCheckConstraint("CK_EhsFindings_OneRecord", OneOwner));
            finding.HasQueryFilter(item => !item.DeletedAt.HasValue);
            finding.HasOne(item => item.Report).WithMany(item => item.Findings).HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
            finding.HasOne(item => item.Inspection).WithMany(item => item.Findings).HasForeignKey(item => item.InspectionId).OnDelete(DeleteBehavior.Restrict);
            finding.HasOne(item => item.Question).WithMany().HasForeignKey(item => item.QuestionId).OnDelete(DeleteBehavior.Restrict);
            finding.HasOne(item => item.Type).WithMany().HasForeignKey(item => item.TypeId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsFindingSite>(link =>
        {
            link.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Finding.DeletedAt.HasValue);
            link.HasIndex(item => new { item.FindingId, item.SiteId }).IsUnique().HasFilter(Live);
            link.HasOne(item => item.Finding).WithMany(item => item.Sites).HasForeignKey(item => item.FindingId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Site).WithMany().HasForeignKey(item => item.SiteId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsFindingItem>(link =>
        {
            link.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Finding.DeletedAt.HasValue);
            link.HasIndex(item => new { item.FindingId, item.ItemId }).IsUnique().HasFilter(Live);
            link.HasOne(item => item.Finding).WithMany(item => item.Items).HasForeignKey(item => item.FindingId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Item).WithMany().HasForeignKey(item => item.ItemId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsAction>(action =>
        {
            action.ToTable(table => table.HasCheckConstraint("CK_EhsActions_OneRecord", "num_nonnulls(\"ReportId\", \"InspectionId\", \"RegulationId\", \"LicenceId\") = 1"));
            action.HasQueryFilter(item => !item.DeletedAt.HasValue);
            action.Property(item => item.Version).IsConcurrencyToken();
            action.HasIndex(item => item.Number).IsUnique();
            action.HasIndex(item => new { item.ResponsibleId, item.Status, item.DueDate });
            action.HasOne(item => item.Report).WithMany(item => item.Actions).HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
            action.HasOne(item => item.Inspection).WithMany(item => item.Actions).HasForeignKey(item => item.InspectionId).OnDelete(DeleteBehavior.Restrict);
            action.HasOne(item => item.Regulation).WithMany(item => item.Actions).HasForeignKey(item => item.RegulationId).OnDelete(DeleteBehavior.Restrict);
            action.HasOne(item => item.Licence).WithMany(item => item.Actions).HasForeignKey(item => item.LicenceId).OnDelete(DeleteBehavior.Restrict);
            action.HasOne(item => item.Finding).WithMany().HasForeignKey(item => item.FindingId).OnDelete(DeleteBehavior.Restrict);
            // Optional for the same reason as the reporter.
            action.HasOne(item => item.Responsible).WithMany().HasForeignKey(item => item.ResponsibleId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
            action.HasOne(item => item.ClosedBy).WithMany().HasForeignKey(item => item.ClosedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsComment>(comment =>
        {
            comment.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Action.DeletedAt.HasValue);
            comment.HasOne(item => item.Action).WithMany(item => item.Comments).HasForeignKey(item => item.ActionId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsHistory>(line =>
        {
            line.ToTable("EhsHistory", table => table.HasCheckConstraint("CK_EhsHistory_OneRecord", "num_nonnulls(\"ReportId\", \"InspectionId\", \"ChecklistId\", \"RegulationId\", \"LicenceId\") = 1"));
            line.HasQueryFilter(item => !item.DeletedAt.HasValue);
            line.HasOne(item => item.Report).WithMany().HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Inspection).WithMany().HasForeignKey(item => item.InspectionId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Regulation).WithMany().HasForeignKey(item => item.RegulationId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Licence).WithMany().HasForeignKey(item => item.LicenceId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Checklist).WithMany().HasForeignKey(item => item.ChecklistId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsFile>(file =>
        {
            file.ToTable(table => table.HasCheckConstraint("CK_EhsFiles_OneOwner", "num_nonnulls(\"ReportId\", \"InspectionId\", \"FindingId\", \"ActionId\", \"RegulationId\", \"AssessmentId\", \"LicenceTermId\", \"TrainingRecordId\") = 1"));
            file.HasQueryFilter(item => !item.DeletedAt.HasValue);
            file.HasOne(item => item.Report).WithMany().HasForeignKey(item => item.ReportId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.Inspection).WithMany().HasForeignKey(item => item.InspectionId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.Finding).WithMany().HasForeignKey(item => item.FindingId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.Action).WithMany().HasForeignKey(item => item.ActionId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.Regulation).WithMany().HasForeignKey(item => item.RegulationId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.Assessment).WithMany().HasForeignKey(item => item.AssessmentId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.LicenceTerm).WithMany().HasForeignKey(item => item.LicenceTermId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.TrainingRecord).WithMany().HasForeignKey(item => item.TrainingRecordId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.Question).WithMany().HasForeignKey(item => item.QuestionId).OnDelete(DeleteBehavior.Restrict);
            file.HasOne(item => item.Comment).WithMany().HasForeignKey(item => item.CommentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsChecklist>(checklist =>
        {
            checklist.HasQueryFilter(item => !item.DeletedAt.HasValue);
            checklist.Property(item => item.Version).IsConcurrencyToken();
            checklist.HasIndex(item => item.NameKey).IsUnique().HasFilter(Live);
        });
        builder.Entity<EhsChecklistQuestion>(question =>
        {
            question.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Checklist.DeletedAt.HasValue);
            question.HasIndex(item => new { item.ChecklistId, item.Order });
            question.HasOne(item => item.Checklist).WithMany(item => item.Questions).HasForeignKey(item => item.ChecklistId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsRegulation>(regulation =>
        {
            regulation.HasQueryFilter(item => !item.DeletedAt.HasValue);
            regulation.Property(item => item.Version).IsConcurrencyToken();
            regulation.HasIndex(item => item.ReferenceKey).IsUnique().HasFilter(Live);
            regulation.HasOne(item => item.GoverningBody).WithMany().HasForeignKey(item => item.GoverningBodyId).OnDelete(DeleteBehavior.Restrict);
            // Optional for the same reason as the inspector.
            regulation.HasOne(item => item.Responsible).WithMany().HasForeignKey(item => item.ResponsibleId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsRegulationType>(link =>
        {
            link.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Regulation.DeletedAt.HasValue);
            link.HasIndex(item => new { item.RegulationId, item.TypeId }).IsUnique().HasFilter(Live);
            link.HasOne(item => item.Regulation).WithMany(item => item.Types).HasForeignKey(item => item.RegulationId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Type).WithMany().HasForeignKey(item => item.TypeId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsRegulationSite>(link =>
        {
            link.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Regulation.DeletedAt.HasValue);
            link.HasIndex(item => new { item.RegulationId, item.SiteId }).IsUnique().HasFilter(Live);
            link.HasOne(item => item.Regulation).WithMany(item => item.Sites).HasForeignKey(item => item.RegulationId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Site).WithMany().HasForeignKey(item => item.SiteId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsAssessment>(assessment =>
        {
            assessment.ToTable(table => table.HasCheckConstraint("CK_EhsAssessments_NextCheck", "\"NextCheck\" > \"Day\""));
            assessment.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Regulation.DeletedAt.HasValue);
            assessment.HasIndex(item => new { item.RegulationId, item.Day });
            assessment.HasOne(item => item.Regulation).WithMany(item => item.Assessments).HasForeignKey(item => item.RegulationId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsLicence>(licence =>
        {
            licence.HasQueryFilter(item => !item.DeletedAt.HasValue);
            licence.Property(item => item.Version).IsConcurrencyToken();
            licence.HasOne(item => item.Regulation).WithMany(item => item.Licences).HasForeignKey(item => item.RegulationId).OnDelete(DeleteBehavior.Restrict);
            licence.HasOne(item => item.IssuedBy).WithMany().HasForeignKey(item => item.IssuedById).OnDelete(DeleteBehavior.Restrict);
            // Optional for the same reason as the inspector.
            licence.HasOne(item => item.Responsible).WithMany().HasForeignKey(item => item.ResponsibleId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsLicenceSite>(link =>
        {
            link.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Licence.DeletedAt.HasValue);
            link.HasIndex(item => new { item.LicenceId, item.SiteId }).IsUnique().HasFilter(Live);
            link.HasOne(item => item.Licence).WithMany(item => item.Sites).HasForeignKey(item => item.LicenceId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Site).WithMany().HasForeignKey(item => item.SiteId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsLicenceTerm>(term =>
        {
            term.ToTable(table =>
            {
                table.HasCheckConstraint("CK_EhsLicenceTerms_Days", "\"LastDay\" IS NULL OR \"LastDay\" >= \"FirstDay\"");
                table.HasCheckConstraint("CK_EhsLicenceTerms_Withdrawn", "(\"WithdrawnAt\" IS NULL) = (\"WithdrawReason\" IS NULL)");
            });
            term.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Licence.DeletedAt.HasValue);
            term.HasIndex(item => new { item.LicenceId, item.FirstDay });
            term.HasOne(item => item.Licence).WithMany(item => item.Terms).HasForeignKey(item => item.LicenceId).OnDelete(DeleteBehavior.Restrict);
            term.HasOne(item => item.WithdrawnBy).WithMany().HasForeignKey(item => item.WithdrawnById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsListItem>(item =>
        {
            item.HasQueryFilter(row => !row.DeletedAt.HasValue);
            item.HasIndex(row => new { row.Kind, row.NameKey }).IsUnique().HasFilter(Live);
        });
        builder.Entity<EhsHours>(hours =>
        {
            hours.ToTable("EhsHours", table => table.HasCheckConstraint("CK_EhsHours_Amounts", "\"Hours\" >= 0 AND \"People\" >= 0"));
            hours.HasQueryFilter(item => !item.DeletedAt.HasValue);
            hours.Property(item => item.Hours).HasPrecision(14, 2);
            hours.Property(item => item.Version).IsConcurrencyToken();
            hours.HasIndex(item => new { item.Month, item.SiteId, item.Workers }).IsUnique().HasFilter(Live);
            hours.HasOne(item => item.Site).WithMany().HasForeignKey(item => item.SiteId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<EhsRules>(rules =>
        {
            // Rows from before this rule keep the ILO's base.
            rules.Property(item => item.InjuryRateHours).HasDefaultValue(1_000_000);
            rules.Property(item => item.Version).IsConcurrencyToken();
            rules.ToTable("EhsRules", table =>
            {
                table.HasCheckConstraint("CK_EhsRules_OnlyOne", $"\"Id\" = '{DOMAIN.Entities.Ehs.EhsRules.OnlyId}'");
                table.HasCheckConstraint("CK_EhsRules_ComplianceDays", "\"WarnLicenceDaysBefore\" BETWEEN 0 AND 365 AND \"RemindCheckDaysBefore\" BETWEEN 0 AND 365");
                table.HasCheckConstraint("CK_EhsRules_Days", "\"RemindDaysBefore\" BETWEEN 0 AND 60 AND \"RepeatOverdueDays\" BETWEEN 1 AND 60");
                table.HasCheckConstraint("CK_EhsRules_RateHours", "\"InjuryRateHours\" IN (200000, 1000000)");
            });
        });
    }
}
