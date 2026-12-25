namespace DOMAIN.Entities.Ehs;

/// <summary>How the open work stands, counted over the records this person may see.</summary>
public class EhsOverviewDto
{
    public List<EhsOverviewKindDto> Kinds { get; set; } = [];
    /// <summary>The open inspections, or nothing when this person may see none.</summary>
    public EhsOverviewInspectionsDto Inspections { get; set; }
    /// <summary>Actions on open records that are not closed or cancelled.</summary>
    public int OpenActions { get; set; }
    /// <summary>Those of them that are not done and past their due date.</summary>
    public int OverdueActions { get; set; }
    /// <summary>Done, and waiting for somebody to check them.</summary>
    public int ActionsToCheck { get; set; }
}

/// <summary>The open records of one kind. Only the kinds this person may see are sent.</summary>
public class EhsOverviewKindDto
{
    public EhsReportKind Kind { get; set; }
    public int Reported { get; set; }
    public int InProgress { get; set; }
    public int AwaitingClosure { get; set; }
}

public class EhsOverviewInspectionsDto
{
    /// <summary>The inspector has not submitted them.</summary>
    public int ToDo { get; set; }
    /// <summary>Those of them past their due date.</summary>
    public int Overdue { get; set; }
    /// <summary>Submitted, so the EHS team works on what follows.</summary>
    public int Submitted { get; set; }
    public int AwaitingClosure { get; set; }
}

public class EhsOverviewQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public EhsReportKind? Kind { get; set; }
    /// <summary>Reported, in progress or awaiting closure. Finished records are not in the overview.</summary>
    public EhsReportStatus? Status { get; set; }
    /// <summary>Only records with an overdue action.</summary>
    public bool Overdue { get; set; }
}

public class EhsOverviewLineDto
{
    public Guid Id { get; set; }
    public EhsReportKind Kind { get; set; }
    public string Number { get; set; }
    public string Title { get; set; }
    public string Site { get; set; }
    public DateTime HappenedAt { get; set; }
    public EhsReportStatus Status { get; set; }
    public bool StillDangerous { get; set; }
    /// <summary>Actions that are not closed or cancelled.</summary>
    public int OpenActions { get; set; }
    public int ClosedActions { get; set; }
    public int OverdueActions { get; set; }
}
