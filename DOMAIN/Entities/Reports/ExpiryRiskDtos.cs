namespace DOMAIN.Entities.Reports;

public enum ExpiryRiskKind { RawMaterial, PackagingMaterial, FinishedGoods }

/// <summary>When a batch expires, counted in calendar months from the day of the report.</summary>
public enum ExpiryRiskGroup { Expired, WithinThreeMonths, ThreeToSixMonths, SixToTwelveMonths, NoDate }

/// <summary>What the quantity left at expiry rests on, or why it cannot be worked out.</summary>
public enum ExpiryRiskBasis
{
    /// <summary>From the use of the item, first expiry first.</summary>
    Estimated,
    /// <summary>It expired already, so all of it is left.</summary>
    Expired,
    /// <summary>The item was not used in the period.</summary>
    NoUse,
    /// <summary>The department has too few days of records to say how fast anything is used.</summary>
    ShortRecords,
    /// <summary>Its stock and use are in units that cannot be converted to each other.</summary>
    Units,
    /// <summary>The batch has no expiry date.</summary>
    NoDate,
}

public class ExpiryRiskFilter
{
    public Guid? DepartmentId { get; set; }
    public Guid? WarehouseId { get; set; }
    public ExpiryRiskKind? Kind { get; set; }
    /// <summary>Show batches that expire within this many months: 3, 6 or 12.</summary>
    public int Months { get; set; } = 12;
    /// <summary>Work the rate of use out over this many months: 3, 6 or 12.</summary>
    public int UseMonths { get; set; } = 6;
}

public class ExpiryRiskReportDto
{
    public DateTime GeneratedAt { get; set; }
    /// <summary>The day the months and the days left are counted from.</summary>
    public DateOnly AsOf { get; set; }
    public int Months { get; set; }
    public int UseMonths { get; set; }
    public ExpiryRiskKind? Kind { get; set; }
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Guid? WarehouseId { get; set; }
    public string WarehouseName { get; set; }
    /// <summary>The currency of every amount.</summary>
    public string Currency { get; set; }
    public List<ExpiryRiskTotalDto> Groups { get; set; } = [];
    /// <summary>Released stock, soonest expiry first.</summary>
    public List<ExpiryRiskRowDto> Rows { get; set; } = [];
    /// <summary>Stock quality control has not released, or that is on hold or rejected. It is in no total and has no estimate.</summary>
    public List<ExpiryRiskHeldRowDto> NotReleased { get; set; } = [];
    /// <summary>The period of use of each department, and when it is shorter than asked for.</summary>
    public List<ExpiryRiskUsePeriodDto> UsePeriods { get; set; } = [];
    /// <summary>Released batches that expire after the months shown. They are in the estimate, not in the rows.</summary>
    public int LaterBatches { get; set; }
    /// <summary>Materials supplied without limit, such as water. They are left out.</summary>
    public int UnlimitedMaterials { get; set; }
    /// <summary>The departments and stores this person can choose.</summary>
    public List<ExpiryRiskChoiceDto> Departments { get; set; } = [];
    public List<ExpiryRiskChoiceDto> Warehouses { get; set; } = [];
}

public class ExpiryRiskChoiceDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public Guid? DepartmentId { get; set; }
}

/// <summary>Totals are money only. Quantities are in many units and are never added up.</summary>
public class ExpiryRiskTotalDto
{
    public ExpiryRiskGroup Group { get; set; }
    public int Batches { get; set; }
    /// <summary>The cost of the batches that have one. Null when none has.</summary>
    public decimal? Value { get; set; }
    public int NotCosted { get; set; }
    /// <summary>The cost of what will probably be left at expiry, or is left already. Null when no batch has both an estimate and a cost.</summary>
    public decimal? LeftValue { get; set; }
    /// <summary>Batches something will be left of, but without a cost, so it is not in <see cref="LeftValue"/>.</summary>
    public int LeftNotCosted { get; set; }
    /// <summary>Batches without an estimate, and their cost. It is not in <see cref="LeftValue"/>.</summary>
    public int NotEstimated { get; set; }
    public decimal? NotEstimatedValue { get; set; }
}

public class ExpiryRiskStockDto
{
    public ExpiryRiskKind Kind { get; set; }
    public ExpiryRiskGroup Group { get; set; }
    /// <summary>The material or product.</summary>
    public Guid ItemId { get; set; }
    public string Code { get; set; }
    public string Name { get; set; }
    public string PackingStyle { get; set; }
    public Guid BatchId { get; set; }
    public string BatchNumber { get; set; }
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Guid? WarehouseId { get; set; }
    public string WarehouseName { get; set; }
    /// <summary>It left the store for a production batch and is not used yet.</summary>
    public bool IssuedToProduction { get; set; }
    public DateTime? ExpiryDate { get; set; }
    /// <summary>The date is a retest date.</summary>
    public bool Retest { get; set; }
    public int? DaysLeft { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    /// <summary>Per <see cref="Unit"/>. Null when the batch has no cost; <see cref="NotCosted"/> says why.</summary>
    public decimal? UnitCost { get; set; }
    public decimal? Value { get; set; }
    public string NotCosted { get; set; }
}

public class ExpiryRiskRowDto : ExpiryRiskStockDto
{
    public ExpiryRiskBasis Basis { get; set; }
    /// <summary>What the department used of the item in its period, in <see cref="ExpiryRiskStockDto.Unit"/>. Null when it cannot be said.</summary>
    public decimal? UsedInPeriod { get; set; }
    public int? UseDays { get; set; }
    public decimal? UsePer30Days { get; set; }
    /// <summary>What will probably be left when the batch expires. Null when there is no estimate.</summary>
    public decimal? LeftQuantity { get; set; }
    public decimal? LeftValue { get; set; }
}

public class ExpiryRiskHeldRowDto : ExpiryRiskStockDto
{
    public string Reason { get; set; }
}

public class ExpiryRiskUsePeriodDto
{
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    /// <summary>True for goods sent to customers, false for materials used.</summary>
    public bool FinishedGoods { get; set; }
    /// <summary>Null when nothing was ever recorded.</summary>
    public DateOnly? From { get; set; }
    public int Days { get; set; }
    /// <summary>The records start after the first day asked for.</summary>
    public bool Shortened { get; set; }
    /// <summary>There are too few days to work anything out.</summary>
    public bool TooShort { get; set; }
}
