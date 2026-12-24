using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<FinanceCompany> FinanceCompanies => Set<FinanceCompany>();
    public DbSet<FinanceCompanyMember> FinanceCompanyMembers => Set<FinanceCompanyMember>();
    public DbSet<FinancePeriod> FinancePeriods => Set<FinancePeriod>();
    public DbSet<FinanceAccount> FinanceAccounts => Set<FinanceAccount>();
    public DbSet<FinanceRate> FinanceRates => Set<FinanceRate>();
    public DbSet<FinanceEntry> FinanceEntries => Set<FinanceEntry>();
    public DbSet<FinanceEntryLine> FinanceEntryLines => Set<FinanceEntryLine>();

    private static void ConfigureFinanceLedger(ModelBuilder builder)
    {
        builder.Entity<FinanceCompany>(company =>
        {
            company.HasIndex(item => item.LegalName).IsUnique();
            company.HasOne(item => item.LedgerCurrency).WithMany().HasForeignKey(item => item.LedgerCurrencyId).OnDelete(DeleteBehavior.Restrict);
            company.HasOne(item => item.InvoiceCurrency).WithMany().HasForeignKey(item => item.InvoiceCurrencyId).OnDelete(DeleteBehavior.Restrict);
            company.HasOne(item => item.TaxCurrency).WithMany().HasForeignKey(item => item.TaxCurrencyId).OnDelete(DeleteBehavior.Restrict);
            company.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceCompanyMember>(member =>
        {
            member.HasIndex(item => new { item.CompanyId, item.UserId }).IsUnique();
            member.HasOne(item => item.Company).WithMany(item => item.Members).HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            member.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePeriod>(period =>
        {
            period.HasIndex(item => new { item.CompanyId, item.StartDate }).IsUnique();
            period.HasIndex(item => new { item.CompanyId, item.Year, item.Number }).IsUnique();
            period.HasOne(item => item.Company).WithMany(item => item.Periods).HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAccount>(account =>
        {
            account.Property(item => item.Version).IsConcurrencyToken();
            account.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique();
            account.HasIndex(item => new { item.CompanyId, item.Role }).IsUnique().HasFilter("\"Role\" IS NOT NULL");
            account.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceRate>(rate =>
        {
            rate.Property(item => item.Rate).HasPrecision(29, 10);
            rate.ToTable(table => table.HasCheckConstraint("CK_FinanceRates_Rate", "\"Rate\" > 0 AND \"BaseCurrencyId\" <> \"QuoteCurrencyId\""));
            rate.HasIndex(item => new { item.CompanyId, item.BaseCurrencyId, item.QuoteCurrencyId, item.Date }).IsUnique()
                .HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceRates_OneLivePerDay");
            rate.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.BaseCurrency).WithMany().HasForeignKey(item => item.BaseCurrencyId).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.QuoteCurrency).WithMany().HasForeignKey(item => item.QuoteCurrencyId).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceEntry>(entry =>
        {
            entry.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            entry.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique().HasFilter("\"Number\" IS NOT NULL");
            entry.HasIndex(item => new { item.CompanyId, item.Status, item.Date });
            // One reversal that is waiting or posted. A rejected one leaves room for another.
            entry.HasIndex(item => item.ReversesEntryId).IsUnique().HasFilter("\"ReversesEntryId\" IS NOT NULL AND \"Status\" <> 2")
                .HasDatabaseName("IX_FinanceEntries_OneLiveReversal");
            entry.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne(item => item.Period).WithMany().HasForeignKey(item => item.PeriodId).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne(item => item.ReversesEntry).WithMany().HasForeignKey(item => item.ReversesEntryId).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
            entry.HasMany(item => item.Lines).WithOne(item => item.Entry).HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceEntryLine>(line =>
        {
            line.Property(item => item.Debit).HasPrecision(29, 10);
            line.Property(item => item.Credit).HasPrecision(29, 10);
            line.Property(item => item.CurrencyAmount).HasPrecision(29, 10);
            line.ToTable(table => table.HasCheckConstraint("CK_FinanceEntryLines_OneSide",
                "\"Debit\" >= 0 AND \"Credit\" >= 0 AND (\"Debit\" > 0) <> (\"Credit\" > 0) AND \"CurrencyAmount\" > 0"));
            line.HasIndex(item => new { item.EntryId, item.Order }).IsUnique();
            line.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Rate).WithMany().HasForeignKey(item => item.RateId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
