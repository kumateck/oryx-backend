namespace DOMAIN.Entities.FinanceLedger;

public class FinanceAssetClassDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public FinanceAssetKind Kind { get; set; }
    public FinanceDepreciationMethod Method { get; set; }
    public int? LifeMonths { get; set; }
    public decimal? YearRate { get; set; }
    public decimal ResidualShare { get; set; }
    public bool Factory { get; set; }
    public string TaxClass { get; set; }
    public bool Closed { get; set; }
    public int Assets { get; set; }
    public int Version { get; set; }
}

public class SaveFinanceAssetClassRequest
{
    public string Name { get; set; }
    /// <summary>Fixed once the class exists.</summary>
    public FinanceAssetKind Kind { get; set; }
    public FinanceDepreciationMethod Method { get; set; }
    public int? LifeMonths { get; set; }
    public decimal? YearRate { get; set; }
    public decimal ResidualShare { get; set; }
    public bool Factory { get; set; }
    public string TaxClass { get; set; }
    public bool Closed { get; set; }
    public int Version { get; set; }
}

/// <summary>What the forms for assets and leases choose from.</summary>
public class FinanceAssetOptionsDto
{
    public FinanceOptionDto LedgerCurrency { get; set; }
    public FinanceOptionDto TaxCurrency { get; set; }
    public List<FinanceOptionDto> Currencies { get; set; } = [];
    public List<FinanceAssetClassDto> Classes { get; set; } = [];
    public List<FinanceOptionDto> Departments { get; set; } = [];
    public List<FinanceTaxClassDto> TaxClasses { get; set; } = [];
    public List<string> Locations { get; set; } = [];
}

public class FinanceTaxClassDto
{
    public string Key { get; set; }
    public string Name { get; set; }
    /// <summary>Empty when it follows the life of the asset.</summary>
    public decimal? Rate { get; set; }
    public bool Shared { get; set; }
}

/// <summary>An equipment record of ORYX, read only.</summary>
public class FinanceAssetEquipmentDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public string Location { get; set; }
    public string Department { get; set; }
    public string Model { get; set; }
    public string SerialNumber { get; set; }
}

public class FinanceAssetRowDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public string Class { get; set; }
    public FinanceAssetKind Kind { get; set; }
    public FinanceAssetStatus Status { get; set; }
    public Guid? ParentId { get; set; }
    public string Parent { get; set; }
    public DateOnly AcquiredOn { get; set; }
    public DateOnly? ReadyOn { get; set; }
    public string Location { get; set; }
    public decimal Cost { get; set; }
    public decimal Depreciation { get; set; }
    public decimal Value { get; set; }
    /// <summary>A request about it waits for approval.</summary>
    public bool Waiting { get; set; }
}

public class FinanceAssetDto : FinanceAssetRowDto
{
    public Guid ClassId { get; set; }
    public bool Factory { get; set; }
    public DateOnly? DisposedOn { get; set; }
    public decimal Reserve { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public FinanceAssetTermsDto Terms { get; set; }
    public FinanceAssetPlan Plan { get; set; }
    public Guid? DepartmentId { get; set; }
    public string Department { get; set; }
    public string Custodian { get; set; }
    public string SerialNumber { get; set; }
    public string Note { get; set; }
    public string TaxClass { get; set; }
    public FinanceAssetEquipmentDto Equipment { get; set; }
    public Guid? LeaseId { get; set; }
    public List<FinanceAssetRowDto> Parts { get; set; } = [];
    public List<FinanceAssetChangeDto> Changes { get; set; } = [];
    public int Version { get; set; }
}

public class FinanceAssetTermsDto
{
    public DateOnly FromMonth { get; set; }
    public FinanceDepreciationMethod Method { get; set; }
    public int? Months { get; set; }
    public decimal? YearRate { get; set; }
    public decimal? Units { get; set; }
    public decimal Residual { get; set; }
    public decimal Base { get; set; }
}

public class FinanceAssetChangeDto
{
    public Guid Id { get; set; }
    public Guid AssetId { get; set; }
    public string AssetNumber { get; set; }
    public string AssetName { get; set; }
    public FinanceAssetChangeKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public FinanceAssetChangeDetails Details { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public string Party { get; set; }
    public FinanceAssetChangeStatus Status { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceAssetPart
{
    public string Name { get; set; }
    /// <summary>Its share of the cost, in the currency of the bill.</summary>
    public decimal Amount { get; set; }
    public decimal Depreciated { get; set; }
    public FinanceAssetPlan Plan { get; set; }
    public string SerialNumber { get; set; }
}

public class CreateFinanceAssetRequest
{
    public Guid RequestId { get; set; }
    public string Name { get; set; }
    /// <summary>Empty lets ORYX give the next number.</summary>
    public string Number { get; set; }
    public Guid ClassId { get; set; }
    public Guid? ParentId { get; set; }
    /// <summary>The company already had it before ORYX: its value comes from the opening balance, not from a purchase.</summary>
    public bool TakeOn { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    /// <summary>Costs, currency, supplier, bill, ready date and depreciation.</summary>
    public FinanceAssetChangeDetails Details { get; set; } = new();
    public List<CreateFinanceAssetPart> Parts { get; set; } = [];
    public bool? Factory { get; set; }
    public string SerialNumber { get; set; }
    public string Note { get; set; }
    public Guid? EquipmentId { get; set; }
    public string TaxClass { get; set; }
}

public class EditFinanceAssetRequest
{
    public string Name { get; set; }
    public string SerialNumber { get; set; }
    public string Note { get; set; }
    public Guid? EquipmentId { get; set; }
    public int Version { get; set; }
}

public class FinanceAssetChangeRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public FinanceAssetChangeDetails Details { get; set; } = new();
}

/// <summary>What one entry did to an asset.</summary>
public class FinanceAssetMoveDto
{
    public Guid EntryId { get; set; }
    public int? EntryNumber { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public FinanceAssetMoveKind Kind { get; set; }
    public bool Reversal { get; set; }
    public decimal Cost { get; set; }
    public decimal Depreciation { get; set; }
    public decimal Result { get; set; }
    public decimal Value { get; set; }
}

public class FinanceAssetScheduleDto
{
    /// <summary>Units are charged as they are made, so there is no plan by month.</summary>
    public bool ByUnits { get; set; }
    public List<FinanceAssetScheduleRowDto> Rows { get; set; } = [];
}

public class FinanceAssetScheduleRowDto
{
    public DateOnly Month { get; set; }
    public decimal Charge { get; set; }
    public decimal Value { get; set; }
    /// <summary>The month is posted. The others are the plan.</summary>
    public bool Posted { get; set; }
}

/// <summary>The register beside the ledger on one day.</summary>
public class FinanceAssetProofDto
{
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    /// <summary>Every amount in the register is in the ledger, and the other way round.</summary>
    public bool Agrees { get; set; }
    public List<FinanceAssetProofRowDto> Accounts { get; set; } = [];
}

public class FinanceAssetProofRowDto
{
    public FinanceAccountRole Role { get; set; }
    public Guid? AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public decimal Register { get; set; }
    public decimal Ledger { get; set; }
    /// <summary>In the ledger without an asset or a lease: entries from before the account got its use, or from another rule.</summary>
    public decimal Outside { get; set; }
}

/// <summary>From the first day to the last: what was there, what came, what went and what is left, by class.</summary>
public class FinanceAssetMovementDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceAssetMovementRowDto> Classes { get; set; } = [];
    public FinanceAssetMovementRowDto Total { get; set; }
}

public class FinanceAssetMovementRowDto
{
    public string Class { get; set; }
    public FinanceAssetKind? Kind { get; set; }
    public int Assets { get; set; }
    public decimal CostOpening { get; set; }
    public decimal Added { get; set; }
    public decimal Revalued { get; set; }
    public decimal CostLeft { get; set; }
    public decimal CostClosing { get; set; }
    public decimal DepreciationOpening { get; set; }
    public decimal Charged { get; set; }
    public decimal Impaired { get; set; }
    public decimal DepreciationLeft { get; set; }
    public decimal DepreciationClosing { get; set; }
    public decimal ValueOpening { get; set; }
    public decimal ValueClosing { get; set; }
    /// <summary>Part of the closing value that is still being built.</summary>
    public decimal UnderConstruction { get; set; }
}

public class FinanceAssetRunRequest
{
    public Guid RequestId { get; set; }
    /// <summary>Any day of the month.</summary>
    public DateOnly Month { get; set; }
    /// <summary>What each asset with the units method made in the month.</summary>
    public List<FinanceAssetRunUnits> Units { get; set; } = [];
}

public class FinanceAssetRunUnits { public Guid AssetId { get; set; } public decimal Units { get; set; } }

public class FinanceAssetRunPreviewDto
{
    public DateOnly Month { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceAssetRunLine> Lines { get; set; } = [];
    public decimal Total { get; set; }
    public decimal Exchange { get; set; }
    /// <summary>What must be settled first, in words. Empty means the month can be prepared.</summary>
    public List<string> Problems { get; set; } = [];
    /// <summary>Assets that need to know how much they made.</summary>
    public List<FinanceAssetRunLine> NeedUnits { get; set; } = [];
}

public class FinanceAssetRunDto
{
    public Guid Id { get; set; }
    public DateOnly Month { get; set; }
    public FinanceAssetRunKind Kind { get; set; }
    public FinanceAssetChangeStatus Status { get; set; }
    public decimal Total { get; set; }
    public decimal Exchange { get; set; }
    public int Count { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class FinanceAssetRunDetailDto : FinanceAssetRunDto
{
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceAssetRunLine> Lines { get; set; } = [];
}

public class FinanceAssetRunsDto
{
    /// <summary>The month to do next. Empty when nothing is there to charge.</summary>
    public DateOnly? Next { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceAssetRunDto> Runs { get; set; } = [];
}

public class FinanceAssetTaxBookDto
{
    /// <summary>Why there is no tax book, or empty.</summary>
    public string Missing { get; set; }
    public string Rules { get; set; }
    public List<string> Notes { get; set; } = [];
    public string ReviewedBy { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public int Year { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    /// <summary>The figures of the year: worked out now, or as they were approved.</summary>
    public List<FinanceAssetTaxLine> Lines { get; set; } = [];
    public decimal Allowance { get; set; }
    public decimal Income { get; set; }
    public decimal Closing { get; set; }
    /// <summary>What must be settled before the year can be prepared.</summary>
    public List<string> Problems { get; set; } = [];
    public List<FinanceAssetTaxItemDto> Items { get; set; } = [];
    public List<FinanceAssetTaxYearDto> Years { get; set; } = [];
    public List<FinanceTaxClassDto> Classes { get; set; } = [];
}

public class FinanceAssetTaxItemDto
{
    public Guid Id { get; set; }
    public FinanceAssetTaxItemKind Kind { get; set; }
    public string TaxClass { get; set; }
    public string Description { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public decimal AllowedBefore { get; set; }
}

public class FinanceAssetTaxYearDto
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public FinanceDecision Status { get; set; }
    public decimal Allowance { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

/// <summary>What was left in a pool before ORYX, in the tax currency.</summary>
public class CreateFinanceAssetTaxOpeningRequest
{
    public string TaxClass { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>What is left in a shared pool, or the first cost of an asset with a pool of its own.</summary>
    public decimal Amount { get; set; }
    public decimal AllowedBefore { get; set; }
    public int? LifeYears { get; set; }
    public string Description { get; set; }
}

public class CreateFinanceAssetCountRequest { public string Name { get; set; } public DateOnly Date { get; set; } public string Location { get; set; } }

public class CountFinanceAssetRequest
{
    public Guid AssetId { get; set; }
    public FinanceAssetFound Found { get; set; }
    public string Location { get; set; }
    public FinanceAssetCondition? Condition { get; set; }
    public string Note { get; set; }
}

public class FinanceAssetCountDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public DateOnly Date { get; set; }
    public string Location { get; set; }
    public FinanceAssetCountStatus Status { get; set; }
    public int Total { get; set; }
    public int Counted { get; set; }
    public int Missing { get; set; }
    public int Elsewhere { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
}

public class FinanceAssetCountDetailDto : FinanceAssetCountDto
{
    /// <summary>The person asking counted part of it, so someone else must approve.</summary>
    public bool CountedByMe { get; set; }
    public List<FinanceAssetCountLineDto> Lines { get; set; } = [];
}

public class FinanceAssetCountLineDto
{
    public Guid AssetId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public string SerialNumber { get; set; }
    public string Expected { get; set; }
    public FinanceAssetFound Found { get; set; }
    public string Location { get; set; }
    public FinanceAssetCondition? Condition { get; set; }
    public string Note { get; set; }
    public string CountedBy { get; set; }
}

public class PreviewFinanceAssetRequest { public decimal Cost { get; set; } public DateOnly ReadyOn { get; set; } public FinanceAssetPlan Plan { get; set; } }
