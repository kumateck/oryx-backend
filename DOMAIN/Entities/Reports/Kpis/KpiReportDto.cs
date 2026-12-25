namespace DOMAIN.Entities.Reports.Kpis;

public enum KpiUnit { Percent, Days, Times, Money, Count, Hours, Rate }

/// <summary>Which way is better. Neither means the figure needs judgement, such as payment days to suppliers.</summary>
public enum KpiBetter { Higher, Lower, Neither }

public enum KpiComparison
{
    /// <summary>The same number of months just before.</summary>
    PeriodBefore,
    /// <summary>The same months one year earlier.</summary>
    YearBefore,
}

/// <summary>Whole months, counted back from the last one, so that every report and the hours worked cover the same days.</summary>
public class KpiQuery
{
    public int Year { get; set; }
    /// <summary>The last month, 1 to 12.</summary>
    public int Month { get; set; }
    /// <summary>How many months: 1, 3, 6 or 12.</summary>
    public int Months { get; set; } = 12;
    public KpiComparison Comparison { get; set; }
}

public class EhsKpiQuery : KpiQuery
{
    /// <summary>One site, or nothing for all of them.</summary>
    public Guid? SiteId { get; set; }
}

public class GlobalKpiQuery : KpiQuery
{
    /// <summary>The finance company whose figures are shown, or nothing to leave finance out.</summary>
    public Guid? CompanyId { get; set; }
}

/// <summary>A set of KPIs for one period beside an earlier one. No targets are in it: the company has not agreed any.</summary>
public class KpiReportDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public DateOnly CompareFrom { get; set; }
    public DateOnly CompareTo { get; set; }
    public DateTime GeneratedAt { get; set; }
    /// <summary>The company or the site the figures are about.</summary>
    public string Scope { get; set; }
    /// <summary>The currency of every amount, when there are amounts.</summary>
    public string Currency { get; set; }
    /// <summary>What a reader must know before trusting the figures.</summary>
    public List<string> Warnings { get; set; } = [];
    public List<KpiGroupDto> Groups { get; set; } = [];
    /// <summary>KPIs the standards ask for that ORYX holds no records for.</summary>
    public List<KpiGapDto> Gaps { get; set; } = [];
}

public class KpiGroupDto
{
    public string Name { get; set; }
    /// <summary>Why the whole group is empty, such as a missing permission.</summary>
    public string Missing { get; set; }
    public List<KpiDto> Kpis { get; set; } = [];
}

public class KpiDto
{
    public string Code { get; set; }
    public string Name { get; set; }
    public KpiUnit Unit { get; set; }
    public KpiBetter Better { get; set; }
    /// <summary>Empty when it cannot be worked out. It is never shown as zero then.</summary>
    public decimal? Value { get; set; }
    public decimal? Previous { get; set; }
    /// <summary>What the value was worked out from, so that it can be checked.</summary>
    public string TopLabel { get; set; }
    public decimal? Top { get; set; }
    public string BottomLabel { get; set; }
    public decimal? Bottom { get; set; }
    public string Formula { get; set; }
    /// <summary>The standard or common practice the definition follows.</summary>
    public string Standard { get; set; }
    /// <summary>Why there is no value.</summary>
    public string Missing { get; set; }
    /// <summary>What was left out or still open.</summary>
    public string Note { get; set; }
}

public class KpiGapDto
{
    public string Name { get; set; }
    public string Standard { get; set; }
    /// <summary>What would have to be recorded first.</summary>
    public string Needs { get; set; }
}

/// <summary>What the KPI reports can be asked for.</summary>
public class KpiChoicesDto
{
    /// <summary>The finance companies this person is a member of. Empty when the ledger is off or they may not see financial KPIs.</summary>
    public List<KpiChoiceDto> Companies { get; set; } = [];
    public List<KpiChoiceDto> Sites { get; set; } = [];
}

public class KpiChoiceDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}
