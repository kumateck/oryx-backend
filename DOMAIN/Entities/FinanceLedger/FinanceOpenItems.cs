using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>Someone a company owes or is owed by. One name can be both a customer and a supplier; the account says which.</summary>
public class FinanceParty
{
    public const string ByHand = "manual:";
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Names the record in daily work, such as "supplier:{id}", so the same one is found again. "manual:{id}" when a person added it.</summary>
    [Required, StringLength(200)] public string Key { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    /// <summary>Days after the document date that a bill or an invoice is due, unless the document says a day.</summary>
    public int PaymentDays { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedById { get; set; }
}

/// <summary>
/// Sets open items of one name against each other, such as a payment against two invoices. What it takes from the debit side
/// equals what it takes from the credit side, so it never changes the account. It never changes itself: undoing it adds
/// another match with the opposite amounts, and an earlier day still shows what was open then.
/// </summary>
public class FinanceMatch
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Set by the client, so sending the same form twice makes one match.</summary>
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>How many lines it was made with. The database refuses a match that has another number of lines.</summary>
    public int LineCount { get; set; }
    public Guid? UndoesMatchId { get; set; }
    public FinanceMatch UndoesMatch { get; set; }
    /// <summary>The fact that named the documents it settles, when no person made the match.</summary>
    public Guid? EventId { get; set; }
    public FinanceEvent Event { get; set; }
    /// <summary>The reversal that closed the entry it reverses. Such a match cannot be undone.</summary>
    public Guid? ReversalId { get; set; }
    public FinanceEntry Reversal { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public List<FinanceMatchLine> Lines { get; set; } = [];
}

public class FinanceMatchLine
{
    public Guid Id { get; set; }
    public Guid MatchId { get; set; }
    public FinanceMatch Match { get; set; }
    public Guid EntryLineId { get; set; }
    public FinanceEntryLine EntryLine { get; set; }
    /// <summary>What it takes from the item in the ledger currency: above zero from a debit, below zero from a credit.</summary>
    public decimal Amount { get; set; }
    /// <summary>The same in the currency of the document.</summary>
    public decimal CurrencyAmount { get; set; }
}
