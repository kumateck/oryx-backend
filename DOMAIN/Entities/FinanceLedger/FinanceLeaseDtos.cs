namespace DOMAIN.Entities.FinanceLedger;

public class CreateFinanceLeaseRequest
{
    public Guid RequestId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public string Lessor { get; set; }
    public string Contract { get; set; }
    public Guid ClassId { get; set; }
    public bool? Factory { get; set; }
    public Guid CurrencyId { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public decimal? YearRate { get; set; }
    public List<FinanceLeasePayment> Payments { get; set; } = [];
    public FinanceLeaseExemption Exemption { get; set; }
    public bool PurchaseOption { get; set; }
    public decimal StartCosts { get; set; }
    public decimal Incentive { get; set; }
    /// <summary>What the thing costs when new, in the ledger currency. Asked for when the company limits leases of low value.</summary>
    public decimal? NewValue { get; set; }
    /// <summary>Empty depreciates over the term. With a sure purchase it is the life of the asset.</summary>
    public int? AssetMonths { get; set; }
    public string Note { get; set; }
}

/// <summary>Works out the debt and the schedule before anything is saved.</summary>
public class PreviewFinanceLeaseRequest
{
    public DateOnly StartsOn { get; set; }
    public decimal YearRate { get; set; }
    public List<FinanceLeasePayment> Payments { get; set; } = [];
}

public class FinanceLeaseChangeRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public decimal Amount { get; set; }
    public decimal? YearRate { get; set; }
    public DateOnly? EndsOn { get; set; }
    public List<FinanceLeasePayment> Payments { get; set; } = [];
    public decimal GivenBack { get; set; }
}

public class FinanceLeaseScheduleRowDto
{
    public DateOnly Date { get; set; }
    public decimal Opening { get; set; }
    public decimal Interest { get; set; }
    public decimal Payment { get; set; }
    public decimal Closing { get; set; }
}

public class FinanceLeasePreviewDto { public decimal Liability { get; set; } public decimal Interest { get; set; } public decimal Payments { get; set; } public List<FinanceLeaseScheduleRowDto> Rows { get; set; } = []; }

public class FinanceLeaseRowDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public string Lessor { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public FinanceLeaseExemption Exemption { get; set; }
    public FinanceLeaseStatus Status { get; set; }
    /// <summary>The debt in the currency of the lease, and in the ledger currency.</summary>
    public decimal Amount { get; set; }
    public decimal Value { get; set; }
    public decimal AssetValue { get; set; }
    public bool Waiting { get; set; }
}

public class FinanceLeaseDto : FinanceLeaseRowDto
{
    public FinanceOptionDto LedgerCurrency { get; set; }
    public string Contract { get; set; }
    public string Class { get; set; }
    public bool Factory { get; set; }
    public bool PurchaseOption { get; set; }
    public decimal StartCosts { get; set; }
    public decimal Incentive { get; set; }
    /// <summary>What the thing costs when new, in the ledger currency. Asked for when the company limits leases of low value.</summary>
    public decimal? NewValue { get; set; }
    public string Note { get; set; }
    public decimal? YearRate { get; set; }
    public Guid? AssetId { get; set; }
    public int? AssetMonths { get; set; }
    public DateOnly? EndedOn { get; set; }
    /// <summary>The plan under the terms of now.</summary>
    public List<FinanceLeaseScheduleRowDto> Schedule { get; set; } = [];
    public List<FinanceLeasePayment> Payments { get; set; } = [];
    public List<FinanceLeaseMoveDto> Moves { get; set; } = [];
    public List<FinanceLeaseChangeDto> Changes { get; set; } = [];
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class FinanceLeaseMoveDto
{
    public Guid EntryId { get; set; }
    public int? EntryNumber { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public decimal Amount { get; set; }
    public decimal Value { get; set; }
    public decimal Interest { get; set; }
    public decimal Exchange { get; set; }
    public decimal Paid { get; set; }
    public decimal BalanceAmount { get; set; }
    public decimal Balance { get; set; }
}

public class FinanceLeaseChangeDto
{
    public Guid Id { get; set; }
    public Guid LeaseId { get; set; }
    public string LeaseNumber { get; set; }
    public string LeaseName { get; set; }
    public FinanceLeaseChangeKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public decimal Amount { get; set; }
    public decimal? YearRate { get; set; }
    public DateOnly? EndsOn { get; set; }
    public List<FinanceLeasePayment> Payments { get; set; } = [];
    public decimal GivenBack { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public FinanceAssetChangeStatus Status { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

/// <summary>The figures of a period that the lease standard asks a company to show, in the ledger currency.</summary>
public class FinanceLeaseDisclosureDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Depreciation { get; set; }
    public decimal Interest { get; set; }
    public decimal ShortTermRent { get; set; }
    public decimal LowValueRent { get; set; }
    public decimal Exchange { get; set; }
    public decimal GainsAndLosses { get; set; }
    public decimal CashPaid { get; set; }
    public decimal AssetsAdded { get; set; }
    public decimal AssetValue { get; set; }
    public List<FinanceLeaseClassDto> Classes { get; set; } = [];
    public decimal Liability { get; set; }
    public decimal DueWithinAYear { get; set; }
    public decimal DueLater { get; set; }
    /// <summary>Payments still to come, before discounting, at the rate of the last day.</summary>
    public List<FinanceLeaseMaturityDto> Maturity { get; set; } = [];
    /// <summary>Why the payments to come cannot be shown, such as a missing rate.</summary>
    public string Problem { get; set; }
}

public class FinanceLeaseClassDto { public string Class { get; set; } public decimal Depreciation { get; set; } public decimal Value { get; set; } }
public class FinanceLeaseMaturityDto { public FinanceLeaseBand Band { get; set; } public decimal Amount { get; set; } }
public enum FinanceLeaseBand { WithinOneYear, OneToTwoYears, TwoToFiveYears, AfterFiveYears }
