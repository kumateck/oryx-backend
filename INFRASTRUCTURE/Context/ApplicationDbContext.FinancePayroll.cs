using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    private static void ConfigureFinancePayroll(ModelBuilder builder)
    {
        builder.Entity<FinancePayrollGroupChange>(change =>
        {
            change.ToTable(table => table.HasCheckConstraint("CK_FinancePayrollGroupChanges_People", "\"People\" BETWEEN 3 AND 100 AND \"People\" <> \"OldPeople\""));
            change.HasIndex(item => item.CompanyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinancePayrollGroupChanges_OneWaiting");
            change.HasIndex(item => new { item.CompanyId, item.DecidedAt });
            change.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePayroll>(payroll =>
        {
            KeepAsJson(payroll, item => item.Items);
            KeepAsJson(payroll, item => item.Costs);
            KeepAsJson(payroll, item => item.Debts);
            foreach (var amount in new[] { nameof(FinancePayroll.GrossPay), nameof(FinancePayroll.EmployerCost), nameof(FinancePayroll.Deductions), nameof(FinancePayroll.NetPay) }) payroll.Property<decimal>(amount).HasPrecision(29, 10);
            payroll.ToTable(table => table.HasCheckConstraint("CK_FinancePayrolls_Totals", "\"NetPay\" = \"GrossPay\" - \"Deductions\" AND \"People\" >= 3 AND \"PeriodEnd\" >= \"PeriodStart\""));
            payroll.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            // A payroll that waits or is approved. A rejected or reversed one leaves room for the right one.
            const string live = "\"Status\" IN (0, 1)";
            // ORYX has one payroll, so a run belongs in the books of one company only.
            payroll.HasIndex(item => item.RunId).IsUnique().HasFilter($"{live} AND \"RunId\" IS NOT NULL").HasDatabaseName("IX_FinancePayrolls_OneLiveRun");
            payroll.HasIndex(item => new { item.CompanyId, item.Fingerprint }).IsUnique().HasFilter(live).HasDatabaseName("IX_FinancePayrolls_OneLiveFile");
            payroll.HasIndex(item => new { item.CompanyId, item.Reference }).IsUnique().HasFilter(live).HasDatabaseName("IX_FinancePayrolls_OneLiveReference");
            payroll.HasIndex(item => new { item.CompanyId, item.StaffGroup, item.PeriodStart, item.PeriodEnd }).IsUnique().HasFilter($"{live} AND \"Kind\" = 0").HasDatabaseName("IX_FinancePayrolls_OneLiveRegular");
            payroll.HasIndex(item => new { item.CompanyId, item.PeriodEnd });
            payroll.HasIndex(item => item.EventId).IsUnique();
            payroll.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            payroll.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            payroll.HasOne(item => item.Corrects).WithMany().HasForeignKey(item => item.CorrectsId).OnDelete(DeleteBehavior.Restrict);
            payroll.HasOne(item => item.Event).WithMany().HasForeignKey(item => item.EventId).OnDelete(DeleteBehavior.Restrict);
            payroll.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            payroll.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePayItem>(row =>
        {
            row.Property(item => item.Version).IsConcurrencyToken();
            row.HasIndex(item => new { item.CompanyId, item.Code }).IsUnique();
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePayDepartment>(row =>
        {
            KeepAsJson(row, item => item.Parts);
            row.Property(item => item.Version).IsConcurrencyToken();
            row.HasIndex(item => new { item.CompanyId, item.Name }).IsUnique();
            row.HasIndex(item => new { item.CompanyId, item.DepartmentId }).IsUnique().HasFilter("\"DepartmentId\" IS NOT NULL");
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceStaffProvision>(provision =>
        {
            provision.Property(item => item.Amount).HasPrecision(29, 10);
            provision.ToTable(table => table.HasCheckConstraint("CK_FinanceStaffProvisions_Amount", "\"Amount\" >= 0 AND \"People\" >= 3"));
            provision.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            provision.HasIndex(item => new { item.CompanyId, item.Kind }).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceStaffProvisions_OneWaiting");
            provision.HasIndex(item => new { item.CompanyId, item.Kind, item.Date });
            provision.HasIndex(item => item.EventId).IsUnique();
            provision.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            provision.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            provision.HasOne(item => item.Event).WithMany().HasForeignKey(item => item.EventId).OnDelete(DeleteBehavior.Restrict);
            provision.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            provision.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
