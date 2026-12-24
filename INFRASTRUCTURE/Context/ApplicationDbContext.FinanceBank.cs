using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<FinanceCompanyBankAccount> FinanceBankAccounts => Set<FinanceCompanyBankAccount>();
    public DbSet<FinancePartyBankDetail> FinancePartyBankDetails => Set<FinancePartyBankDetail>();
    public DbSet<FinancePaymentHold> FinancePaymentHolds => Set<FinancePaymentHold>();
    public DbSet<FinancePaymentRun> FinancePaymentRuns => Set<FinancePaymentRun>();
    public DbSet<FinancePayment> FinancePayments => Set<FinancePayment>();
    public DbSet<FinancePaymentItem> FinancePaymentItems => Set<FinancePaymentItem>();
    public DbSet<FinanceReceipt> FinanceReceipts => Set<FinanceReceipt>();
    public DbSet<FinanceBankStatement> FinanceBankStatements => Set<FinanceBankStatement>();
    public DbSet<FinanceBankStatementLine> FinanceBankStatementLines => Set<FinanceBankStatementLine>();
    public DbSet<FinanceBankMatch> FinanceBankMatches => Set<FinanceBankMatch>();
    public DbSet<FinanceBankMatchLine> FinanceBankMatchLines => Set<FinanceBankMatchLine>();
    public DbSet<FinanceBankReconciliation> FinanceBankReconciliations => Set<FinanceBankReconciliation>();

    public DbSet<FinancePaymentSettings> FinancePaymentSettings => Set<FinancePaymentSettings>();
    public DbSet<FinancePaymentFileSetup> FinancePaymentFileSetups => Set<FinancePaymentFileSetup>();
    public DbSet<FinanceMoneyRequest> FinanceMoneyRequests => Set<FinanceMoneyRequest>();

    private static void Money<TRow>(EntityTypeBuilder<TRow> row, params string[] amounts) where TRow : class
    {
        foreach (var amount in amounts) row.Property(amount).HasPrecision(29, 10);
    }

    private static void ConfigureFinanceBank(ModelBuilder builder)
    {
        builder.Entity<FinanceEvent>().HasOne<FinanceCompanyBankAccount>().WithMany().HasForeignKey(item => item.BankAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<FinanceCompanyBankAccount>(account =>
        {
            Money(account, nameof(FinanceCompanyBankAccount.PaymentLimit), nameof(FinanceCompanyBankAccount.DailyLimit), nameof(FinanceCompanyBankAccount.NewPaymentLimit), nameof(FinanceCompanyBankAccount.NewDailyLimit));
            account.Property(item => item.Version).IsConcurrencyToken();
            account.HasIndex(item => item.LedgerAccountId).IsUnique().HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceBankAccounts_OneLedgerAccount");
            account.HasIndex(item => new { item.CompanyId, item.AccountNumber }).IsUnique().HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceBankAccounts_OneNumber");
        });
        builder.Entity<FinancePartyBankDetail>(detail =>
        {
            detail.HasIndex(item => new { item.PartyId, item.Method, item.CurrencyId }).IsUnique().HasFilter("\"Status\" = 1 AND \"EndedAt\" IS NULL").HasDatabaseName("IX_FinancePartyBankDetails_OneInUse");
            detail.HasIndex(item => new { item.CompanyId, item.AccountNumber });
        });
        builder.Entity<FinancePaymentHold>(hold =>
        {
            hold.HasIndex(item => item.EntryLineId).IsUnique().HasFilter("\"EntryLineId\" IS NOT NULL AND \"ReleasedAt\" IS NULL").HasDatabaseName("IX_FinancePaymentHolds_OneOnBill");
            hold.HasIndex(item => item.PartyId).IsUnique().HasFilter("\"EntryLineId\" IS NULL AND \"ReleasedAt\" IS NULL").HasDatabaseName("IX_FinancePaymentHolds_OneOnParty");
        });
        builder.Entity<FinancePaymentRun>(run =>
        {
            run.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            run.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique();
        });
        builder.Entity<FinancePayment>(payment =>
        {
            Money(payment, nameof(FinancePayment.Amount), nameof(FinancePayment.BankAmount));
            payment.ToTable(table => table.HasCheckConstraint("CK_FinancePayments_Amount", "\"Amount\" > 0 AND (\"BankAmount\" IS NULL OR \"BankAmount\" > 0)"));
            payment.HasIndex(item => new { item.RunId, item.Order }).IsUnique();
            payment.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique();
            payment.HasIndex(item => new { item.CompanyId, item.Status });
            payment.HasIndex(item => item.PaidEventId).IsUnique();
            payment.HasIndex(item => item.ReturnedEventId).IsUnique();
            payment.HasOne(item => item.PaidEvent).WithMany().HasForeignKey(item => item.PaidEventId);
            payment.HasOne(item => item.ReturnedEvent).WithMany().HasForeignKey(item => item.ReturnedEventId);
        });
        builder.Entity<FinancePaymentItem>(item =>
        {
            Money(item, nameof(FinancePaymentItem.Amount));
            item.ToTable(table => table.HasCheckConstraint("CK_FinancePaymentItems_Amount", "\"Amount\" > 0"));
            item.HasIndex(row => new { row.PaymentId, row.EntryLineId }).IsUnique();
        });
        builder.Entity<FinanceReceipt>(receipt =>
        {
            Money(receipt, nameof(FinanceReceipt.Amount));
            receipt.ToTable(table => table.HasCheckConstraint("CK_FinanceReceipts_Amount", "\"Amount\" > 0"));
            receipt.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            receipt.HasIndex(item => new { item.CompanyId, item.Date });
            receipt.HasIndex(item => item.EventId).IsUnique();
            receipt.HasIndex(item => item.ReturnedEventId).IsUnique();
            receipt.HasOne(item => item.Event).WithMany().HasForeignKey(item => item.EventId);
            receipt.HasOne(item => item.ReturnedEvent).WithMany().HasForeignKey(item => item.ReturnedEventId);
        });
        builder.Entity<FinanceBankStatement>(statement =>
        {
            Money(statement, nameof(FinanceBankStatement.Opening), nameof(FinanceBankStatement.Closing));
            statement.HasIndex(item => new { item.BankAccountId, item.Hash }).IsUnique();
        });
        builder.Entity<FinanceBankStatementLine>(line =>
        {
            Money(line, nameof(FinanceBankStatementLine.Amount));
            line.HasIndex(item => new { item.BankAccountId, item.Fingerprint }).IsUnique();
            line.HasIndex(item => new { item.BankAccountId, item.Date });
        });
        builder.Entity<FinanceBankMatch>(match => match.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique());
        builder.Entity<FinanceBankMatchLine>(line =>
        {
            Money(line, nameof(FinanceBankMatchLine.Amount));
            line.ToTable(table => table.HasCheckConstraint("CK_FinanceBankMatchLines_OneSide", "(\"StatementLineId\" IS NULL) <> (\"EntryLineId\" IS NULL)"));
            line.HasIndex(item => item.StatementLineId).IsUnique().HasFilter("\"IsLive\" AND \"StatementLineId\" IS NOT NULL").HasDatabaseName("IX_FinanceBankMatchLines_OneLiveStatement");
            line.HasIndex(item => item.EntryLineId).IsUnique().HasFilter("\"IsLive\" AND \"EntryLineId\" IS NOT NULL").HasDatabaseName("IX_FinanceBankMatchLines_OneLiveEntry");
        });
        builder.Entity<FinanceBankReconciliation>(sign =>
        {
            Money(sign, nameof(FinanceBankReconciliation.LedgerBalance), nameof(FinanceBankReconciliation.StatementBalance));
            sign.Property(item => item.Report).HasColumnType("jsonb");
            sign.HasIndex(item => new { item.BankAccountId, item.AsOf }).IsUnique().HasFilter("\"Status\" IN (0, 1)").HasDatabaseName("IX_FinanceBankReconciliations_OneLive");
        });
        builder.Entity<FinancePaymentSettings>(settings =>
        {
            settings.ToTable(table => table.HasCheckConstraint("CK_FinancePaymentSettings_Limits", string.Join(" AND ", DOMAIN.Entities.FinanceLedger.FinancePaymentSettings.Limits.Select(item => $"\"{item.Name}\" BETWEEN {item.Least} AND {item.Most}"))));
            settings.HasIndex(item => item.CompanyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinancePaymentSettings_OneWaiting");
            settings.HasIndex(item => new { item.CompanyId, item.DecidedAt });
        });
        builder.Entity<FinancePaymentFileSetup>(setup =>
        {
            KeepAsJson(setup, item => item.Columns);
            setup.HasIndex(item => item.BankAccountId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinancePaymentFileSetups_OneWaiting");
            setup.HasIndex(item => new { item.BankAccountId, item.DecidedAt });
        });
        builder.Entity<FinanceMoneyRequest>(request =>
        {
            Money(request, nameof(FinanceMoneyRequest.Amount), nameof(FinanceMoneyRequest.ReceivedAmount));
            request.Property(item => item.Content).HasColumnType("jsonb");
            request.ToTable(table => table.HasCheckConstraint("CK_FinanceMoneyRequests_Kind", "\"Amount\" > 0 AND (\"Kind\" = 0 AND \"PartyId\" IS NOT NULL AND \"ToBankAccountId\" IS NULL OR \"Kind\" = 1 AND \"ToBankAccountId\" IS NOT NULL AND \"ReceivedAmount\" > 0)"));
            request.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            request.HasIndex(item => new { item.CompanyId, item.Kind, item.Status });
            request.HasIndex(item => item.StatementLineId).IsUnique().HasFilter("\"Status\" = 0 AND \"StatementLineId\" IS NOT NULL").HasDatabaseName("IX_FinanceMoneyRequests_OneOnLine");
        });
        // Nothing here is removed with something else: every link refuses a delete.
        foreach (var type in new[] { typeof(FinanceCompanyBankAccount), typeof(FinancePartyBankDetail), typeof(FinancePaymentHold), typeof(FinancePaymentRun), typeof(FinancePayment), typeof(FinancePaymentItem),
            typeof(FinanceReceipt), typeof(FinanceBankStatement), typeof(FinanceBankStatementLine), typeof(FinanceBankMatch), typeof(FinanceBankMatchLine), typeof(FinanceBankReconciliation),
            typeof(FinancePaymentSettings), typeof(FinancePaymentFileSetup), typeof(FinanceMoneyRequest) })
            foreach (var link in builder.Entity(type).Metadata.GetForeignKeys()) link.DeleteBehavior = DeleteBehavior.Restrict;
    }
}
