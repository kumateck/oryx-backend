using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;

namespace DOMAIN.Entities.Ehs;

public enum EhsListKind
{
    IncidentType = 0,
    ObservationType = 1,
    /// <summary>In order, the least serious first.</summary>
    Severity = 2,
    InjuryType = 3,
    FindingType = 4,
    CauseType = 5,
    EffectType = 6,
    RegulationType = 7,
    /// <summary>Who makes a regulation or issues a licence. It may be empty.</summary>
    GoverningBody = 8,
    CostType = 9
}

/// <summary>A choice in one of the EHS lists. One that is used can be switched off, not deleted.</summary>
public class EhsListItem : BaseEntity
{
    public EhsListKind Kind { get; set; }
    [StringLength(100)] public string Name { get; set; }
    /// <summary>The name in capitals, so the same name cannot be added twice.</summary>
    [StringLength(100)] public string NameKey { get; set; }
    public int Order { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>The company's EHS rules. There is one row; without it these starting values count.</summary>
public class EhsRules : BaseEntity
{
    /// <summary>The one row always has this ID, so two people saving first cannot make two.</summary>
    public static readonly Guid OnlyId = new("6b1f0f0e-5a5c-4a0c-9d3f-0e4c5e485301");

    /// <summary>The EHS team checks a finished action before it is closed.</summary>
    public bool ActionsAreChecked { get; set; } = true;
    public bool RootCauseNeeded { get; set; } = true;
    public int RemindDaysBefore { get; set; } = 3;
    /// <summary>Days between reminders of overdue work.</summary>
    public int RepeatOverdueDays { get; set; } = 7;
    public bool TellManagerWhenOverdue { get; set; } = true;
    /// <summary>Nobody who audits is made responsible for an action from that audit.</summary>
    public bool AuditorsNotResponsible { get; set; } = true;
    /// <summary>Days before a licence ends to warn.</summary>
    public int WarnLicenceDaysBefore { get; set; } = 90;
    /// <summary>Days before the next check of a regulation to remind.</summary>
    public int RemindCheckDaysBefore { get; set; } = 14;
    /// <summary>The hours injury rates are given for: 1,000,000 as the ILO does, or 200,000 as OSHA does.</summary>
    public int InjuryRateHours { get; set; } = 1_000_000;
    public int Version { get; set; }
}

public class EhsListItemDto
{
    public Guid Id { get; set; }
    public EhsListKind Kind { get; set; }
    public string Name { get; set; }
    public int Order { get; set; }
    public bool Active { get; set; }
    /// <summary>A record uses it, so it can only be switched off.</summary>
    public bool Used { get; set; }
}

public class CreateEhsListItemRequest
{
    public EhsListKind Kind { get; set; }
    public string Name { get; set; }
}

public class UpdateEhsListItemRequest
{
    public string Name { get; set; }
    /// <summary>The place in the list, from 1.</summary>
    public int Order { get; set; }
    public bool Active { get; set; }
}

public class EhsRulesDto
{
    public bool ActionsAreChecked { get; set; }
    public bool RootCauseNeeded { get; set; }
    public int RemindDaysBefore { get; set; }
    public int RepeatOverdueDays { get; set; }
    public bool TellManagerWhenOverdue { get; set; }
    /// <summary>The lead auditor and the team cannot be responsible for an action from their own audit. Left out when saving, it stays as it is.</summary>
    public bool? AuditorsNotResponsible { get; set; }
    /// <summary>Days before a licence ends to warn. Left out when saving, it stays as it is.</summary>
    public int? WarnLicenceDaysBefore { get; set; }
    /// <summary>Days before the next check of a regulation to remind. Left out when saving, it stays as it is.</summary>
    public int? RemindCheckDaysBefore { get; set; }
    /// <summary>The hours injury rates are given for, 1,000,000 or 200,000. Left out when saving, it stays as it is.</summary>
    public int? InjuryRateHours { get; set; }
    /// <summary>Send back the number you read, so a change by somebody else in between is noticed.</summary>
    public int Version { get; set; }
}
