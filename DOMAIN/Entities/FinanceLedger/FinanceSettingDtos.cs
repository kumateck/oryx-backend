namespace DOMAIN.Entities.FinanceLedger;

public class FinanceSettingsDto
{
    public List<FinanceSettingDto> Settings { get; set; } = [];
    public List<FinanceOwnCloseTaskDto> CloseTasks { get; set; } = [];
    /// <summary>The people with access to the company, to choose who signs a task.</summary>
    public List<FinanceSettingPersonDto> People { get; set; } = [];
    /// <summary>Newest first, the waiting ones included.</summary>
    public List<FinanceSettingChangeDto> Changes { get; set; } = [];
}

public class FinanceSettingPersonDto { public Guid Id { get; set; } public string Name { get; set; } }

public class FinanceSettingDto
{
    public string Key { get; set; }
    public string Group { get; set; }
    public string Name { get; set; }
    public string Explanation { get; set; }
    public FinanceSettingKind Kind { get; set; }
    public string Value { get; set; }
    public string Default { get; set; }
    public List<FinanceSettingChoiceDto> Choices { get; set; } = [];
    public int? Lowest { get; set; }
    public int? Highest { get; set; }
    public string Unit { get; set; }
    /// <summary>A change of it waits for another person.</summary>
    public bool ChangeWaits { get; set; }
}

public class FinanceSettingChoiceDto { public string Value { get; set; } public string Name { get; set; } }

public class FinanceOwnCloseTaskDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Detail { get; set; }
    public Guid? SignerId { get; set; }
    public string Signer { get; set; }
    public bool ChangeWaits { get; set; }
}

public class FinanceSettingChangeDto
{
    public Guid Id { get; set; }
    public string Key { get; set; }
    public string Name { get; set; }
    /// <summary>In words a person can read.</summary>
    public string OldValue { get; set; }
    public string Value { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}

public class ChangeFinanceSettingRequest { public string Key { get; set; } public string Value { get; set; } public string Reason { get; set; } }

public class ChangeFinanceCloseTaskRequest
{
    /// <summary>Empty for a new task.</summary>
    public Guid? Id { get; set; }
    public string Name { get; set; }
    public string Detail { get; set; }
    public Guid? SignerId { get; set; }
    /// <summary>False takes it off the list of every month that is still open.</summary>
    public bool InUse { get; set; } = true;
    public string Reason { get; set; }
}
