using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

/// <summary>Bank facilities, loans, letters of credit, import collections, guarantees and promises to banks.</summary>
public partial class ApplicationDbContext
{
    private static void ConfigureFinanceFunding(ModelBuilder builder)
    {
        builder.Entity<FinanceFacility>(facility =>
        {
            facility.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            facility.HasIndex(item => new { item.CompanyId, item.Name }).IsUnique();
            facility.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            facility.HasOne(item => item.Bank).WithMany().HasForeignKey(item => item.BankId).OnDelete(DeleteBehavior.Restrict);
            facility.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            facility.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            facility.HasMany(item => item.Limits).WithOne(item => item.Facility).HasForeignKey(item => item.FacilityId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFacilityLimit>(limit =>
        {
            limit.Property(item => item.Limit).HasPrecision(29, 10);
            limit.ToTable(table => table.HasCheckConstraint("CK_FinanceFacilityLimits_Limit", "\"Limit\" > 0 AND \"ExpiresOn\" > \"FromDate\""));
            limit.HasIndex(item => new { item.FacilityId, item.Version }).IsUnique();
            limit.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            limit.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFunding>(funding =>
        {
            KeepAsJson(funding, item => item.Papers);
            funding.Property(item => item.MarginPercent).HasPrecision(9, 4);
            funding.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            funding.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique().HasFilter("\"Status\" <> 5").HasDatabaseName("IX_FinanceFundings_OneLiveNumber");
            funding.HasIndex(item => new { item.CompanyId, item.Kind, item.Status });
            funding.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            funding.HasOne(item => item.Facility).WithMany().HasForeignKey(item => item.FacilityId).OnDelete(DeleteBehavior.Restrict);
            funding.HasOne(item => item.Bank).WithMany().HasForeignKey(item => item.BankId).OnDelete(DeleteBehavior.Restrict);
            funding.HasOne(item => item.Beneficiary).WithMany().HasForeignKey(item => item.BeneficiaryId).OnDelete(DeleteBehavior.Restrict);
            funding.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            funding.HasOne(item => item.Pays).WithMany().HasForeignKey(item => item.PaysId).OnDelete(DeleteBehavior.Restrict);
            funding.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            funding.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
            funding.HasMany(item => item.Terms).WithOne(item => item.Funding).HasForeignKey(item => item.FundingId).OnDelete(DeleteBehavior.Restrict);
            funding.HasMany(item => item.Steps).WithOne(item => item.Funding).HasForeignKey(item => item.FundingId).OnDelete(DeleteBehavior.Restrict);
            funding.HasMany(item => item.Moves).WithOne(item => item.Funding).HasForeignKey(item => item.FundingId).OnDelete(DeleteBehavior.Restrict);
            funding.HasMany(item => item.Documents).WithOne(item => item.Funding).HasForeignKey(item => item.FundingId).OnDelete(DeleteBehavior.Restrict);
            funding.HasMany(item => item.Orders).WithOne(item => item.Funding).HasForeignKey(item => item.FundingId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFundingTerms>(terms =>
        {
            KeepAsJson(terms, item => item.Instalments);
            terms.Property(item => item.Amount).HasPrecision(29, 10);
            terms.Property(item => item.Rate).HasPrecision(12, 6);
            terms.Property(item => item.TolerancePercent).HasPrecision(9, 4);
            terms.ToTable(table => table.HasCheckConstraint("CK_FinanceFundingTerms_Terms", "\"Amount\" > 0 AND \"Rate\" >= 0 AND \"TolerancePercent\" >= 0"));
            terms.HasIndex(item => new { item.FundingId, item.Version }).IsUnique();
            terms.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            terms.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFundingStep>(step =>
        {
            step.Property(item => item.Amount).HasPrecision(29, 10);
            step.Property(item => item.Principal).HasPrecision(29, 10);
            step.ToTable(table => table.HasCheckConstraint("CK_FinanceFundingSteps_Owner", "(\"FundingId\" IS NULL) <> (\"FacilityId\" IS NULL)"));
            step.HasIndex(item => new { item.FundingId, item.Order }).IsUnique().HasFilter("\"FundingId\" IS NOT NULL");
            step.HasIndex(item => new { item.CompanyId, item.RequestId });
            step.HasIndex(item => item.EntryId);
            step.HasIndex(item => item.UndoesStepId).IsUnique();
            step.HasOne(item => item.Facility).WithMany().HasForeignKey(item => item.FacilityId).OnDelete(DeleteBehavior.Restrict);
            step.HasOne(item => item.Documents).WithMany().HasForeignKey(item => item.DocumentsId).OnDelete(DeleteBehavior.Restrict);
            step.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            step.HasOne(item => item.UndoesStep).WithMany().HasForeignKey(item => item.UndoesStepId).OnDelete(DeleteBehavior.Restrict);
            step.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFundingMove>(move =>
        {
            move.Property(item => item.Amount).HasPrecision(29, 10);
            move.Property(item => item.Ledger).HasPrecision(29, 10);
            move.HasIndex(item => new { item.EntryId, item.Role }).IsUnique();
            move.HasIndex(item => new { item.FundingId, item.Role });
            move.HasIndex(item => new { item.CompanyId, item.Role });
            move.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFundingDocuments>(papers =>
        {
            KeepAsJson(papers, item => item.Differences);
            papers.Property(item => item.Amount).HasPrecision(29, 10);
            papers.HasIndex(item => new { item.FundingId, item.RequestId }).IsUnique();
            papers.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            papers.HasOne(item => item.AnsweredBy).WithMany().HasForeignKey(item => item.AnsweredById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFundingOrder>(order =>
        {
            order.Property(item => item.Total).HasPrecision(29, 10);
            order.Property(item => item.Quantity).HasPrecision(29, 10);
            order.HasIndex(item => new { item.FundingId, item.PurchaseOrderId }).IsUnique();
        });
        builder.Entity<FinanceCovenant>(covenant =>
        {
            covenant.Property(item => item.Limit).HasPrecision(29, 10);
            covenant.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            covenant.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            covenant.HasOne(item => item.Facility).WithMany().HasForeignKey(item => item.FacilityId).OnDelete(DeleteBehavior.Restrict);
            covenant.HasOne(item => item.Funding).WithMany().HasForeignKey(item => item.FundingId).OnDelete(DeleteBehavior.Restrict);
            covenant.HasOne(item => item.Owner).WithMany().HasForeignKey(item => item.OwnerId).OnDelete(DeleteBehavior.Restrict);
            covenant.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            covenant.HasMany(item => item.Tests).WithOne(item => item.Covenant).HasForeignKey(item => item.CovenantId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceCovenantTest>(test =>
        {
            test.Property(item => item.Value).HasPrecision(29, 10);
            test.Property(item => item.Limit).HasPrecision(29, 10);
            test.HasIndex(item => new { item.CovenantId, item.TestedOn }).IsUnique();
            test.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFundingPayment>(payment =>
        {
            payment.Property(item => item.Amount).HasPrecision(29, 10);
            payment.Property(item => item.Form).HasColumnType("jsonb");
            payment.ToTable(table => table.HasCheckConstraint("CK_FinanceFundingPayments_Owner", "(\"FundingId\" IS NULL) <> (\"FacilityId\" IS NULL)"));
            payment.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            payment.HasIndex(item => new { item.CompanyId, item.Status });
            payment.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            payment.HasOne(item => item.Funding).WithMany().HasForeignKey(item => item.FundingId).OnDelete(DeleteBehavior.Restrict);
            payment.HasOne(item => item.Facility).WithMany().HasForeignKey(item => item.FacilityId).OnDelete(DeleteBehavior.Restrict);
            payment.HasOne(item => item.Documents).WithMany().HasForeignKey(item => item.DocumentsId).OnDelete(DeleteBehavior.Restrict);
            payment.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            payment.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceFundingSetting>(setting =>
        {
            setting.Property(item => item.InterestCheckPercent).HasPrecision(9, 4);
            setting.Property(item => item.RateCheckPercent).HasPrecision(9, 4);
            setting.HasIndex(item => new { item.CompanyId, item.Version }).IsUnique();
            setting.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            setting.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            setting.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
