using APP.Utils;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>A posted ledger line of a bank account, in the currency of the bank account. Above zero when money came in.</summary>
internal sealed class FinanceBankBookLine
{
    public Guid Id { get; init; }
    public Guid EntryId { get; init; }
    public int Number { get; init; }
    public DateOnly Date { get; init; }
    public string Description { get; init; }
    public string Reference { get; init; }
    public string PartyName { get; init; }
    public decimal Amount { get; init; }
    public decimal Value { get; init; }
}

/// <summary>What the ledger says about one bank account, and the only code that writes matches with the bank. Writers hold the company's lock.</summary>
internal static class FinanceBankBooks
{
    /// <summary>
    /// When the bank account is kept in the ledger currency, a line counts at its ledger amount, whatever currency was paid. In another
    /// currency only lines in that currency are money of the account; any other line, such as a revaluation, changes its value alone.
    /// </summary>
    public static IQueryable<FinanceBankBookLine> Lines(ApplicationDbContext db, FinanceCompanyBankAccount bank, Guid ledgerCurrency)
    {
        var (account, currency, same) = (bank.LedgerAccountId, bank.CurrencyId, bank.CurrencyId == ledgerCurrency);
        return db.FinanceEntryLines.AsNoTracking().Where(line => line.AccountId == account && line.Entry.Status == FinanceEntryStatus.Posted).Select(line => new FinanceBankBookLine
        {
            Id = line.Id, EntryId = line.EntryId, Number = line.Entry.Number!.Value, Date = line.Entry.Date, Description = line.Entry.Reason, Reference = line.Entry.Event == null ? null : line.Entry.Event.Reference,
            PartyName = line.Entry.Event == null ? null : line.Entry.Event.PartyName, Value = line.Debit - line.Credit,
            Amount = same ? line.Debit - line.Credit : line.CurrencyId != currency ? 0 : line.Debit > 0 ? line.CurrencyAmount : -line.CurrencyAmount,
        });
    }

    public static Task<Guid> LedgerCurrency(ApplicationDbContext db, Guid companyId) => db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerCurrencyId).SingleAsync();

    /// <summary>Says that bank lines and ledger lines are the same money. The two sides must be equal and none may be in another match.</summary>
    public static async Task<Result<Guid>> Match(ApplicationDbContext db, FinanceCompanyBankAccount bank, IReadOnlyCollection<Guid> statementLines, IReadOnlyCollection<Guid> entryLines,
        FinanceBankMatchKind kind, string why, Guid requestId, Guid actor)
    {
        if (statementLines.Count + entryLines.Count is < 2 or > 500 || statementLines.Distinct().Count() != statementLines.Count || entryLines.Distinct().Count() != entryLines.Count)
            return Error.Validation("FinanceLedger.BankMatch", "Choose from 2 to 500 different lines.");
        var ofBank = await db.FinanceBankStatementLines.AsNoTracking().Where(item => item.BankAccountId == bank.Id && statementLines.Contains(item.Id)).Select(item => new { item.Id, item.Amount }).ToListAsync();
        var ofBooks = await Lines(db, bank, await LedgerCurrency(db, bank.CompanyId)).Where(item => entryLines.Contains(item.Id)).ToListAsync();
        if (ofBank.Count != statementLines.Count || ofBooks.Count != entryLines.Count) return Error.NotFound("FinanceLedger.BankLine", "A line was not found on this bank account.");
        if (ofBooks.Any(item => item.Amount == 0)) return Error.Validation("FinanceLedger.BankMatch", "A line that only changes the value of the account is not money of the bank, so it is not matched.");
        if (await db.FinanceBankMatchLines.AnyAsync(item => item.IsLive && (item.StatementLineId != null && statementLines.Contains(item.StatementLineId.Value) || item.EntryLineId != null && entryLines.Contains(item.EntryLineId.Value))))
            return Error.Conflict("FinanceLedger.BankMatched", "One of these lines is already matched. Refresh and try again.");
        if (ofBank.Sum(item => item.Amount) - ofBooks.Sum(item => item.Amount) is not 0 and var difference)
            return Error.Validation("FinanceLedger.BankMatchAmount", $"The two sides differ by {Math.Abs(difference):#,##0.00########}. Choose lines that add up to the same amount.");
        var match = new FinanceBankMatch
        {
            Id = Guid.NewGuid(), CompanyId = bank.CompanyId, BankAccountId = bank.Id, RequestId = requestId, Kind = kind, Why = why?.Length > 200 ? why[..200] : why,
            LineCount = ofBank.Count + ofBooks.Count, CreatedAt = DateTime.UtcNow, CreatedById = actor,
        };
        match.Lines = [.. ofBank.Select(item => new FinanceBankMatchLine { Id = Guid.NewGuid(), CompanyId = bank.CompanyId, StatementLineId = item.Id, Amount = item.Amount }),
            .. ofBooks.Select(item => new FinanceBankMatchLine { Id = Guid.NewGuid(), CompanyId = bank.CompanyId, EntryLineId = item.Id, Amount = item.Amount })];
        db.FinanceBankMatches.Add(match);
        await db.SaveChangesAsync();
        return match.Id;
    }

    /// <summary>Matches a bank line with what was just posted for it.</summary>
    public static async Task<Error> MatchPosted(ApplicationDbContext db, FinanceCompanyBankAccount bank, Guid statementLine, IReadOnlyCollection<Guid> facts, Guid actor)
    {
        var lines = await db.FinanceEntryLines.Where(item => item.Entry.EventId != null && facts.Contains(item.Entry.EventId.Value) && item.AccountId == bank.LedgerAccountId).Select(item => item.Id).ToListAsync();
        var made = await Match(db, bank, [statementLine], lines, FinanceBankMatchKind.WithEntry, "Posted from this line of the bank", Guid.NewGuid(), actor);
        return made.IsFailure ? made.Error : null;
    }

    /// <summary>A line of the bank that has no match yet, or why it cannot be used.</summary>
    public static async Task<Result<FinanceBankStatementLine>> FreeLine(ApplicationDbContext db, FinanceCompanyBankAccount bank, Guid id)
    {
        var line = await db.FinanceBankStatementLines.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.BankAccountId == bank.Id);
        if (line is null) return Error.NotFound("FinanceLedger.BankLine", "The line was not found on this bank account.");
        return await db.FinanceBankMatchLines.AnyAsync(item => item.IsLive && item.StatementLineId == id) ? Error.Conflict("FinanceLedger.BankMatched", "This line of the bank is already matched.") : line;
    }

    /// <summary>The last day an approved reconciliation covers.</summary>
    public static Task<DateOnly?> SignedTo(ApplicationDbContext db, Guid bankId) =>
        db.FinanceBankReconciliations.Where(item => item.BankAccountId == bankId && item.Status == FinanceReconciliationStatus.Approved).MaxAsync(item => (DateOnly?)item.AsOf);

    /// <summary>
    /// Why an entry cannot be reversed by hand. A payment or a receipt has its own way back, which also opens its bills again and
    /// keeps the payment record true; reversing the entry alone would leave a payment that says "paid" without money.
    /// </summary>
    public static async Task<Error> ReversalRefused(ApplicationDbContext db, Guid entryId)
    {
        var fact = await db.FinanceEntries.Where(item => item.Id == entryId).Select(item => item.EventId).FirstOrDefaultAsync();
        if (fact is not null && (await db.FinancePayments.AnyAsync(item => item.PaidEventId == fact || item.ReturnedEventId == fact) || await db.FinanceReceipts.AnyAsync(item => item.EventId == fact || item.ReturnedEventId == fact)))
            return Error.Conflict("FinanceLedger.PaymentEntry", "This entry belongs to a payment or a receipt. If the money came back, record it as returned there instead.");
        if (await db.FinanceBankMatchLines.AnyAsync(item => item.IsLive && item.EntryLine.EntryId == entryId))
            return Error.Conflict("FinanceLedger.BankMatched", "This entry is matched with a line of the bank. Undo that match first.");
        var held = await db.FinancePaymentItems.Where(item => item.EntryLine.EntryId == entryId && FinancePaymentRules.Live.Contains(item.Payment.Status)).Select(item => item.Payment.Number).FirstOrDefaultAsync();
        return held is null ? null : Error.Conflict("FinanceLedger.InPayment", $"A bill of this entry is in payment {held}. Leave it out or finish that payment first.");
    }

    /// <summary>The international code of a currency, or null when ORYX does not know it.</summary>
    public static string Code(Currency currency)
    {
        var (name, symbol) = (currency?.Name?.Trim().ToLowerInvariant() ?? "", currency?.Symbol?.Trim().ToUpperInvariant() ?? "");
        if (symbol.Length == 3 && symbol.All(char.IsAsciiLetterUpper)) return symbol;
        if (name.Length == 3 && name.All(char.IsAsciiLetterLower)) return name.ToUpperInvariant();
        return name switch
        {
            "us dollar" or "us dollars" or "united states dollar" or "u.s. dollar" => "USD", "ghanaian cedi" or "ghana cedi" or "ghana cedis" or "cedi" or "cedis" => "GHS",
            "euro" or "euros" => "EUR", "pound sterling" or "british pound" or "pounds sterling" => "GBP", "indian rupee" => "INR", "chinese yuan" => "CNY", "nigerian naira" or "naira" => "NGN",
            "west african cfa franc" => "XOF", "south african rand" => "ZAR", "swiss franc" => "CHF", _ => null,
        };
    }
}
