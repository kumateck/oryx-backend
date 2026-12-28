namespace DOMAIN.Entities.Ehs;

public class PrintEhsRequest
{
    /// <summary>Who was hurt, the injuries and the pictures of them. Refused without the injury details permission; left out when it is not asked for.</summary>
    public bool WithInjuryDetails { get; set; }
    /// <summary>For an incident only. Refused without the permission to view its costs; left out when it is not asked for.</summary>
    public bool WithCosts { get; set; }
}

/// <summary>What every printed sheet has. The history of the record already says that it was printed when this is answered.</summary>
public class EhsPrintDto
{
    /// <summary>Injury details are on this sheet, so every page is marked confidential. When not, they and the pictures of injuries are not in this answer.</summary>
    public bool WithInjuryDetails { get; set; }
    /// <summary>This person may not open files, so the sheet names none.</summary>
    public bool FilesLeftOut { get; set; }
    public List<EhsFindingDto> Findings { get; set; } = [];
    /// <summary>All actions of the record. Those that follow from a finding name it.</summary>
    public List<EhsPrintActionDto> Actions { get; set; } = [];
}

public class EhsPrintActionDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public Guid? FindingId { get; set; }
    public EhsActionStatus Status { get; set; }
    public string Responsible { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>Not finished and past its due date when it was printed.</summary>
    public bool Overdue { get; set; }
    public DateTime? DoneAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string ClosedBy { get; set; }
    /// <summary>With those that were sent with a comment. The comments themselves are not printed.</summary>
    public List<EhsReportFileDto> Files { get; set; } = [];
}

/// <summary>An incident or observation on paper.</summary>
public class EhsReportPrintDto : EhsPrintDto
{
    public EhsReportDto Report { get; set; }
    /// <summary>Nothing when costs were not asked for.</summary>
    public EhsIncidentCostsDto Costs { get; set; }
}

public class EhsInspectionPrintDto : EhsPrintDto
{
    public EhsInspectionDto Inspection { get; set; }
}

public class EhsAuditPrintDto : EhsPrintDto
{
    public EhsAuditDto Audit { get; set; }
}
