using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<FinanceExpenseDocument> FinanceExpenseDocuments => Set<FinanceExpenseDocument>();
    public DbSet<FinanceExpenseLine> FinanceExpenseLines => Set<FinanceExpenseLine>();
    public DbSet<FinanceExpenseCategory> FinanceExpenseCategories => Set<FinanceExpenseCategory>();
    public DbSet<FinanceExpenseSettings> FinanceExpenseSettings => Set<FinanceExpenseSettings>();
    public DbSet<FinanceTravelAllowance> FinanceTravelAllowances => Set<FinanceTravelAllowance>();
    public DbSet<FinanceExpenseReceipt> FinanceExpenseReceipts => Set<FinanceExpenseReceipt>();
    public DbSet<FinancePettyCashBox> FinancePettyCashBoxes => Set<FinancePettyCashBox>();
    public DbSet<FinancePrepaidCost> FinancePrepaidCosts => Set<FinancePrepaidCost>();
    public DbSet<FinanceProject> FinanceProjects => Set<FinanceProject>();
    public DbSet<FinanceExpenseMove> FinanceExpenseMoves => Set<FinanceExpenseMove>();

    private static void ConfigureFinanceExpenses(ModelBuilder builder)
    {
        builder.Entity<FinanceExpenseDocument>(document =>
        {
            KeepAsJson(document, item => item.AcceptedWarnings);
            document.Property(item => item.AcceptedWarnings).IsRequired();
            document.Property(item => item.Version).IsConcurrencyToken();
            document.Property(item => item.Amount).HasPrecision(29, 10);
            document.Property(item => item.Expected).HasPrecision(29, 10);
            document.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            document.HasIndex(item => new { item.CompanyId, item.Kind, item.Number }).IsUnique();
            document.HasIndex(item => new { item.CompanyId, item.Status, item.Kind });
            // One supplier number on one live bill, whatever its capitals.
            document.HasIndex(item => new { item.CompanyId, item.PartyKey, item.Document }).HasFilter("\"Kind\" = 7");
            document.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.Employee).WithMany().HasForeignKey(item => item.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.ServiceMemo).WithMany().HasForeignKey(item => item.ServiceMemoId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.Box).WithMany().HasForeignKey(item => item.BoxId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.Advance).WithMany().HasForeignKey(item => item.AdvanceId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.Prepaid).WithMany().HasForeignKey(item => item.PrepaidId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.Project).WithMany().HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.Receipt).WithMany().HasForeignKey(item => item.ReceiptId).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
            document.HasOne(item => item.PaidBy).WithMany().HasForeignKey(item => item.PaidById).OnDelete(DeleteBehavior.Restrict);
            document.HasMany(item => item.Lines).WithOne(item => item.Document).HasForeignKey(item => item.DocumentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceExpenseLine>(line =>
        {
            line.HasOne(item => item.CostCentre).WithMany().HasForeignKey(item => item.CostCentreId).OnDelete(DeleteBehavior.Restrict);
            line.Property(item => item.Amount).HasPrecision(29, 10);
            line.Property(item => item.Days).HasPrecision(9, 2);
            line.ToTable(table => table.HasCheckConstraint("CK_FinanceExpenseLines_Amount", "\"Amount\" > 0"));
            line.HasIndex(item => new { item.DocumentId, item.Order });
            line.HasIndex(item => new { item.CompanyId, item.Date });
            line.HasOne(item => item.Category).WithMany().HasForeignKey(item => item.CategoryId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Project).WithMany().HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Receipt).WithMany().HasForeignKey(item => item.ReceiptId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Allowance).WithMany().HasForeignKey(item => item.AllowanceId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceExpenseCategory>(category =>
        {
            category.Property(item => item.Version).IsConcurrencyToken();
            category.HasIndex(item => new { item.CompanyId, item.Name }).IsUnique();
            category.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            category.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceExpenseSettings>(settings =>
        {
            KeepAsJson(settings, item => item.Limits);
            settings.Property(item => item.Limits).IsRequired();
            // One change at a time waits, so nobody approves rules that were made from older ones.
            settings.HasIndex(item => item.CompanyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceExpenseSettings_OneWaiting");
            settings.HasIndex(item => new { item.CompanyId, item.FromDate });
            settings.Property(item => item.ReceiptFrom).HasPrecision(29, 10);
            settings.Property(item => item.AdvanceLimit).HasPrecision(29, 10);
            settings.Property(item => item.AssetFrom).HasPrecision(29, 10);
            settings.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            settings.HasOne(item => item.BasedOn).WithMany().HasForeignKey(item => item.BasedOnId).OnDelete(DeleteBehavior.Restrict);
            settings.HasOne(item => item.CashDifferenceAccount).WithMany().HasForeignKey(item => item.CashDifferenceAccountId).OnDelete(DeleteBehavior.Restrict);
            settings.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            settings.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceTravelAllowance>(allowance =>
        {
            allowance.Property(item => item.DailyAmount).HasPrecision(29, 10);
            allowance.ToTable(table => table.HasCheckConstraint("CK_FinanceTravelAllowances_Amount", "\"DailyAmount\" > 0"));
            allowance.HasIndex(item => new { item.CompanyId, item.Place, item.Level, item.FromDate }).IsUnique().AreNullsDistinct(false).HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceTravelAllowances_OneLivePerDay");
            allowance.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            allowance.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            allowance.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            allowance.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceExpenseReceipt>(receipt =>
        {
            receipt.HasIndex(item => new { item.CompanyId, item.Fingerprint });
            receipt.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            receipt.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePettyCashBox>(box =>
        {
            box.Property(item => item.Version).IsConcurrencyToken();
            box.Property(item => item.FixedAmount).HasPrecision(29, 10);
            box.HasIndex(item => new { item.CompanyId, item.Name }).IsUnique();
            box.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            box.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            box.HasOne(item => item.Keeper).WithMany().HasForeignKey(item => item.KeeperId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePrepaidCost>(prepaid =>
        {
            prepaid.HasIndex(item => new { item.CompanyId, item.StoppedAt });
            prepaid.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            prepaid.HasOne(item => item.Line).WithMany().HasForeignKey(item => item.LineId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceProject>(project =>
        {
            project.Property(item => item.Version).IsConcurrencyToken();
            project.Property(item => item.Budget).HasPrecision(29, 10);
            project.Property(item => item.SpentBefore).HasPrecision(29, 10);
            project.HasIndex(item => new { item.CompanyId, item.Code }).IsUnique();
            project.HasIndex(item => new { item.CompanyId, item.RndProjectId }).IsUnique().HasFilter("\"RndProjectId\" IS NOT NULL");
            project.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            project.HasOne(item => item.RndProject).WithMany().HasForeignKey(item => item.RndProjectId).OnDelete(DeleteBehavior.Restrict);
            project.HasOne(item => item.CapitalAccount).WithMany().HasForeignKey(item => item.CapitalAccountId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceExpenseMove>(move =>
        {
            move.Property(item => item.CurrencyAmount).HasPrecision(29, 10);
            move.Property(item => item.Amount).HasPrecision(29, 10);
            move.HasIndex(item => new { item.EntryId, item.Order }).IsUnique();
            move.HasIndex(item => new { item.Register, item.ItemId });
            move.HasIndex(item => new { item.CompanyId, item.Register });
            move.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            move.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
            move.HasOne(item => item.Line).WithMany().HasForeignKey(item => item.LineId).OnDelete(DeleteBehavior.Restrict);
            move.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
