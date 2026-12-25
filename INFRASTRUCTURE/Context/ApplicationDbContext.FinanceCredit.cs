using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<FinanceCreditRule> FinanceCreditRules => Set<FinanceCreditRule>();
    public DbSet<FinanceLossRates> FinanceLossRates => Set<FinanceLossRates>();
    public DbSet<FinanceCreditLimit> FinanceCreditLimits => Set<FinanceCreditLimit>();
    public DbSet<FinanceCreditRelease> FinanceCreditReleases => Set<FinanceCreditRelease>();
    public DbSet<FinanceCreditCheck> FinanceCreditChecks => Set<FinanceCreditCheck>();
    public DbSet<FinanceReminderLevel> FinanceReminderLevels => Set<FinanceReminderLevel>();
    public DbSet<FinanceReminder> FinanceReminders => Set<FinanceReminder>();
    public DbSet<FinanceCollectionNote> FinanceCollectionNotes => Set<FinanceCollectionNote>();
    public DbSet<FinanceDispute> FinanceDisputes => Set<FinanceDispute>();
    public DbSet<FinanceLossRun> FinanceLossRuns => Set<FinanceLossRun>();
    public DbSet<FinanceWriteOff> FinanceWriteOffs => Set<FinanceWriteOff>();
    public DbSet<FinanceWriteOffRecovery> FinanceWriteOffRecoveries => Set<FinanceWriteOffRecovery>();

    /// <summary>A record another person decides: who asked and who decided stay on it.</summary>
    private static void Request<TRow>(EntityTypeBuilder<TRow> row) where TRow : FinanceCreditRequest
    {
        row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
        row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        row.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureFinanceCredit(ModelBuilder builder)
    {
        builder.Entity<FinanceCreditRule>(row =>
        {
            Request(row);
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceCreditRules_Values", "\"LateDays\" BETWEEN 0 AND 365 AND \"Action\" BETWEEN 0 AND 2"));
            row.HasIndex(item => item.CompanyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceCreditRules_OneWaiting");
            row.HasIndex(item => new { item.CompanyId, item.FromDate });
        });
        builder.Entity<FinanceLossRates>(row =>
        {
            Request(row);
            foreach (var rate in new[] { "NotDue", "Days1To30", "Days31To60", "Days61To90", "Over90" }) row.Property<decimal>(rate).HasPrecision(7, 4);
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceLossRates_Rising", "\"NotDue\" >= 0 AND \"NotDue\" <= \"Days1To30\" AND \"Days1To30\" <= \"Days31To60\" AND \"Days31To60\" <= \"Days61To90\" AND \"Days61To90\" <= \"Over90\" AND \"Over90\" <= 100"));
            row.HasIndex(item => item.CompanyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceLossRates_OneWaiting");
            row.HasIndex(item => new { item.CompanyId, item.FromDate });
        });
        builder.Entity<FinanceCreditLimit>(row =>
        {
            Request(row);
            row.Property(item => item.Amount).HasPrecision(29, 10);
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceCreditLimits_Amount", "\"Amount\" IS NULL OR \"Amount\" >= 0"));
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => item.PartyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceCreditLimits_OneWaiting");
            row.HasIndex(item => new { item.CompanyId, item.PartyId, item.FromDate });
            row.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceCreditRelease>(row =>
        {
            Request(row);
            row.Property(item => item.UpTo).HasPrecision(29, 10);
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceCreditReleases_UpTo", "\"UpTo\" IS NULL AND \"CurrencyId\" IS NULL OR \"UpTo\" > 0 AND \"CurrencyId\" IS NOT NULL"));
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => item.PartyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceCreditReleases_OneWaiting");
            row.HasIndex(item => new { item.CompanyId, item.PartyId, item.UntilDate });
            row.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.EndedBy).WithMany().HasForeignKey(item => item.EndedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceCreditCheck>(row =>
        {
            row.HasIndex(item => new { item.CompanyId, item.CheckedAt });
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Release).WithMany().HasForeignKey(item => item.ReleaseId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceReminderLevel>(row =>
        {
            row.Property(item => item.Version).IsConcurrencyToken();
            row.HasIndex(item => new { item.CompanyId, item.Level }).IsUnique();
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.UpdatedBy).WithMany().HasForeignKey(item => item.UpdatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceReminder>(row =>
        {
            KeepAsJson(row, item => item.Items);
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => item.PartyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceReminders_OnePrepared");
            row.HasIndex(item => new { item.CompanyId, item.PartyId });
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.ClosedBy).WithMany().HasForeignKey(item => item.ClosedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceCollectionNote>(row =>
        {
            row.Property(item => item.PromisedAmount).HasPrecision(29, 10);
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceCollectionNotes_Promise", "\"PromisedAmount\" IS NULL AND \"CurrencyId\" IS NULL AND \"PromisedOn\" IS NULL OR \"PromisedAmount\" > 0 AND \"CurrencyId\" IS NOT NULL AND \"PromisedOn\" >= \"Date\""));
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => new { item.CompanyId, item.PartyId, item.Date });
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CancelledBy).WithMany().HasForeignKey(item => item.CancelledById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceDispute>(row =>
        {
            row.Property(item => item.Amount).HasPrecision(29, 10);
            row.Property(item => item.Version).IsConcurrencyToken();
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceDisputes_Amount", "\"Amount\" > 0 AND (\"Status\" = 0) = (\"Outcome\" IS NULL)"));
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => item.EntryLineId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceDisputes_OneOpen");
            row.HasIndex(item => new { item.CompanyId, item.Status, item.OpenedOn });
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.EntryLine).WithMany().HasForeignKey(item => item.EntryLineId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Owner).WithMany().HasForeignKey(item => item.OwnerId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.SettledBy).WithMany().HasForeignKey(item => item.SettledById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceLossRun>(row =>
        {
            Request(row);
            KeepAsJson(row, item => item.Rows);
            row.Property(item => item.Needed).HasPrecision(29, 10);
            row.Property(item => item.Held).HasPrecision(29, 10);
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceLossRuns_Needed", "\"Needed\" >= 0"));
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => item.CompanyId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceLossRuns_OneWaiting");
            row.HasIndex(item => new { item.CompanyId, item.Date });
            row.HasOne(item => item.Rates).WithMany().HasForeignKey(item => item.RatesId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Event).WithMany().HasForeignKey(item => item.EventId).OnDelete(DeleteBehavior.Restrict);
            row.HasIndex(item => item.EventId).IsUnique();
        });
        builder.Entity<FinanceWriteOff>(row =>
        {
            Request(row);
            row.Property(item => item.Amount).HasPrecision(29, 10);
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceWriteOffs_Amount", "\"Amount\" > 0"));
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => item.EntryLineId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceWriteOffs_OneWaiting");
            row.HasIndex(item => new { item.CompanyId, item.PartyId });
            row.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.EntryLine).WithMany().HasForeignKey(item => item.EntryLineId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Event).WithMany().HasForeignKey(item => item.EventId).OnDelete(DeleteBehavior.Restrict);
            row.HasIndex(item => item.EventId).IsUnique();
        });
        builder.Entity<FinanceWriteOffRecovery>(row =>
        {
            Request(row);
            row.Property(item => item.Amount).HasPrecision(29, 10);
            row.ToTable(table => table.HasCheckConstraint("CK_FinanceWriteOffRecoveries_Amount", "\"Amount\" > 0"));
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasOne(item => item.WriteOff).WithMany().HasForeignKey(item => item.WriteOffId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Event).WithMany().HasForeignKey(item => item.EventId).OnDelete(DeleteBehavior.Restrict);
            row.HasIndex(item => item.EventId).IsUnique();
        });
    }
}
