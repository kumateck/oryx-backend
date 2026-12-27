namespace DOMAIN.Entities.Reports.Production;

public class PackagingUseFilter : ProductionReportFilter
{
    /// <summary>A line is marked when more than this many percent of what was received was rejected. 2 is the limit of final packing.</summary>
    public decimal Limit { get; set; } = 2;
}

/// <summary>Packaging material received for packed batches and what became of it. See docs/packaging-use-report.md.</summary>
public class PackagingUseReportDto : ProductionReportDto
{
    public decimal Limit { get; set; }
    public PackagingUseTotalsDto Totals { get; set; }
    public List<PackagingUseMaterialDto> ByMaterial { get; set; } = [];
    public List<PackagingUseRowDto> Rows { get; set; } = [];
}

public class PackagingUseTotalsDto
{
    public int Batches { get; set; }
    /// <summary>Packed batches whose record names no packaging material.</summary>
    public int BatchesWithoutMaterials { get; set; }
    public int Lines { get; set; }
    public int OverLimit { get; set; }
    public int NotAccounted { get; set; }
    public int DiffersFromStore { get; set; }
    public int NotReturned { get; set; }
}

/// <summary>The figures of a line or of a material. Received + extra = used + rejected + sampled + returned + not accounted for.</summary>
public abstract class PackagingUseFiguresDto
{
    public Guid MaterialId { get; set; }
    public string MaterialCode { get; set; }
    public string MaterialName { get; set; }
    /// <summary>The unit of every quantity here. Null when no requisition line says.</summary>
    public string Unit { get; set; }
    public decimal Received { get; set; }
    public decimal Extra { get; set; }
    public decimal Total { get; set; }
    public decimal Used { get; set; }
    public decimal Rejected { get; set; }
    public decimal Sampled { get; set; }
    public decimal Returned { get; set; }
    /// <summary>Above zero is missing; below zero, more was reported than received.</summary>
    public decimal NotAccounted { get; set; }
    public decimal? UsedPercent { get; set; }
    public decimal? RejectedPercent { get; set; }
}

public class PackagingUseMaterialDto : PackagingUseFiguresDto
{
    public int Batches { get; set; }
    public int OverLimit { get; set; }
}

public class PackagingUseRowDto : PackagingUseFiguresDto
{
    public Guid BatchId { get; set; }
    public string BatchNumber { get; set; }
    public Guid ProductId { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public string DepartmentName { get; set; }
    public DateTime PackedAt { get; set; }
    public bool OverLimit { get; set; }
    /// <summary>Why so much was rejected.</summary>
    public string Reason { get; set; }
    /// <summary>What the batch required, from its stock requisition.</summary>
    public decimal? Required { get; set; }
    /// <summary>Why the store handed over more or less than required.</summary>
    public string IssueReason { get; set; }
    /// <summary>What the store's bin cards say was issued on the requisition. Null when there is none, or its unit cannot be compared.</summary>
    public decimal? StoreIssued { get; set; }
    /// <summary>Received less issued by the store.</summary>
    public decimal? StoreDifference { get; set; }
    /// <summary>What stands on the batch's return notes. Null when it cannot be compared.</summary>
    public decimal? ReturnNote { get; set; }
    /// <summary>Returned according to packing, but on no return note.</summary>
    public decimal? NotReturned { get; set; }
}
