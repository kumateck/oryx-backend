namespace DOMAIN.Entities.FinanceLedger;

public class FinancePartyDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public int PaymentDays { get; set; }
    public int Version { get; set; }
}

public class CreateFinancePartyRequest { public string Name { get; set; } public int PaymentDays { get; set; } }

public class EditFinancePartyRequest { public string Name { get; set; } public int PaymentDays { get; set; } public int Version { get; set; } }

/// <summary>Whose items: what customers owe, what suppliers and other creditors are owed, or what suppliers owe back.</summary>
public enum FinanceItemArea { Customers, Suppliers, Claims, StaffAdvances, Payroll = 80, StaffLoans = 81 }

/// <summary>What is open on a day, by name and by how late it is. Owed is above zero; money and credits not matched yet are below.</summary>
public class FinanceAgeingDto
{
    public FinanceItemArea Area { get; set; }
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceAgeingRowDto> Rows { get; set; } = [];
    public FinanceAgeingAmountsDto Total { get; set; }
    /// <summary>The proof: for each account, what the items add up to and what the ledger says.</summary>
    public List<FinanceAgeingControlDto> Controls { get; set; } = [];
    public bool Agrees { get; set; }
}

public class FinanceAgeingAmountsDto
{
    public decimal NotDue { get; set; }
    public decimal Days1To30 { get; set; }
    public decimal Days31To60 { get; set; }
    public decimal Days61To90 { get; set; }
    public decimal Over90 { get; set; }
    /// <summary>Payments and credits that are not matched to a document yet. Zero or below.</summary>
    public decimal Unmatched { get; set; }
    public decimal Total { get; set; }
}

/// <summary>One name. The id is empty for items that carry no name.</summary>
public class FinanceAgeingRowDto : FinanceAgeingAmountsDto { public Guid? PartyId { get; set; } public string Name { get; set; } }

public class FinanceAgeingControlDto
{
    public Guid AccountId { get; set; }
    public string Number { get; set; }
    public string Name { get; set; }
    public decimal Items { get; set; }
    public decimal Ledger { get; set; }
}

/// <summary>A bill, an invoice, a claim, a payment or a credit, as it stood on the day asked for.</summary>
public class FinanceOpenItemDto
{
    /// <summary>The entry line.</summary>
    public Guid Id { get; set; }
    public Guid EntryId { get; set; }
    public int EntryNumber { get; set; }
    public Guid AccountId { get; set; }
    public string AccountName { get; set; }
    public Guid? PartyId { get; set; }
    public string Party { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly? DueDate { get; set; }
    /// <summary>Above zero when a bill, invoice or claim is late.</summary>
    public int DaysLate { get; set; }
    public string Document { get; set; }
    public string Description { get; set; }
    public FinanceSide Side { get; set; }
    /// <summary>False for a payment or a credit.</summary>
    public bool IsDocument { get; set; }
    public FinanceOptionDto Currency { get; set; }
    /// <summary>In the currency of the document, then in the ledger currency. Always above zero or, when settled, zero.</summary>
    public decimal CurrencyAmount { get; set; }
    public decimal CurrencyOpen { get; set; }
    public decimal Amount { get; set; }
    public decimal Open { get; set; }
}

/// <summary>One time an item was matched, or a match of it was undone.</summary>
public class FinanceItemMatchDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>What it took from the item, in the currency of the document and the ledger currency. Below zero when it gave it back.</summary>
    public decimal CurrencyAmount { get; set; }
    public decimal Amount { get; set; }
    public bool IsUndo { get; set; }
    public bool IsUndone { get; set; }
    public bool CanUndo { get; set; }
    /// <summary>Made by ORYX from a fact or a reversal, not by a person.</summary>
    public bool Automatic { get; set; }
    public string Reason { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<FinanceMatchedItemDto> With { get; set; } = [];
}

public class FinanceMatchedItemDto { public Guid EntryId { get; set; } public int EntryNumber { get; set; } public string Document { get; set; } public string Description { get; set; } }

public class MatchFinanceItemsRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public List<MatchFinanceItemRequest> Items { get; set; } = [];
    /// <summary>The exchange gain the person saw and accepted, below zero for a loss. Zero when the rates agree.</summary>
    public decimal ExchangeGain { get; set; }
}

/// <summary>How much to take from one item, in the currency of its document.</summary>
public class MatchFinanceItemRequest { public Guid Id { get; set; } public decimal Amount { get; set; } }

/// <summary>What a match would do, before anything is saved.</summary>
public class FinanceMatchPreviewDto
{
    /// <summary>What ORYX would post to exchange differences, in the ledger currency. Below zero is a loss.</summary>
    public decimal ExchangeGain { get; set; }
    /// <summary>The first day the match may carry.</summary>
    public DateOnly EarliestDate { get; set; }
}

public class UndoFinanceMatchRequest { public Guid RequestId { get; set; } public DateOnly Date { get; set; } public string Reason { get; set; } }
