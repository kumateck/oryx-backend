namespace DOMAIN.Entities.Payroll;

/// <summary>A complete set of yearly PAYE bands from a date. It applies until the next one starts.</summary>
public class CreatePayeTaxScheduleRequest
{
    public DateTime EffectiveFrom { get; set; }
    public List<PayeTaxScheduleBandDto> Bands { get; set; } = [];
}

public class PayeTaxScheduleBandDto
{
    /// <summary>The yearly income the band ends at. Empty for the last band.</summary>
    public decimal? UpTo { get; set; }
    public decimal Rate { get; set; }
}

public class PayeTaxScheduleDto : CreatePayeTaxScheduleRequest
{
    /// <summary>True for the schedule in force today.</summary>
    public bool Current { get; set; }
    /// <summary>Why payroll cannot use it, such as a gap between two bands. Empty when it is complete.</summary>
    public string Problem { get; set; }
}
