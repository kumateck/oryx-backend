namespace DOMAIN.Entities.FinanceLedger;

public class FinanceOptionDto { public Guid Id { get; set; } public string Name { get; set; } public string Symbol { get; set; } }

public class FinanceCompanyDto
{
    public Guid Id { get; set; }
    public string LegalName { get; set; }
    public FinanceCompanyKind Kind { get; set; }
    public FinanceOptionDto LedgerCurrency { get; set; }
    public int LedgerDecimals { get; set; }
    public int RateMaxAgeDays { get; set; }
    public DateOnly FirstDate { get; set; }
    public DateOnly LastDate { get; set; }
    public List<FinancePeriodDto> Periods { get; set; } = [];
}

public class FinancePeriodDto
{
    public Guid Id { get; set; }
    public int Year { get; set; }
    public int Number { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FinancePeriodStatus Status { get; set; }
}

public class CreateFinanceCompanyRequest
{
    public string LegalName { get; set; }
    public Guid LedgerCurrencyId { get; set; }
    public FinanceCompanyKind Kind { get; set; }
    /// <summary>First day of the first financial year. Twelve monthly periods are made from it.</summary>
    public DateOnly YearStart { get; set; }
}

public class FinanceMemberDto { public Guid UserId { get; set; } public string Name { get; set; } public bool IsMember { get; set; } }

public class SetFinanceMembersRequest { public List<Guid> UserIds { get; set; } = []; }

public class FinanceAccountDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    public FinanceAccountRole? Role { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class CreateFinanceAccountRequest
{
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
}

public class EditFinanceAccountRequest { public string Name { get; set; } public int Version { get; set; } }

public class SetFinanceAccountRoleRequest { public FinanceAccountRole? Role { get; set; } public int Version { get; set; } }

public class CloseFinanceAccountRequest { public int Version { get; set; } }

public class FinanceRateDto
{
    public Guid Id { get; set; }
    public FinanceOptionDto BaseCurrency { get; set; }
    public FinanceOptionDto QuoteCurrency { get; set; }
    public decimal Rate { get; set; }
    public DateOnly Date { get; set; }
    public string Source { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class CreateFinanceRateRequest
{
    public Guid BaseCurrencyId { get; set; }
    public Guid QuoteCurrencyId { get; set; }
    public decimal Rate { get; set; }
    public DateOnly Date { get; set; }
    public string Source { get; set; }
}

public class FinanceDecisionRequest { public string Reason { get; set; } }

public class FinanceEntrySummaryDto
{
    public Guid Id { get; set; }
    public int? Number { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public FinanceEntryStatus Status { get; set; }
    public decimal Total { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class FinanceEntryDto : FinanceEntrySummaryDto
{
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    public FinanceEntryLinkDto Reverses { get; set; }
    /// <summary>The reversal of this entry that is posted or waiting, if there is one.</summary>
    public FinanceEntryLinkDto ReversedBy { get; set; }
    public List<FinanceEntryLineDto> Lines { get; set; } = [];
}

public class FinanceEntryLinkDto { public Guid Id { get; set; } public int? Number { get; set; } public FinanceEntryStatus Status { get; set; } }

public class FinanceEntryLineDto
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public string AccountNumber { get; set; }
    public string AccountName { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal CurrencyAmount { get; set; }
    public decimal? Rate { get; set; }
    public DateOnly? RateDate { get; set; }
    public string Note { get; set; }
}

public class CreateFinanceEntryRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public List<CreateFinanceEntryLineRequest> Lines { get; set; } = [];
}

public class CreateFinanceEntryLineRequest
{
    public Guid AccountId { get; set; }
    public FinanceSide Side { get; set; }
    public Guid CurrencyId { get; set; }
    public decimal Amount { get; set; }
    public string Note { get; set; }
}

public enum FinanceSide { Debit, Credit }

public class ReverseFinanceEntryRequest { public Guid RequestId { get; set; } public DateOnly Date { get; set; } public string Reason { get; set; } }

public class FinanceTrialBalanceDto
{
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceTrialBalanceLineDto> Lines { get; set; } = [];
    public decimal TotalDebit { get; set; }
    public decimal TotalCredit { get; set; }
}

public class FinanceTrialBalanceLineDto
{
    public Guid AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public FinanceAccountType Type { get; set; }
    /// <summary>The closing balance, on the side it falls.</summary>
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}
