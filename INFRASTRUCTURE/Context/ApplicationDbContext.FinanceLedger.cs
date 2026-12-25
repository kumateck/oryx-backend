using System.Linq.Expressions;
using System.Text.Json;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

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

    public DbSet<FinanceEvent> FinanceEvents => Set<FinanceEvent>();
    public DbSet<FinancePostingRule> FinancePostingRules => Set<FinancePostingRule>();
    public DbSet<FinanceCostCentre> FinanceCostCentres => Set<FinanceCostCentre>();
    public DbSet<FinanceBudget> FinanceBudgets => Set<FinanceBudget>();
    public DbSet<FinanceBudgetLine> FinanceBudgetLines => Set<FinanceBudgetLine>();
    public DbSet<FinanceBudgetRule> FinanceBudgetRules => Set<FinanceBudgetRule>();
    public DbSet<FinanceCommitment> FinanceCommitments => Set<FinanceCommitment>();
    public DbSet<FinanceParty> FinanceParties => Set<FinanceParty>();
    public DbSet<FinanceMatch> FinanceMatches => Set<FinanceMatch>();
    public DbSet<FinanceMatchLine> FinanceMatchLines => Set<FinanceMatchLine>();
    public DbSet<FinanceLot> FinanceLots => Set<FinanceLot>();
    public DbSet<FinanceStockMove> FinanceStockMoves => Set<FinanceStockMove>();
    public DbSet<FinanceProductionRate> FinanceProductionRates => Set<FinanceProductionRate>();
    public DbSet<FinancePayroll> FinancePayrolls => Set<FinancePayroll>();
    public DbSet<FinancePayItem> FinancePayItems => Set<FinancePayItem>();
    public DbSet<FinancePayDepartment> FinancePayDepartments => Set<FinancePayDepartment>();
    public DbSet<FinancePayrollGroupChange> FinancePayrollGroupChanges => Set<FinancePayrollGroupChange>();
    public DbSet<FinanceStaffProvision> FinanceStaffProvisions => Set<FinanceStaffProvision>();
    public DbSet<FinanceRebateAgreement> FinanceRebateAgreements => Set<FinanceRebateAgreement>();
    public DbSet<FinanceRebateChange> FinanceRebateChanges => Set<FinanceRebateChange>();
    public DbSet<FinanceRebateClaim> FinanceRebateClaims => Set<FinanceRebateClaim>();
    public DbSet<FinanceRebateCredit> FinanceRebateCredits => Set<FinanceRebateCredit>();

    public DbSet<FinanceCloseSignature> FinanceCloseSignatures => Set<FinanceCloseSignature>();
    public DbSet<FinancePeriodClosing> FinancePeriodClosings => Set<FinancePeriodClosing>();
    public DbSet<FinancePeriodReopening> FinancePeriodReopenings => Set<FinancePeriodReopening>();
    public DbSet<FinanceSettingChange> FinanceSettingChanges => Set<FinanceSettingChange>();

    public DbSet<FinanceGroup> FinanceGroups => Set<FinanceGroup>();
    public DbSet<FinanceGroupMember> FinanceGroupMembers => Set<FinanceGroupMember>();
    public DbSet<FinanceGroupCompany> FinanceGroupCompanies => Set<FinanceGroupCompany>();
    public DbSet<FinanceOwnershipChange> FinanceOwnershipChanges => Set<FinanceOwnershipChange>();
    public DbSet<FinanceGroupRate> FinanceGroupRates => Set<FinanceGroupRate>();
    public DbSet<FinanceGroupInflation> FinanceGroupInflations => Set<FinanceGroupInflation>();
    public DbSet<FinanceGroupAccount> FinanceGroupAccounts => Set<FinanceGroupAccount>();
    public DbSet<FinanceGroupAccountMatch> FinanceGroupAccountMatches => Set<FinanceGroupAccountMatch>();
    public DbSet<FinanceDealing> FinanceDealings => Set<FinanceDealing>();
    public DbSet<FinanceDealingPart> FinanceDealingParts => Set<FinanceDealingPart>();
    public DbSet<FinanceDealingPosting> FinanceDealingPostings => Set<FinanceDealingPosting>();
    public DbSet<FinanceGroupGoodsLink> FinanceGroupGoodsLinks => Set<FinanceGroupGoodsLink>();
    public DbSet<FinanceGroupEntry> FinanceGroupEntries => Set<FinanceGroupEntry>();
    public DbSet<FinanceGroupReport> FinanceGroupReports => Set<FinanceGroupReport>();
    public DbSet<FinanceFacility> FinanceFacilities => Set<FinanceFacility>();
    public DbSet<FinanceFacilityLimit> FinanceFacilityLimits => Set<FinanceFacilityLimit>();
    public DbSet<FinanceFunding> FinanceFundings => Set<FinanceFunding>();
    public DbSet<FinanceFundingTerms> FinanceFundingTerms => Set<FinanceFundingTerms>();
    public DbSet<FinanceFundingStep> FinanceFundingSteps => Set<FinanceFundingStep>();
    public DbSet<FinanceFundingMove> FinanceFundingMoves => Set<FinanceFundingMove>();
    public DbSet<FinanceFundingDocuments> FinanceFundingDocuments => Set<FinanceFundingDocuments>();
    public DbSet<FinanceFundingOrder> FinanceFundingOrders => Set<FinanceFundingOrder>();
    public DbSet<FinanceCovenant> FinanceCovenants => Set<FinanceCovenant>();
    public DbSet<FinanceCovenantTest> FinanceCovenantTests => Set<FinanceCovenantTest>();
    public DbSet<FinanceFundingPayment> FinanceFundingPayments => Set<FinanceFundingPayment>();
    public DbSet<FinanceFundingSetting> FinanceFundingSettings => Set<FinanceFundingSetting>();

    /// <summary>A small list that is written once with its row and never searched, kept as JSON in the row.</summary>
    private static void KeepAsJson<TRow, TItem>(EntityTypeBuilder<TRow> row, Expression<Func<TRow, List<TItem>>> list) where TRow : class =>
        row.Property(list).HasColumnType("jsonb").HasConversion(
            items => JsonSerializer.Serialize(items, JsonSerializerOptions.Web), text => JsonSerializer.Deserialize<List<TItem>>(text, JsonSerializerOptions.Web),
            new ValueComparer<List<TItem>>((left, right) => JsonSerializer.Serialize(left, JsonSerializerOptions.Web) == JsonSerializer.Serialize(right, JsonSerializerOptions.Web),
                items => JsonSerializer.Serialize(items, JsonSerializerOptions.Web).GetHashCode(), items => items.ToList()));

    private static void ConfigureFinanceLedger(ModelBuilder builder)
    {
        ConfigureFinanceAssets(builder);
        ConfigureFinancePayroll(builder);
        ConfigureFinanceGroups(builder);
        ConfigureFinanceFunding(builder);
        ConfigureFinanceCredit(builder);
        builder.Entity<FinanceEvent>(fact =>
        {
            KeepAsJson(fact, item => item.Amounts);
            KeepAsJson(fact, item => item.Settles);
            fact.Property(item => item.Settles).IsRequired();
            fact.Property(item => item.Stock).HasColumnType("jsonb").HasConversion(
                item => JsonSerializer.Serialize(item, JsonSerializerOptions.Web), text => JsonSerializer.Deserialize<FinanceEventStock>(text, JsonSerializerOptions.Web),
                new ValueComparer<FinanceEventStock>((left, right) => JsonSerializer.Serialize(left, JsonSerializerOptions.Web) == JsonSerializer.Serialize(right, JsonSerializerOptions.Web),
                    item => JsonSerializer.Serialize(item, JsonSerializerOptions.Web).GetHashCode(), item => item));
            fact.HasIndex(item => new { item.CompanyId, item.SourceKey }).IsUnique();
            fact.HasIndex(item => new { item.CompanyId, item.EffectKey }).IsUnique().HasFilter("\"Status\" = 1").HasDatabaseName("IX_FinanceEvents_OnePostedEffect");
            fact.HasIndex(item => item.NextAttemptAt).HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceEvents_Due");
            fact.HasIndex(item => new { item.CompanyId, item.Status, item.Date });
            fact.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            fact.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            fact.HasOne(item => item.DismissedBy).WithMany().HasForeignKey(item => item.DismissedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePostingRule>(rule =>
        {
            KeepAsJson(rule, item => item.Lines);
            rule.HasIndex(item => new { item.CompanyId, item.Type, item.Version }).IsUnique();
            rule.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            rule.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            rule.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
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
            entry.HasIndex(item => item.EventId).IsUnique();
            entry.HasOne(item => item.Event).WithMany().HasForeignKey(item => item.EventId).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne(item => item.Rule).WithMany().HasForeignKey(item => item.RuleId).OnDelete(DeleteBehavior.Restrict);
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
            line.HasOne(item => item.Party).WithMany().HasForeignKey(item => item.PartyId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.CostCentre).WithMany().HasForeignKey(item => item.CostCentreId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceCostCentre>(centre =>
        {
            centre.Property(item => item.Version).IsConcurrencyToken();
            centre.HasIndex(item => new { item.CompanyId, item.Code }).IsUnique();
            centre.HasIndex(item => new { item.CompanyId, item.DepartmentId }).IsUnique().HasFilter("\"DepartmentId\" IS NOT NULL");
            centre.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            centre.HasOne(item => item.Department).WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            centre.HasOne(item => item.Manager).WithMany().HasForeignKey(item => item.ManagerId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceBudget>(budget =>
        {
            KeepAsJson(budget, item => item.Moves);
            budget.Property(item => item.Moves).IsRequired();
            budget.Property(item => item.Version).IsConcurrencyToken();
            budget.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            budget.HasIndex(item => new { item.CompanyId, item.Year, item.Number }).IsUnique();
            // One first budget a year, and one next version after each: so exactly one approved budget is current.
            budget.HasIndex(item => new { item.CompanyId, item.Year }).IsUnique().HasFilter("\"Kind\" = 0 AND \"Status\" = 2").HasDatabaseName("IX_FinanceBudgets_OneOriginal");
            budget.HasIndex(item => item.BasedOnId).IsUnique().HasFilter("\"Kind\" <> 3 AND \"Status\" = 2").HasDatabaseName("IX_FinanceBudgets_OneNext");
            budget.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            budget.HasOne(item => item.BasedOn).WithMany().HasForeignKey(item => item.BasedOnId).OnDelete(DeleteBehavior.NoAction);
            budget.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            budget.HasOne(item => item.SubmittedBy).WithMany().HasForeignKey(item => item.SubmittedById).OnDelete(DeleteBehavior.Restrict);
            budget.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
            budget.HasMany(item => item.Lines).WithOne(item => item.Budget).HasForeignKey(item => item.BudgetId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceBudgetLine>(line =>
        {
            KeepAsJson(line, item => item.Months);
            line.Property(item => item.Months).IsRequired();
            line.ToTable(table => table.HasCheckConstraint("CK_FinanceBudgetLines_Months", "jsonb_array_length(\"Months\") = 12"));
            line.HasIndex(item => new { item.BudgetId, item.AccountId, item.CostCentreId }).IsUnique().AreNullsDistinct(false);
            line.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
            line.HasOne(item => item.CostCentre).WithMany().HasForeignKey(item => item.CostCentreId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceBudgetRule>(rule =>
        {
            rule.Property(item => item.TolerancePercent).HasPrecision(5, 2);
            rule.HasIndex(item => new { item.CompanyId, item.AccountId, item.FromDate });
            rule.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            rule.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
            rule.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            rule.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceCommitment>(held =>
        {
            held.Property(item => item.Amount).HasPrecision(29, 10);
            held.Property(item => item.CurrencyAmount).HasPrecision(29, 10);
            held.HasIndex(item => new { item.CompanyId, item.StepKey, item.Order }).IsUnique();
            held.HasIndex(item => new { item.CompanyId, item.SourceKey });
            held.HasIndex(item => new { item.CompanyId, item.Date });
            held.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            held.HasOne(item => item.Account).WithMany().HasForeignKey(item => item.AccountId).OnDelete(DeleteBehavior.Restrict);
            held.HasOne(item => item.CostCentre).WithMany().HasForeignKey(item => item.CostCentreId).OnDelete(DeleteBehavior.Restrict);
            held.HasOne(item => item.Currency).WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            held.HasOne(item => item.ApprovedOverBy).WithMany().HasForeignKey(item => item.ApprovedOverById).OnDelete(DeleteBehavior.Restrict);
            held.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceLot>(lot =>
        {
            lot.HasIndex(item => new { item.CompanyId, item.Key }).IsUnique();
            lot.HasIndex(item => new { item.CompanyId, item.ItemKey });
            lot.HasIndex(item => new { item.CompanyId, item.Number });
            lot.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceStockMove>(move =>
        {
            foreach (var amount in new[] { nameof(FinanceStockMove.Quantity), nameof(FinanceStockMove.Value), nameof(FinanceStockMove.ActualCost), nameof(FinanceStockMove.FromQuantity) })
                move.Property<decimal>(amount).HasPrecision(29, 10);
            move.HasIndex(item => new { item.EntryId, item.Order }).IsUnique();
            move.HasIndex(item => new { item.LotId, item.Place });
            move.HasIndex(item => new { item.CompanyId, item.Place });
            move.HasOne(item => item.Entry).WithMany().HasForeignKey(item => item.EntryId).OnDelete(DeleteBehavior.Restrict);
            move.HasOne(item => item.Lot).WithMany().HasForeignKey(item => item.LotId).OnDelete(DeleteBehavior.Restrict);
            move.HasOne(item => item.FromLot).WithMany().HasForeignKey(item => item.FromLotId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceProductionRate>(rate =>
        {
            rate.Property(item => item.MonthlyCost).HasPrecision(29, 10);
            rate.Property(item => item.NormalHours).HasPrecision(29, 10);
            rate.ToTable(table => table.HasCheckConstraint("CK_FinanceProductionRates_Amounts", "\"MonthlyCost\" > 0 AND \"NormalHours\" > 0"));
            rate.HasIndex(item => new { item.CompanyId, item.Kind, item.WorkCentre, item.FromDate }).IsUnique()
                .HasFilter("\"Status\" <> 2").HasDatabaseName("IX_FinanceProductionRates_OneLivePerDay");
            rate.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            rate.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceCloseSignature>(signature =>
        {
            signature.HasIndex(item => new { item.PeriodId, item.Round, item.Task });
            signature.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            signature.HasOne(item => item.Period).WithMany().HasForeignKey(item => item.PeriodId).OnDelete(DeleteBehavior.Restrict);
            signature.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePeriodClosing>(closing =>
        {
            KeepAsJson(closing, item => item.Tasks);
            closing.HasIndex(item => new { item.PeriodId, item.Round }).IsUnique();
            closing.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            closing.HasOne(item => item.Period).WithMany().HasForeignKey(item => item.PeriodId).OnDelete(DeleteBehavior.Restrict);
            closing.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinancePeriodReopening>(reopening =>
        {
            reopening.HasIndex(item => item.PeriodId).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinancePeriodReopenings_OneWaiting");
            reopening.HasIndex(item => new { item.PeriodId, item.Status });
            reopening.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            reopening.HasOne(item => item.Period).WithMany().HasForeignKey(item => item.PeriodId).OnDelete(DeleteBehavior.Restrict);
            reopening.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            reopening.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceSettingChange>(change =>
        {
            change.HasIndex(item => new { item.CompanyId, item.Key }).IsUnique().HasFilter("\"Status\" = 0").HasDatabaseName("IX_FinanceSettingChanges_OneWaiting");
            change.HasIndex(item => new { item.CompanyId, item.Key, item.Status, item.DecidedAt });
            change.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            change.HasOne(item => item.DecidedBy).WithMany().HasForeignKey(item => item.DecidedById).OnDelete(DeleteBehavior.Restrict);
        });
        ConfigureFinanceExpenses(builder);
        ConfigureFinanceRebates(builder);
        builder.Entity<FinanceParty>(party =>
        {
            party.Property(item => item.Version).IsConcurrencyToken();
            party.HasIndex(item => new { item.CompanyId, item.Key }).IsUnique();
            party.HasIndex(item => new { item.CompanyId, item.Name });
            party.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceMatch>(match =>
        {
            match.HasIndex(item => new { item.CompanyId, item.RequestId }).IsUnique();
            match.HasIndex(item => item.UndoesMatchId).IsUnique();
            match.HasOne(item => item.Company).WithMany().HasForeignKey(item => item.CompanyId).OnDelete(DeleteBehavior.Restrict);
            match.HasOne(item => item.UndoesMatch).WithMany().HasForeignKey(item => item.UndoesMatchId).OnDelete(DeleteBehavior.Restrict);
            match.HasOne(item => item.Event).WithMany().HasForeignKey(item => item.EventId).OnDelete(DeleteBehavior.Restrict);
            match.HasOne(item => item.Reversal).WithMany().HasForeignKey(item => item.ReversalId).OnDelete(DeleteBehavior.Restrict);
            match.HasOne(item => item.CreatedBy).WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
            match.HasMany(item => item.Lines).WithOne(item => item.Match).HasForeignKey(item => item.MatchId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<FinanceMatchLine>(line =>
        {
            line.Property(item => item.Amount).HasPrecision(29, 10);
            line.Property(item => item.CurrencyAmount).HasPrecision(29, 10);
            line.HasIndex(item => new { item.MatchId, item.EntryLineId }).IsUnique();
            line.HasOne(item => item.EntryLine).WithMany().HasForeignKey(item => item.EntryLineId).OnDelete(DeleteBehavior.Restrict);
        });
        ConfigureFinanceBank(builder);
    }
}
