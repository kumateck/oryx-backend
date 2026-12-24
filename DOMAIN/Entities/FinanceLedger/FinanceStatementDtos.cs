namespace DOMAIN.Entities.FinanceLedger;

public enum FinanceStatementKind { TrialBalance, ProfitAndLoss, BalanceSheet }

/// <summary>A profit and loss or a balance sheet, as rows from top to bottom.</summary>
public class FinanceStatementDto
{
    public FinanceStatementKind Kind { get; set; }
    /// <summary>The first day, for a profit and loss only.</summary>
    public DateOnly? From { get; set; }
    public DateOnly To { get; set; }
    public DateOnly? CompareFrom { get; set; }
    public DateOnly? CompareTo { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceStatementRowDto> Rows { get; set; } = [];
    /// <summary>How many accounts shown have no place in the statements yet.</summary>
    public int UngroupedAccounts { get; set; }
}

public enum FinanceStatementRowKind { Heading, Account, Calculated, Total }

public class FinanceStatementRowDto
{
    public FinanceStatementRowKind Kind { get; set; }
    public string Label { get; set; }
    /// <summary>Set on an account row only, with the number.</summary>
    public Guid? AccountId { get; set; }
    public string Number { get; set; }
    /// <summary>Empty on a heading. In a profit and loss, income is above zero and cost below, so every total is a plain sum.</summary>
    public decimal? Amount { get; set; }
    /// <summary>The same figure for the comparison dates, when they were asked for.</summary>
    public decimal? Comparison { get; set; }
}

/// <summary>What a person takes out of ORYX, with the words every copy must carry.</summary>
public class FinanceStatementExportDto
{
    public string Company { get; set; }
    public string Notice { get; set; }
    public DateTime ExportedAt { get; set; }
    public string ExportedBy { get; set; }
    /// <summary>Set for a profit and loss or a balance sheet.</summary>
    public FinanceStatementDto Statement { get; set; }
    /// <summary>Set for a trial balance.</summary>
    public FinanceTrialBalanceDto TrialBalance { get; set; }
}

/// <summary>What happened on one account between two days, oldest first. Balances are debit less credit.</summary>
public class FinanceAccountMovementsDto
{
    public FinanceAccountDto Account { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Opening { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public decimal Closing { get; set; }
    /// <summary>One page of the lines, with the page fields every ORYX list has.</summary>
    public List<FinanceAccountMovementDto> Data { get; set; } = [];
    public int PageIndex { get; set; }
    public int PageCount { get; set; }
    public int TotalRecordCount { get; set; }
}

public class FinanceAccountMovementDto
{
    /// <summary>The entry line.</summary>
    public Guid Id { get; set; }
    public Guid EntryId { get; set; }
    public int EntryNumber { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public string Note { get; set; }
    /// <summary>The kind and number of the fact behind the entry, when ORYX wrote it.</summary>
    public FinanceEventType? SourceType { get; set; }
    public string SourceReference { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public decimal Balance { get; set; }
}
