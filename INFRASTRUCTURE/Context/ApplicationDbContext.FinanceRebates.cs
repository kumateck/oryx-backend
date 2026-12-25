using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    private static void ConfigureFinanceRebates(ModelBuilder builder)
    {
        builder.Entity<FinanceRebateAgreement>(agreement =>
        {
            KeepAsJson(agreement, item => item.Items);
            KeepAsJson(agreement, item => item.Steps);
            agreement.Property(item => item.Items).IsRequired();
            agreement.Property(item => item.Steps).IsRequired();
            agreement.Property(item => item.GrowthBase).HasPrecision(29, 10);
            agreement.ToTable(table => table.HasCheckConstraint("CK_FinanceRebateAgreements_Terms", "\"EndDate\" >= \"StartDate\" AND (\"GrowthBase\" IS NULL OR \"GrowthBase\" > 0) AND \"ClaimDays\" >= 0 AND \"CreditDays\" >= 0"));
            agreement.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            agreement.HasIndex(item => new { item.CompanyId, item.PartyId });
            agreement.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            agreement.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            agreement.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            agreement.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            agreement.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
            agreement.HasOne(item => item.EndedBy).WithMany().HasForeignKey(item => item.EndedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceRebateChange>(change =>
        {
            KeepAsJson(change, item => item.Shares);
            change.Property(item => item.Shares).IsRequired();
            foreach (var amount in new[] { nameof(FinanceRebateChange.Counted), nameof(FinanceRebateChange.Total), nameof(FinanceRebateChange.Amount) }) change.Property<decimal>(amount).HasPrecision(29, 10);
            change.Property(item => item.ExpectedTotal).HasPrecision(29, 10);
            change.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            change.HasIndex(item => item.AgreementId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceRebateChanges_OneWaiting");
            change.HasIndex(item => new { item.CompanyId, item.AgreementId, item.Date });
            change.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.Agreement).WithMany().HasForeignKey(item => item.AgreementId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.Claim).WithMany().HasForeignKey(item => item.ClaimId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceRebateClaim>(claim =>
        {
            claim.Property(item => item.Amount).HasPrecision(29, 10);
            claim.ToTable(table => table.HasCheckConstraint("CK_FinanceRebateClaims_Amount", "\"Amount\" > 0"));
            claim.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            claim.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique();
            claim.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            claim.HasOne(item => item.Agreement).WithMany().HasForeignKey(item => item.AgreementId).OnDelete(DeleteBehavior.Restrict);
            claim.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceRebateCredit>(credit =>
        {
            credit.Property(item => item.Amount).HasPrecision(29, 10);
            credit.ToTable(table => table.HasCheckConstraint("CK_FinanceRebateCredits_Amount", "\"Amount\" > 0"));
            credit.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            credit.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            credit.HasOne(item => item.Claim).WithMany().HasForeignKey(item => item.ClaimId).OnDelete(DeleteBehavior.Restrict);
            credit.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
