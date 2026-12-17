using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Products.Production;

namespace DOMAIN.Entities.ProductionSchedules.Packing;

/// <summary>One immutable yield submission and the outcome of its QA review.</summary>
public sealed class PackingDeviation
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public ProductionScheduleProduct Batch { get; set; }
    public Guid StepId { get; set; }
    public ProductionActivityStep Step { get; set; }
    public Guid DepartmentId { get; set; }
    public string BatchNumber { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public Guid RequestedById { get; set; }
    public DateTime RequestedAt { get; set; }
    public decimal ExpectedYield { get; set; }
    public string RequestJson { get; set; }
    [ConcurrencyCheck] public ApprovalStatus Status { get; set; }
    public Guid? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    [StringLength(1000)] public string Comments { get; set; }
    public Guid? FinalPackingId { get; set; }

    public CreateFinalPacking Submission() => JsonSerializer.Deserialize<CreateFinalPacking>(RequestJson);

    public PackingDeviationDto Detail() => new(Id, BatchNumber, ProductName, PackingStyle, RequestedAt,
        ExpectedYield, Submission(), Status.ToString(), Comments, DecidedAt);
}

public sealed record PackingDeviationDto(Guid Id, string BatchNumber, string ProductName, string PackingStyle,
    DateTime RequestedAt, decimal ExpectedYield, CreateFinalPacking Submission, string Status, string Comments, DateTime? DecidedAt);

public sealed class PackingDeviationDecision
{
    [StringLength(1000)] public string Comments { get; set; }
}
