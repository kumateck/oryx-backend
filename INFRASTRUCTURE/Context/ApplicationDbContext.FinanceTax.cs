using System.Text.Json;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext
{
    public DbSet<FinanceTaxCode> FinanceTaxCodes => Set<FinanceTaxCode>();
    public DbSet<FinanceTaxLine> FinanceTaxLines => Set<FinanceTaxLine>();
    public DbSet<FinanceTaxReturn> FinanceTaxReturns => Set<FinanceTaxReturn>();
    public DbSet<FinanceTaxReturnLine> FinanceTaxReturnLines => Set<FinanceTaxReturnLine>();
    public DbSet<FinanceTaxPayment> FinanceTaxPayments => Set<FinanceTaxPayment>();
    public DbSet<FinanceTaxParty> FinanceTaxParties => Set<FinanceTaxParty>();
    public DbSet<FinanceTaxAccountLabel> FinanceTaxAccountLabels => Set<FinanceTaxAccountLabel>();
    public DbSet<FinanceIncomeTaxPaper> FinanceIncomeTaxPapers => Set<FinanceIncomeTaxPaper>();

    private static void OneAsJson<TRow, TItem>(EntityTypeBuilder<TRow> row, System.Linq.Expressions.Expression<Func<TRow, TItem>> item) where TRow : class where TItem : class =>
        row.Property(item).IsRequired().HasColumnType("jsonb").HasConversion(
            value => JsonSerializer.Serialize(value, JsonSerializerOptions.Web), text => JsonSerializer.Deserialize<TItem>(text, JsonSerializerOptions.Web),
            new ValueComparer<TItem>((left, right) => JsonSerializer.Serialize(left, JsonSerializerOptions.Web) == JsonSerializer.Serialize(right, JsonSerializerOptions.Web),
                value => JsonSerializer.Serialize(value, JsonSerializerOptions.Web).GetHashCode(), value => value));

    private static void ConfigureFinanceTax(ModelBuilder builder)
    {
        builder.Entity<FinanceEvent>(fact => { KeepAsJson(fact, item => item.Taxes); fact.Property(item => item.Taxes).IsRequired().HasDefaultValueSql("'[]'::jsonb"); });
        builder.Entity<FinanceTaxCode>(code =>
        {
            KeepAsJson(code, item => item.Parts);
            code.Property(item => item.Parts).IsRequired();
            code.Property(item => item.YearlyThreshold).HasPrecision(29, 10);
            code.HasIndex(item => new { item.CompanyId, item.Code, item.Version }).IsUnique();
            code.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            code.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            code.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceTaxLine>(line =>
        {
            foreach (var amount in new[] { nameof(FinanceTaxLine.Base), nameof(FinanceTaxLine.Amount), nameof(FinanceTaxLine.LedgerBase), nameof(FinanceTaxLine.LedgerAmount), nameof(FinanceTaxLine.TaxBase), nameof(FinanceTaxLine.TaxAmount) })
                line.Property<decimal>(amount).HasPrecision(29, 10);
            line.Property(item => item.Rate).HasPrecision(9, 4);
            line.HasIndex(item => item.EntryLineId).IsUnique();
            line.HasIndex(item => item.ReversesLineId).HasFilter("\"ReversesLineId\" IS NOT NULL");
            line.HasIndex(item => new { item.CompanyId, item.DocumentId });
            line.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.EntryLine).WithMany().HasForeignKey(item => item.EntryLineId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Code).WithMany().HasForeignKey(item => item.CodeId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.EvidenceBy).WithMany().HasForeignKey(item => item.EvidenceById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceTaxReturn>(filing =>
        {
            foreach (var amount in new[] { nameof(FinanceTaxReturn.Due), nameof(FinanceTaxReturn.Charged), nameof(FinanceTaxReturn.Claimed), nameof(FinanceTaxReturn.Withheld), nameof(FinanceTaxReturn.Lost), nameof(FinanceTaxReturn.Expired), nameof(FinanceTaxReturn.TaxableSales), nameof(FinanceTaxReturn.AllSales) })
                filing.Property<decimal>(amount).HasPrecision(29, 10);
            filing.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            filing.HasIndex(item => new { item.CompanyId, item.Return, item.FromDate }).IsUnique().HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceTaxReturns_OneLivePerMonth");
            filing.HasIndex(item => item.EntryId).IsUnique();
            filing.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            filing.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            filing.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            filing.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
            filing.HasMany(item => item.Lines).WithOne(item => item.Return).HasForeignKey(item => item.ReturnId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceTaxReturnLine>(line =>
        {
            line.HasIndex(item => item.TaxLineId).IsUnique();
            line.ToTable(table => table.HasCheckConstraint("CK_FinanceTaxReturnLines_OneOwner", "(\"ReturnId\" IS NULL) <> (\"PaperId\" IS NULL)"));
            line.HasOne(item => item.TaxLine).WithMany().HasForeignKey(item => item.TaxLineId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.Paper).WithMany().HasForeignKey(item => item.PaperId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceTaxPayment>(payment =>
        {
            payment.Property(item => item.Amount).HasPrecision(29, 10);
            payment.Property(item => item.LedgerAmount).HasPrecision(29, 10);
            payment.HasIndex(item => item.EntryId).IsUnique();
            payment.HasIndex(item => item.CompanyId);
            payment.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            payment.HasOne(item => item.Return).WithMany().HasForeignKey(item => item.ReturnId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceTaxParty>(party =>
        {
            party.Property(item => item.Version).IsConcurrencyToken();
            party.HasIndex(item => item.PartyId).IsUnique();
            party.HasIndex(item => item.CompanyId);
            party.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceTaxAccountLabel>(label =>
        {
            label.HasIndex(item => item.AccountId).IsUnique();
            label.HasIndex(item => item.CompanyId);
            label.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceIncomeTaxPaper>(paper =>
        {
            OneAsJson(paper, item => item.Input);
            OneAsJson(paper, item => item.Result);
            paper.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            paper.HasIndex(item => item.EntryId).IsUnique();
            paper.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            paper.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            paper.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            paper.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
