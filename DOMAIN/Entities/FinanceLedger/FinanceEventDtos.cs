namespace DOMAIN.Entities.FinanceLedger;

public class FinanceEventDto
{
    public Guid Id { get; set; }
    public FinanceEventType Type { get; set; }
    public DateOnly Date { get; set; }
    public string Reference { get; set; }
    public string Description { get; set; }
    public FinanceEventStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public string WaitReason { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DismissedBy { get; set; }
    public string DismissReason { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
}

public class FinancePostingRuleDto
{
    /// <summary>The company lets the person who prepared it approve it too.</summary>
    public bool OwnMayApprove { get; set; }
    public Guid Id { get; set; }
    public FinanceEventType Type { get; set; }
    public int Version { get; set; }
    public DateOnly FromDate { get; set; }
    public List<FinancePostingRuleLine> Lines { get; set; } = [];
    public FinanceAccountRole? DifferenceRole { get; set; }
    public string Pack { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinancePostingRuleRequest
{
    public FinanceEventType Type { get; set; }
    public DateOnly FromDate { get; set; }
    public List<FinancePostingRuleLine> Lines { get; set; } = [];
    public FinanceAccountRole? DifferenceRole { get; set; }
}

/// <summary>A kind of fact and the names of the amounts it can carry.</summary>
public class FinanceEventTypeDto { public FinanceEventType Type { get; set; } public List<string> Amounts { get; set; } = []; }

public class FinancePackRuleDto
{
    public FinanceEventType Type { get; set; }
    public FinanceAccountRole? Difference { get; set; }
    public List<FinancePostingRuleLine> Lines { get; set; } = [];
}

public class LoadFinanceSampleRequest
{
    /// <summary>The second currency of the sample story. It must differ from the ledger currency.</summary>
    public Guid OtherCurrencyId { get; set; }
}

/// <summary>The rule and fact behind an entry ORYX wrote by itself.</summary>
public class FinanceEntrySourceDto
{
    public FinanceEventType Type { get; set; }
    public string Reference { get; set; }
    public int RuleVersion { get; set; }
}
