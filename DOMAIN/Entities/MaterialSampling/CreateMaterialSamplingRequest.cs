using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;

namespace DOMAIN.Entities.MaterialSampling;

public class CreateMaterialSamplingRequest
{
    [Required] public Guid GrnId { get; set; }

    [Required] public string ArNumber { get; set; }
    public Guid MaterialBatchId { get; set; }

    public MeasuredQuantity SampleMeasurement { get; set; }
    [Required] public decimal SampleQuantity { get; set; }
}