using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Reviews;

namespace DOMAIN.Entities.Costing;

public class PrepareCostingPriceListRequest
{
    /// <summary>Leave empty: new revisions belong to the consolidated Price List Master. Only earlier division drafts carry one.</summary>
    public Division? Division { get; set; }
    [Required, StringLength(100)] public string DocumentNumber { get; set; }
    [Range(0, 100000)] public int RevisionNumber { get; set; }
    public DateTime EffectiveFrom { get; set; }
    [Required, StringLength(2000)] public string RevisionReason { get; set; }
    public Guid? PreviousRevisionId { get; set; }
}

public class UpdateCostingPriceListRequest : PrepareCostingPriceListRequest
{
    public int Version { get; set; }
}

public class SaveCostingPriceListLineRequest
{
    public int Version { get; set; }
    public Guid ProductId { get; set; }
    public Guid ProductPackingId { get; set; }
    public decimal? Price { get; set; }
    [StringLength(100)] public string PriceUoM { get; set; }
    public Guid? CurrencyId { get; set; }
}

public class SubmitCostingPriceListRequest { public int Version { get; set; } }

public class ReturnCostingPriceListRequest
{
    public int Version { get; set; }
    /// <summary>What needs correcting. Required.</summary>
    public string Comments { get; set; }
}

public class CostingPackingOptionDto
{
    public Guid ProductId { get; set; }
    public Guid ProductPackingId { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Division Division { get; set; }
}

public class CostingPriceListSummaryDto
{
    public Guid Id { get; set; }
    /// <summary>Empty for the consolidated Price List Master; set on the earlier Beta and Non-Beta lists.</summary>
    public Division? Division { get; set; }
    public string DocumentNumber { get; set; }
    public int RevisionNumber { get; set; }
    public Guid? PreviousRevisionId { get; set; }
    public int? SupersedesRevision { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public string RevisionReason { get; set; }
    public CostingPriceListStatus Status { get; set; }
    public string Stage { get; set; }
    public DocumentReviewStatus? ReviewStatus { get; set; }
    public int Version { get; set; }
    public int LineCount { get; set; }
    public string PreparedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ApprovedAt { get; set; }
    /// <summary>Who gave the final approval, for the list's "Approved by" column; empty until approved.</summary>
    public string ApprovedByName { get; set; }
}

public class CostingPriceListSignatoryDto
{
    public string Name { get; set; }
    public string Designation { get; set; }
    public string Signature { get; set; }
    public DateTime? SignedAt { get; set; }
}

public class CostingPriceListDetailDto : CostingPriceListSummaryDto
{
    public Guid? CorrectionOfId { get; set; }
    public Guid? OpenCorrectionId { get; set; }
    /// <summary>Whether it waits for this caller's approval and they may return it for correction.</summary>
    public bool CanReturnFromApproval { get; set; }
    public CostingPriceListSignatoryDto PreparedBySignatory { get; set; }
    public CostingPriceListSignatoryDto CheckedBy { get; set; }
    public CostingPriceListSignatoryDto ApprovedBy { get; set; }
}

public class CostingPriceListLineDto
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Division? ProductDivision { get; set; }
    public decimal? Price { get; set; }
    public decimal? PreviousPrice { get; set; }
    public string PreviousCurrencySymbol { get; set; }
    public string PreviousPriceUoM { get; set; }
    public Guid? PreviousCurrencyId { get; set; }
    public string PriceUoM { get; set; }
    public Guid? CurrencyId { get; set; }
    public string CurrencyName { get; set; }
    public string CurrencySymbol { get; set; }
}

public class CostingPriceListPrintDto
{
    public CostingPriceListDetailDto Revision { get; set; }
    public List<CostingPriceListLineDto> Lines { get; set; } = [];
}

public class CostingPriceListPageDto
{
    public IEnumerable<CostingPriceListSummaryDto> Data { get; set; } = [];
    public int PageIndex { get; set; }
    public int PageCount { get; set; }
    public int TotalRecordCount { get; set; }
    public int NumberOfPagesToShow { get; set; }
    public int StartPageIndex { get; set; }
    public int StopPageIndex { get; set; }
    public CostingPriceListSummaryDto LatestApproved { get; set; }
    public Guid? OpenRevisionId { get; set; }
    public int NextRevisionNumber { get; set; }
    /// <summary>Whether earlier Beta or Non-Beta lists exist. They are read-only history once the master is prepared.</summary>
    public bool HasDivisionHistory { get; set; }
    /// <summary>An earlier division revision still open; it must be finished, rejected or deleted before the first master revision.</summary>
    public Guid? OpenDivisionRevisionId { get; set; }
}
