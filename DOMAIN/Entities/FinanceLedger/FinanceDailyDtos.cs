using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>One area of daily work and whether this company's books hear about it.</summary>
public class FinanceDailyAreaDto
{
    public FinanceDailyArea Area { get; set; }
    public bool On { get; set; }
    public DateOnly? FromDate { get; set; }
    public DateTime? SwitchedOnAt { get; set; }
    public string SwitchedOnBy { get; set; }
    /// <summary>Another company's books hear about it, so this one cannot.</summary>
    public string UsedBy { get; set; }
    public int Waiting { get; set; }
    public int NeedsPerson { get; set; }
}

public class SwitchFinanceDailyAreaRequest
{
    public bool On { get; set; }
    /// <summary>The first day, today or later. Used when switching on.</summary>
    public DateOnly? FromDate { get; set; }
    /// <summary>Needed when switching off.</summary>
    [StringLength(500)] public string Reason { get; set; }
}

public class FinanceDailyFactDto
{
    public Guid Id { get; set; }
    public FinanceDailyArea Area { get; set; }
    public FinanceDailyKind Kind { get; set; }
    public Guid SourceId { get; set; }
    public DateOnly Date { get; set; }
    public string Reference { get; set; }
    public FinanceDailyStatus Status { get; set; }
    public string Reason { get; set; }
    public bool AddedLate { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; }
    public string SettledBy { get; set; }
    public DateTime? SettledAt { get; set; }
    public List<FinanceDailyLedgerFactDto> Facts { get; set; } = [];
}

/// <summary>What a daily fact became in the ledger.</summary>
public class FinanceDailyLedgerFactDto
{
    public Guid Id { get; set; }
    public FinanceEventType Type { get; set; }
    public string Description { get; set; }
    public FinanceEventStatus Status { get; set; }
    public string WaitReason { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
}

public enum FinanceDailySettlement
{
    /// <summary>Read it again now.</summary>
    TryAgain,
    /// <summary>It needs no entry, or was entered by hand.</summary>
    Close,
    /// <summary>Goods that did not reach the customer are lost.</summary>
    WriteOff,
}

public class SettleFinanceDailyFactRequest
{
    public FinanceDailySettlement Settlement { get; set; }
    [StringLength(500)] public string Reason { get; set; }
}

/// <summary>An approved payment that finance has not confirmed yet.</summary>
public class FinanceDailyPaymentDto
{
    public Guid FactId { get; set; }
    public string Reference { get; set; }
    public string PaidTo { get; set; }
    public string For { get; set; }
    /// <summary>A customer paid the company.</summary>
    public bool Received { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; }
    public DateOnly PaymentDate { get; set; }
    public string RecordedBy { get; set; }
    public Guid RecordedById { get; set; }
}

public class ConfirmFinancePaymentRequest
{
    /// <summary>The day the money moved on the bank account.</summary>
    public DateOnly PaidOn { get; set; }
}

public class FinanceBatchHoursDto
{
    public Guid Id { get; set; }
    public Guid ProductionId { get; set; }
    public string BatchNumber { get; set; }
    public string Product { get; set; }
    public FinanceProductionCost Kind { get; set; }
    public string WorkCentre { get; set; }
    public decimal Hours { get; set; }
    public DateOnly Date { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceBatchHoursRequest
{
    public Guid ProductionId { get; set; }
    public FinanceProductionCost Kind { get; set; }
    [Required, StringLength(100)] public string WorkCentre { get; set; }
    public decimal Hours { get; set; }
    public DateOnly Date { get; set; }
}

/// <summary>A production batch the books know, to choose for hours.</summary>
public class FinanceProductionBatchDto
{
    public Guid ProductionId { get; set; }
    public string BatchNumber { get; set; }
    public string Product { get; set; }
}

public class FinanceDailyCheckDto
{
    public Guid Id { get; set; }
    public DateTime RanAt { get; set; }
    /// <summary>Empty when ORYX ran it at night.</summary>
    public string RanBy { get; set; }
    public int Compared { get; set; }
    public List<FinanceDailyFinding> Findings { get; set; } = [];
}
