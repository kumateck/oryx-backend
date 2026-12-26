using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Users;
using SHARED;

namespace DOMAIN.Entities.Products;

/// <summary>
/// The stages of a product that must be tested before QA may release a batch. Each change adds a row and none is altered;
/// the highest number is in force. A product with no row needs the finished stage tested. Whether the finished stage also
/// needs microbial analysis is read from the product's verified microbial requirement, never kept here a second time.
/// </summary>
public sealed class ProductReleaseTestRevision
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; }
    public int Number { get; set; }
    public bool Intermediate { get; set; }
    public bool Bulk { get; set; }
    public bool Finished { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public Guid ChangedById { get; set; }
    public User ChangedBy { get; set; }
    public DateTime ChangedAt { get; set; }
}

public sealed class UpdateProductReleaseTestsRequest
{
    public bool Intermediate { get; set; }
    public bool Bulk { get; set; }
    public bool Finished { get; set; }
    [Required, StringLength(500, MinimumLength = 3)] public string Reason { get; set; }
    /// <summary>The number of the list the person had open; 0 when the product still used the standard list.</summary>
    [Range(0, int.MaxValue)] public int SeenNumber { get; set; }
}

public enum ReleaseTestGapKind
{
    /// <summary>The product has no single verified analytical raw data for this stage, so its test cannot be requested.</summary>
    AnalyticalRawData = 0,
    /// <summary>No critical step of the procedure asks for this stage's test, so a batch would reach the end without it.</summary>
    ProcedureStep = 1
}

public sealed class ReleaseTestGapDto
{
    public TestStage Stage { get; set; }
    public ReleaseTestGapKind Kind { get; set; }
    /// <summary>Set when raw data is missing.</summary>
    public AnalysisType? AnalysisType { get; set; }
}

public sealed class ProductReleaseTestRevisionDto
{
    public int Number { get; set; }
    public bool Intermediate { get; set; }
    public bool Bulk { get; set; }
    public bool Finished { get; set; }
    public string Reason { get; set; }
    public CollectionItemDto ChangedBy { get; set; }
    public DateTime ChangedAt { get; set; }
}

public sealed class ProductReleaseTestsDto
{
    /// <summary>0 while the product uses the standard list: the finished stage.</summary>
    public int Number { get; set; }
    public bool Intermediate { get; set; }
    public bool Bulk { get; set; }
    public bool Finished { get; set; }
    /// <summary>The product's verified microbial requirement for the finished stage.</summary>
    public bool FinishedMicrobialRequired { get; set; }
    public List<ReleaseTestGapDto> Gaps { get; set; } = [];
    /// <summary>Newest first.</summary>
    public List<ProductReleaseTestRevisionDto> History { get; set; } = [];
}
