using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;

namespace DOMAIN.Entities.ProductsSampling;

public class CreateProductSamplingRequest
{
    [Required] public Guid AnalyticalTestRequestId { get; set; }

    [Required] public string ArNumber { get; set; }

    public MeasuredQuantity SampleMeasurement { get; set; }
    [Required] public decimal SampleQuantity { get; set; }

    [Required] public int ContainersSampled { get; set; }

}