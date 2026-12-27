using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    private static void ConfigureFinanceGroups(ModelBuilder builder)
    {
        builder.Entity<FinanceGroup>(group =>
        {
            group.Property(item => item.Version).IsConcurrencyToken();
            group.HasIndex(item => item.Name).IsUnique();
            group.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            group.HasOne(item => item.ParentCompany).WithMany().HasForeignKey(item => item.ParentCompanyId).OnDelete(DeleteBehavior.Restrict);
            group.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupMember>(member =>
        {
            member.HasIndex(item => new { item.GroupId, item.UserId }).IsUnique();
            member.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            member.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupCompany>(company =>
        {
            company.HasIndex(item => item.CompanyId).IsUnique();
            company.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            company.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceOwnershipChange>(change =>
        {
            change.Property(item => item.Share).HasPrecision(9, 6);
            change.Property(item => item.Price).HasPrecision(29, 10);
            change.Property(item => item.Cost).HasPrecision(29, 10);
            change.ToTable(table => table.HasCheckConstraint("CK_FinanceOwnershipChanges_Share", "\"Share\" >= 0 AND \"Share\" <= 100 AND \"Price\" >= 0"));
            change.HasIndex(item => new { item.CompanyId, item.Date }).IsUnique().HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceOwnershipChanges_OneLivePerDay");
            change.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupRate>(rate =>
        {
            rate.Property(item => item.Rate).HasPrecision(29, 10);
            rate.ToTable(table => table.HasCheckConstraint("CK_FinanceGroupRates_Rate", "\"Rate\" > 0 AND \"BaseCurrencyId\" <> \"QuoteCurrencyId\""));
            rate.HasIndex(item => new { item.GroupId, item.Kind, item.BaseCurrencyId, item.QuoteCurrencyId, item.Date }).IsUnique().HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceGroupRates_OneLivePerDay");
            rate.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.BaseCurrency).WithMany().HasForeignKey(item => item.BaseCurrencyId).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.QuoteCurrency).WithMany().HasForeignKey(item => item.QuoteCurrencyId).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupInflation>(answer =>
        {
            answer.HasIndex(item => new { item.GroupId, item.CurrencyId, item.Year }).IsUnique();
            answer.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            answer.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            answer.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupAccount>(account =>
        {
            account.Property(item => item.Version).IsConcurrencyToken();
            account.HasIndex(item => new { item.GroupId, item.Number }).IsUnique();
            account.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupAccountMatch>(match =>
        {
            match.HasIndex(item => item.AccountId).IsUnique();
            match.HasIndex(item => new { item.GroupId, item.CompanyId });
            match.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            match.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
            match.HasOne(item => item.GroupAccount).WithMany().HasForeignKey(item => item.GroupAccountId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceDealing>(dealing =>
        {
            KeepAsJson(dealing, item => item.Lots);
            foreach (var amount in new[] { nameof(FinanceDealing.Amount), nameof(FinanceDealing.ClaimLedger), nameof(FinanceDealing.DebtLedger) }) dealing.Property<decimal>(amount).HasPrecision(29, 10);
            dealing.Property(item => item.Version).IsConcurrencyToken();
            dealing.ToTable(table => table.HasCheckConstraint("CK_FinanceDealings_TwoCompanies", "\"ClaimCompanyId\" <> \"DebtCompanyId\" AND \"PreparedByCompanyId\" IN (\"ClaimCompanyId\", \"DebtCompanyId\") AND \"Amount\" > 0"));
            dealing.HasIndex(item => new { item.GroupId, item.RequestId }).IsUnique();
            dealing.HasIndex(item => new { item.GroupId, item.Number }).IsUnique();
            dealing.HasIndex(item => new { item.ClaimCompanyId, item.Date });
            dealing.HasIndex(item => new { item.DebtCompanyId, item.Date });
            dealing.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.ClaimCompany).WithMany().HasForeignKey(item => item.ClaimCompanyId).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.DebtCompany).WithMany().HasForeignKey(item => item.DebtCompanyId).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.CostAccount).WithMany().HasForeignKey(item => item.CostAccountId).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.ApprovedBy).WithMany().HasForeignKey(item => item.ApprovedById).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.AcceptedBy).WithMany().HasForeignKey(item => item.AcceptedById).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.CancelAskedBy).WithMany().HasForeignKey(item => item.CancelAskedById).OnDelete(DeleteBehavior.Restrict);
            dealing.HasOne(item => item.CancelAcceptedBy).WithMany().HasForeignKey(item => item.CancelAcceptedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceDealingPart>(part =>
        {
            foreach (var amount in new[] { nameof(FinanceDealingPart.Amount), nameof(FinanceDealingPart.ClaimLedger), nameof(FinanceDealingPart.DebtLedger) }) part.Property<decimal>(amount).HasPrecision(29, 10);
            part.ToTable(table => table.HasCheckConstraint("CK_FinanceDealingParts_Amount", "\"Amount\" > 0 AND \"DealingId\" <> \"SettlesId\""));
            part.HasIndex(item => new { item.DealingId, item.SettlesId }).IsUnique();
            part.HasOne(item => item.Dealing).WithMany(item => item.Parts).HasForeignKey(item => item.DealingId).OnDelete(DeleteBehavior.Restrict);
            part.HasOne(item => item.Settles).WithMany().HasForeignKey(item => item.SettlesId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceDealingPosting>(posting =>
        {
            posting.HasIndex(item => item.EntryId).IsUnique();
            posting.HasIndex(item => new { item.DealingId, item.CompanyId });
            posting.HasOne(item => item.Dealing).WithMany().HasForeignKey(item => item.DealingId).OnDelete(DeleteBehavior.Restrict);
            posting.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupGoodsLink>(link =>
        {
            link.Property(item => item.Quantity).HasPrecision(29, 10);
            link.ToTable(table => table.HasCheckConstraint("CK_FinanceGroupGoodsLinks_Quantity", "\"Quantity\" > 0"));
            // One received batch is one batch in the books.
            link.HasIndex(item => item.MaterialBatchId).IsUnique().HasFilter("\"UndoneAt\" IS NULL").HasDatabaseName("IX_FinanceGroupGoodsLinks_OneLive");
            link.HasIndex(item => new { item.CompanyId, item.MaterialBatchId });
            link.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.Lot).WithMany().HasForeignKey(item => item.LotId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.MaterialBatch).WithMany().HasForeignKey(item => item.MaterialBatchId).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(item => item.UndoneBy).WithMany().HasForeignKey(item => item.UndoneById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupEntry>(entry =>
        {
            KeepAsJson(entry, item => item.Lines);
            entry.HasIndex(item => new { item.GroupId, item.RequestId }).IsUnique();
            entry.HasIndex(item => new { item.GroupId, item.Number }).IsUnique().HasFilter("\"Number\" IS NOT NULL");
            entry.HasIndex(item => new { item.GroupId, item.Status, item.Date });
            entry.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceGroupReport>(report =>
        {
            report.Property(item => item.Content).HasColumnType("jsonb");
            report.HasIndex(item => new { item.GroupId, item.From, item.To, item.Version }).IsUnique();
            report.HasOne(item => item.Group).WithMany().HasForeignKey(item => item.GroupId).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            report.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
