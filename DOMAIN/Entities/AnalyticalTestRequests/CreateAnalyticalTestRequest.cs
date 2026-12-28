using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;

namespace DOMAIN.Entities.AnalyticalTestRequests;

public class CreateAnalyticalTestRequest
{
    public Guid BatchManufacturingRecordId { get; set; }
    public Guid ProductionScheduleProductId { get; set; }
    public string SampledQuantity { get; set; }
    public MeasuredQuantity SampleMeasurement { get; set; }
    public DateTime ManufacturingDate { get; set; }
    public DateTime ExpiryDate { get; set; }
    public string ReleasedAt { get; set; }
    public DateTime? ReleaseDate { get; set; }
    public TestStage Stage { get; set; }
    public AnalyticalTestStatus Status { get; set; }
    public string Filled { get; set; }
    public MeasuredQuantity FilledMeasurement { get; set; }
    public Guid StateId { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    public int NumberOfContainers { get; set; }
    public DateTime? SampledAt { get; set; }

    [StringLength(100, ErrorMessage = "Issue Number cannot be more than 100")]
    public string IssueNumber { get; set; }
}

public class UpdateAnalyticalTestRequest
{
    public string ArNumber { get; set; }
    public AnalyticalTestStatus Status { get; set; }
    public int NumberOfContainers { get; set; }
    public string SampledQuantity { get; set; }
    public MeasuredQuantity SampleMeasurement { get; set; }
}
