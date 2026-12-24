namespace DOMAIN.Entities.FinanceLedger;

public class AskFinancePaymentSettingsRequest : IFinancePaymentChoices
{
    public int NewBankDetailDays { get; set; } = 3;
    public int NewBankDetailWarningDays { get; set; } = 30;
    public int RateDifferencePercent { get; set; } = 20;
    public int MatchDaysBefore { get; set; } = 120;
    public int MatchDaysAfter { get; set; } = 7;
    public int ForecastWeeks { get; set; } = 13;
    public int ReconciledWithinDays { get; set; } = 45;
    public bool ReceiptsNeedApproval { get; set; }
    public bool TransfersNeedApproval { get; set; }
    public bool ApproverMayConfirm { get; set; } = true;
}

/// <summary>One set of choices.</summary>
public class FinancePaymentChoicesDto : IFinancePaymentChoices
{
    public int NewBankDetailDays { get; set; }
    public int NewBankDetailWarningDays { get; set; }
    public int RateDifferencePercent { get; set; }
    public int MatchDaysBefore { get; set; }
    public int MatchDaysAfter { get; set; }
    public int ForecastWeeks { get; set; }
    public int ReconciledWithinDays { get; set; }
    public bool ReceiptsNeedApproval { get; set; }
    public bool TransfersNeedApproval { get; set; }
    public bool ApproverMayConfirm { get; set; }
}

/// <summary>What counts now. Without an approved version these are the defaults.</summary>
public class FinancePaymentSettingsDto : FinancePaymentChoicesDto
{
    /// <summary>The newest 50 versions, newest first.</summary>
    public List<FinancePaymentSettingsVersionDto> Versions { get; set; } = [];
}

/// <summary>Who asked for a version of a setting, who decided, and whether it counts now.</summary>
public abstract class FinanceSetupVersionDto
{
    public Guid Id { get; set; }
    public FinanceDecision Status { get; set; }
    public bool IsInUse { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}

public class FinancePaymentSettingsVersionDto : FinanceSetupVersionDto, IFinancePaymentChoices
{
    public int NewBankDetailDays { get; set; }
    public int NewBankDetailWarningDays { get; set; }
    public int RateDifferencePercent { get; set; }
    public int MatchDaysBefore { get; set; }
    public int MatchDaysAfter { get; set; }
    public int ForecastWeeks { get; set; }
    public int ReconciledWithinDays { get; set; }
    public bool ReceiptsNeedApproval { get; set; }
    public bool TransfersNeedApproval { get; set; }
    public bool ApproverMayConfirm { get; set; }
    /// <summary>What counted until it was decided, or what counts now while it waits.</summary>
    public FinancePaymentChoicesDto Before { get; set; }
}

/// <summary>For CSV give the columns, the separator, the form of dates and whether the first line holds the headings; for ISO 20022 the version of the message.</summary>
public class AskFinancePaymentFileSetupRequest
{
    public FinancePaymentFileFormat Format { get; set; }
    public List<FinancePaymentFileColumn> Columns { get; set; } = [];
    public string Separator { get; set; }
    public string DateFormat { get; set; }
    public bool HasHeadings { get; set; } = true;
    public string MessageVersion { get; set; }
}

public class FinancePaymentFileSetupDto : FinanceSetupVersionDto
{
    public FinancePaymentFileFormat Format { get; set; }
    public List<FinancePaymentFileColumn> Columns { get; set; } = [];
    public string Separator { get; set; }
    public string DateFormat { get; set; }
    public bool HasHeadings { get; set; }
    public string MessageVersion { get; set; }
    /// <summary>The start of a file with an invented payment, as the bank would get it.</summary>
    public string Example { get; set; }
}

/// <summary>What was recorded. When it waits, another person must approve it before it is posted.</summary>
public class FinanceMoneyRecordedDto { public Guid Id { get; set; } public bool Waits { get; set; } }

/// <summary>A receipt or a transfer that waits for a second person, or that was decided.</summary>
public class FinanceMoneyRequestDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public string Party { get; set; }
    public string BankAccount { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Amount { get; set; }
    /// <summary>For a transfer: where it goes and what arrives there.</summary>
    public string ToBankAccount { get; set; }
    public FinanceOptionDto ToCurrency { get; set; }
    public decimal? ReceivedAmount { get; set; }
    public string Reference { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}
