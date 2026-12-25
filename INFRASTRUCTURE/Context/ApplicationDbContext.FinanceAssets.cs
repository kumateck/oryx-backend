using System.Text.Json;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<FinanceAssetClass> FinanceAssetClasses => Set<FinanceAssetClass>();
    public DbSet<FinanceAssetRule> FinanceAssetRules => Set<FinanceAssetRule>();
    public DbSet<FinanceAsset> FinanceAssets => Set<FinanceAsset>();
    public DbSet<FinanceAssetTerms> FinanceAssetTerms => Set<FinanceAssetTerms>();
    public DbSet<FinanceAssetChange> FinanceAssetChanges => Set<FinanceAssetChange>();
    public DbSet<FinanceAssetMove> FinanceAssetMoves => Set<FinanceAssetMove>();
    public DbSet<FinanceAssetRun> FinanceAssetRuns => Set<FinanceAssetRun>();
    public DbSet<FinanceAssetTaxItem> FinanceAssetTaxItems => Set<FinanceAssetTaxItem>();
    public DbSet<FinanceAssetTaxYear> FinanceAssetTaxYears => Set<FinanceAssetTaxYear>();
    public DbSet<FinanceAssetCount> FinanceAssetCounts => Set<FinanceAssetCount>();
    public DbSet<FinanceAssetCountLine> FinanceAssetCountLines => Set<FinanceAssetCountLine>();
    public DbSet<FinanceLease> FinanceLeases => Set<FinanceLease>();
    public DbSet<FinanceLeaseTerms> FinanceLeaseTerms => Set<FinanceLeaseTerms>();
    public DbSet<FinanceLeaseChange> FinanceLeaseChanges => Set<FinanceLeaseChange>();
    public DbSet<FinanceLeaseMove> FinanceLeaseMoves => Set<FinanceLeaseMove>();

    /// <summary>One small record kept as JSON in its row. It is compared by what it says.</summary>
    private static void KeepAsJson<TItem>(PropertyBuilder<TItem> property) where TItem : class =>
        property.HasColumnType("jsonb").HasConversion(item => JsonSerializer.Serialize(item, JsonSerializerOptions.Web), text => JsonSerializer.Deserialize<TItem>(text, JsonSerializerOptions.Web),
            new ValueComparer<TItem>((left, right) => JsonSerializer.Serialize(left, JsonSerializerOptions.Web) == JsonSerializer.Serialize(right, JsonSerializerOptions.Web),
                item => JsonSerializer.Serialize(item, JsonSerializerOptions.Web).GetHashCode(), item => JsonSerializer.Deserialize<TItem>(JsonSerializer.Serialize(item, JsonSerializerOptions.Web), JsonSerializerOptions.Web)));

    private static void Amounts<TRow>(EntityTypeBuilder<TRow> row, params string[] names) where TRow : class
    {
        foreach (var name in names) row.Property<decimal>(name).HasPrecision(29, 10);
    }

    private static void ConfigureFinanceAssets(ModelBuilder builder)
    {
        builder.Entity<FinanceAssetClass>(row =>
        {
            row.Property(item => item.Version).IsConcurrencyToken();
            row.HasIndex(item => new { item.CompanyId, item.Name }).IsUnique();
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetRule>(row =>
        {
            KeepAsJson(row.Property(item => item.Values));
            row.HasIndex(item => new { item.CompanyId, item.ClassId, item.FromDate });
            row.HasIndex(item => new { item.CompanyId, item.ClassId }).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceAssetRules_OneWaiting");
            row.HasIndex(item => item.CompanyId).IsUnique().HasFilter("\"Status\" = 0 AND \"ClassId\" IS NULL").HasDatabaseName("IX_FinanceAssetRules_OneWaitingForLeases");
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Class).WithMany().HasForeignKey(item => item.ClassId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.BasedOn).WithMany().HasForeignKey(item => item.BasedOnId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAsset>(row =>
        {
            KeepAsJson(row.Property(item => item.Plan));
            row.Property(item => item.Version).IsConcurrencyToken();
            row.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique();
            row.HasIndex(item => new { item.CompanyId, item.Status });
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Class).WithMany().HasForeignKey(item => item.ClassId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Parent).WithMany().HasForeignKey(item => item.ParentId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Terms).WithMany().HasForeignKey(item => item.TermsId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetTerms>(row =>
        {
            Amounts(row, nameof(DOMAIN.Entities.FinanceLedger.FinanceAssetTerms.Residual), nameof(DOMAIN.Entities.FinanceLedger.FinanceAssetTerms.Base));
            row.Property(item => item.YearRate).HasPrecision(18, 10);
            row.Property(item => item.Units).HasPrecision(29, 10);
            row.HasOne(item => item.Asset).WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetChange>(row =>
        {
            KeepAsJson(row.Property(item => item.Details));
            KeepAsJson(row, item => item.Before);
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => new { item.CompanyId, item.Status });
            row.HasIndex(item => item.AssetId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceAssetChanges_OneWaiting");
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Asset).WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetMove>(row =>
        {
            Amounts(row, nameof(FinanceAssetMove.Cost), nameof(FinanceAssetMove.Depreciation), nameof(FinanceAssetMove.Reserve), nameof(FinanceAssetMove.Result), nameof(FinanceAssetMove.Proceeds), nameof(FinanceAssetMove.Units));
            row.HasIndex(item => new { item.EntryId, item.AssetId }).IsUnique();
            row.HasIndex(item => item.CompanyId);
            row.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Asset).WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne<FinanceAssetTerms>().WithMany().HasForeignKey(item => item.TermsId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetRun>(row =>
        {
            KeepAsJson(row, item => item.Lines);
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            // Waiting or approved: no month is charged twice, whatever code runs.
            row.HasIndex(item => new { item.CompanyId, item.Kind, item.Month }).IsUnique().HasFilter("\"Status\" IN (0, 1)").HasDatabaseName("IX_FinanceAssetRuns_OneLivePerMonth");
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetTaxItem>(row =>
        {
            Amounts(row, nameof(FinanceAssetTaxItem.Amount), nameof(FinanceAssetTaxItem.AllowedBefore));
            row.HasIndex(item => new { item.CompanyId, item.Date });
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Asset).WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne<FinanceAssetChange>().WithMany().HasForeignKey(item => item.ChangeId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetTaxYear>(row =>
        {
            KeepAsJson(row, item => item.Lines);
            row.HasIndex(item => new { item.CompanyId, item.Year }).IsUnique().HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceAssetTaxYears_OneLive");
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetCount>(row =>
        {
            row.HasIndex(item => new { item.CompanyId, item.Date });
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
            row.HasMany(item => item.Lines).WithOne(item => item.Count).HasForeignKey(item => item.CountId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceAssetCountLine>(row =>
        {
            row.HasIndex(item => new { item.CountId, item.AssetId }).IsUnique();
            row.HasOne(item => item.Asset).WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CountedBy).WithMany().HasForeignKey(item => item.CountedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceLease>(row =>
        {
            Amounts(row, nameof(FinanceLease.StartCosts), nameof(FinanceLease.Incentive));
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => new { item.CompanyId, item.Number }).IsUnique();
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Class).WithMany().HasForeignKey(item => item.ClassId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Terms).WithMany().HasForeignKey(item => item.TermsId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne<FinanceAsset>().WithMany().HasForeignKey(item => item.AssetId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceLeaseTerms>(row =>
        {
            row.Property(item => item.YearRate).HasPrecision(18, 10);
            row.Property(item => item.Opening).HasPrecision(38, 14);
            KeepAsJson(row, item => item.Payments);
            row.HasOne(item => item.Lease).WithMany().HasForeignKey(item => item.LeaseId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceLeaseChange>(row =>
        {
            Amounts(row, nameof(FinanceLeaseChange.Amount), nameof(FinanceLeaseChange.GivenBack));
            row.Property(item => item.YearRate).HasPrecision(18, 10);
            KeepAsJson(row, item => item.Payments);
            row.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            row.HasIndex(item => new { item.CompanyId, item.Status });
            row.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Lease).WithMany().HasForeignKey(item => item.LeaseId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceLeaseMove>(row =>
        {
            Amounts(row, nameof(FinanceLeaseMove.Amount), nameof(FinanceLeaseMove.Value), nameof(FinanceLeaseMove.PaidAmount), nameof(FinanceLeaseMove.Interest), nameof(FinanceLeaseMove.Exchange), nameof(FinanceLeaseMove.Paid), nameof(FinanceLeaseMove.Rent), nameof(FinanceLeaseMove.Result));
            row.HasIndex(item => new { item.EntryId, item.LeaseId }).IsUnique();
            row.HasIndex(item => item.CompanyId);
            row.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne(item => item.Lease).WithMany().HasForeignKey(item => item.LeaseId).OnDelete(DeleteBehavior.Restrict);
            row.HasOne<FinanceLeaseTerms>().WithMany().HasForeignKey(item => item.TermsId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
