using System.Text.RegularExpressions;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Compares the lines of the bank with the books. ORYX suggests and says why; a person decides. A match changes no entry. A line
/// only the bank knows about is posted from the line itself, or explained. See docs/finance-ledger.md.
/// </summary>
public sealed partial class FinanceBankMatching(ApplicationDbContext db, FinanceEvents events)
{
    /// <summary>Bank lines without a match, oldest first, with what they could be.</summary>
    public async Task<Result<Paginateable<List<FinanceBankLineSuggestionDto>>>> Lines(Guid companyId, Guid bankAccountId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var bank = await Bank(companyId, bankAccountId);
        if (bank is null) return FinanceBankAccounts.NoBank;
        var found = await FinanceLedgerPages.Of(Free(bankAccountId).OrderBy(item => item.Date).ThenBy(item => item.Order).ThenBy(item => item.Id), page, pageSize);
        var suggestions = await Suggest(bank, found.Data);
        return new Paginateable<List<FinanceBankLineSuggestionDto>>
        {
            Data = suggestions, PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    /// <summary>Lines of the ledger the bank has not shown yet, to match by hand.</summary>
    public async Task<Result<Paginateable<List<FinanceBankLedgerLineDto>>>> LedgerLines(Guid companyId, Guid bankAccountId, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var bank = await Bank(companyId, bankAccountId);
        if (bank is null) return FinanceBankAccounts.NoBank;
        var search = searchQuery?.Trim().ToLower();
        var rows = (await Unmatched(bank)).Where(item => item.Amount != 0);
        if (!string.IsNullOrEmpty(search)) rows = rows.Where(item => item.Description.ToLower().Contains(search) || item.Reference != null && item.Reference.ToLower().Contains(search));
        return await FinanceLedgerPages.Of(rows.OrderBy(item => item.Date).ThenBy(item => item.Number).ThenBy(item => item.Id).Select(item => new FinanceBankLedgerLineDto
        {
            Id = item.Id, EntryId = item.EntryId, EntryNumber = item.Number, Date = item.Date, Description = item.Description, Reference = item.Reference, Amount = item.Amount,
        }), page, pageSize);
    }

    public async Task<Result<Paginateable<List<FinanceBankMatchDto>>>> Matches(Guid companyId, Guid bankAccountId, bool undoneToo, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinanceBankMatches.AsNoTracking().Where(item => item.CompanyId == companyId && item.BankAccountId == bankAccountId && (undoneToo || item.UndoneAt == null)).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceBankMatchDto
        {
            Id = item.Id, Kind = item.Kind, Why = item.Why, Amount = item.Lines.Where(line => line.EntryLineId != null).Sum(line => line.Amount), CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt, UndoneAt = item.UndoneAt, UndoReason = item.UndoReason,
            UndoneBy = item.UndoneBy == null ? null : item.UndoneBy.FirstName + " " + item.UndoneBy.LastName,
            StatementLines = item.Lines.Where(line => line.StatementLineId != null).OrderBy(line => line.StatementLine.Date).ThenBy(line => line.StatementLine.Order).Select(line => new FinanceStatementLineDto
            {
                Id = line.StatementLineId!.Value, Date = line.StatementLine.Date, Amount = line.Amount, Reference = line.StatementLine.Reference, Description = line.StatementLine.Description, IsOpening = line.StatementLine.Order == 0, MatchId = item.Id,
            }).ToList(),
            LedgerLines = item.Lines.Where(line => line.EntryLineId != null).OrderBy(line => line.EntryLine.Entry.Number).Select(line => new FinanceBankLedgerLineDto
            {
                Id = line.EntryLineId!.Value, EntryId = line.EntryLine.EntryId, EntryNumber = line.EntryLine.Entry.Number!.Value, Date = line.EntryLine.Entry.Date, Description = line.EntryLine.Entry.Reason,
                Reference = line.EntryLine.Entry.Event == null ? null : line.EntryLine.Entry.Event.Reference, Amount = line.Amount,
            }).ToList(),
        }), page, pageSize);
    }

    /// <summary>Accepts, for these lines, the one ledger line ORYX is sure about. It looks again first, so nothing is accepted on an old screen.</summary>
    public Task<Result<int>> Accept(Guid companyId, Guid bankAccountId, AcceptFinanceBankSuggestionsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<int>(db, PermissionKeys.CanMatchFinanceBankLine, actor, companyId, async () =>
        {
            var bank = await Bank(companyId, bankAccountId);
            if (bank is null) return FinanceBankAccounts.NoBank;
            var ids = (request.StatementLineIds ?? []).Distinct().ToList();
            if (ids.Count is < 1 or > 200) return Error.Validation("FinanceLedger.BankLine", "Choose from 1 to 200 lines.");
            var sure = (await Suggest(bank, await Free(bankAccountId).Where(item => ids.Contains(item.Id)).ToListAsync())).Where(item => item.IsCertain && item.Candidates[0].Kind == FinanceBankCandidateKind.LedgerLine).ToList();
            foreach (var item in sure)
            {
                var made = await FinanceBankBooks.Match(db, bank, [item.Line.Id], item.Candidates[0].Ids, FinanceBankMatchKind.Suggested, string.Join(", ", item.Candidates[0].Reasons), Guid.NewGuid(), actor);
                if (made.IsFailure) return made.Error;
            }
            return sure.Count;
        });

    /// <summary>Matches chosen lines of both sides that add up to the same amount.</summary>
    public Task<Result<Guid>> Match(Guid companyId, Guid bankAccountId, MatchFinanceBankLinesRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanMatchFinanceBankLine, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceBankMatches.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var bank = await Bank(companyId, bankAccountId);
            if (bank is null) return FinanceBankAccounts.NoBank;
            return await FinanceBankBooks.Match(db, bank, request.StatementLineIds ?? [], request.EntryLineIds ?? [], FinanceBankMatchKind.ByHand, null, request.RequestId, actor);
        });

    public Task<Result<Guid>> Undo(Guid companyId, Guid id, FinanceReasonRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanUndoFinanceBankMatch, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var match = await db.FinanceBankMatches.Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (match is null) return Error.NotFound("FinanceLedger.BankMatch", "The match was not found.");
            if (match.UndoneAt is not null) return Error.Conflict("FinanceLedger.Undo", "This match is already undone.");
            if (await FinanceBankBooks.SignedTo(db, match.BankAccountId) is { } signed)
            {
                var dated = await FinanceBankReconciliations.Dated(db, [id]);
                if (dated.Any(item => item.Date <= signed) && dated.Where(item => item.Date <= signed).Sum(item => item.Signed) == 0)
                    return Error.Conflict("FinanceLedger.Signed", $"It counts in the reconciliation of {signed:d MMMM yyyy}. Open that one again first.");
            }
            (match.UndoneAt, match.UndoneById, match.UndoReason) = (DateTime.UtcNow, actor, reason);
            foreach (var line in match.Lines) line.IsLive = false;
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Posts a charge or interest from the line of the bank that shows it, and matches the two.</summary>
    public Task<Result<Guid>> PostCost(Guid companyId, Guid lineId, PostFinanceBankCostRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanPostFinanceBankCharge, actor, companyId, async () =>
        {
            var found = await Line(companyId, lineId);
            if (found.IsFailure) return found.Error;
            var (bank, line) = found.Value;
            if (!Enum.IsDefined(request.Kind)) return Error.Validation("FinanceLedger.BankCost", "Choose a charge, or interest received or paid.");
            if (line.Order == 0) return Error.Validation("FinanceLedger.BankLine", "This is the balance before the first statement. Match it with the entry that brought the bank balance into the ledger.");
            if (line.Amount > 0 != (request.Kind == FinanceBankCostKind.InterestReceived))
                return Error.Validation("FinanceLedger.BankCost", line.Amount > 0 ? "Money came in on this line, so it can only be interest received." : "Money went out on this line, so it is a charge or interest paid.");
            if (request.CostCentreId is { } centre && !await db.FinanceCostCentres.AnyAsync(item => item.Id == centre && item.CompanyId == companyId && item.ClosedAt == null))
                return Error.Validation("FinanceLedger.CostCentre", "Choose an open cost centre of this company.");
            var type = request.Kind switch { FinanceBankCostKind.Charge => FinanceEventType.BankCharged, FinanceBankCostKind.InterestReceived => FinanceEventType.BankInterestReceived, _ => FinanceEventType.BankInterestPaid };
            // When an earlier entry of this line was reversed, the line can be posted again; the number keeps the two facts apart.
            var start = $"bankline:{lineId}";
            var turn = await db.FinanceEvents.CountAsync(item => item.CompanyId == companyId && item.SourceKey.StartsWith(start));
            var fact = new FinanceEvent
            {
                CompanyId = companyId, Type = type, SourceKey = turn == 0 ? start : $"{start}:{turn + 1}", EffectKey = turn == 0 ? start : $"{start}:{turn + 1}", Date = line.Date, CreatedById = actor, Reference = line.Reference?.Length > 100 ? line.Reference[..100] : line.Reference,
                Description = $"{(request.Kind switch { FinanceBankCostKind.Charge => "Bank charge", FinanceBankCostKind.InterestReceived => "Interest received", _ => "Interest paid" })}, {bank.Name}", BankAccountId = bank.Id,
                Amounts = [new() { Name = "value", Amount = Math.Abs(line.Amount), CurrencyId = bank.CurrencyId, CostCentreId = request.CostCentreId }],
            };
            if (await FinancePayments.Posted(events, fact) is { } refused) return refused;
            return await FinanceBankBooks.MatchPosted(db, bank, lineId, [fact.Id], actor) is { } unmatched ? unmatched : fact.Id;
        });

    /// <summary>Says why a line of the bank is not in the books yet. It stays a difference, but one a person looked at.</summary>
    public Task<Result<Guid>> Explain(Guid companyId, Guid lineId, FinanceReasonRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanExplainFinanceBankLine, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var found = await Line(companyId, lineId);
            if (found.IsFailure) return found.Error;
            if (await FinanceBankBooks.SignedTo(db, found.Value.Bank.Id) is { } signed && found.Value.Line.Date <= signed) return Error.Conflict("FinanceLedger.Signed", $"It is in the reconciliation of {signed:d MMMM yyyy}, which is agreed. Open that one again first.");
            var line = await db.FinanceBankStatementLines.SingleAsync(item => item.Id == lineId);
            (line.Explanation, line.ExplainedAt, line.ExplainedById) = (reason, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return lineId;
        });

    private Task<FinanceCompanyBankAccount> Bank(Guid companyId, Guid id) => db.FinanceBankAccounts.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);

    private async Task<Result<(FinanceCompanyBankAccount Bank, FinanceBankStatementLine Line)>> Line(Guid companyId, Guid lineId)
    {
        var owner = await db.FinanceBankStatementLines.Where(item => item.Id == lineId && item.CompanyId == companyId).Select(item => (Guid?)item.BankAccountId).FirstOrDefaultAsync();
        if (owner is null) return Error.NotFound("FinanceLedger.BankLine", "The line was not found.");
        var bank = await Bank(companyId, owner.Value);
        var line = await FinanceBankBooks.FreeLine(db, bank, lineId);
        return line.IsFailure ? line.Error : (bank, line.Value);
    }

    private IQueryable<FinanceBankStatementLine> Free(Guid bankAccountId) => db.FinanceBankStatementLines.AsNoTracking().Include(item => item.ExplainedBy)
        .Where(item => item.BankAccountId == bankAccountId && !db.FinanceBankMatchLines.Any(line => line.IsLive && line.StatementLineId == item.Id));

    private async Task<IQueryable<FinanceBankBookLine>> Unmatched(FinanceCompanyBankAccount bank) => FinanceBankBooks.Lines(db, bank, await FinanceBankBooks.LedgerCurrency(db, bank.CompanyId))
        .Where(item => !db.FinanceBankMatchLines.Any(line => line.IsLive && line.EntryLineId == item.Id));

    private async Task<List<FinanceBankLineSuggestionDto>> Suggest(FinanceCompanyBankAccount bank, List<FinanceBankStatementLine> lines)
    {
        if (lines.Count == 0) return [];
        var amounts = lines.Select(item => item.Amount).Distinct().ToList();
        var settings = await FinancePaymentSetup.Settings(db, bank.CompanyId);
        var (before, after) = (settings.MatchDaysBefore, settings.MatchDaysAfter);
        var (first, last) = (lines.Min(item => item.Date).AddDays(-before), lines.Max(item => item.Date).AddDays(after));
        var entries = await (await Unmatched(bank)).Where(item => amounts.Contains(item.Amount) && item.Date >= first && item.Date <= last).ToListAsync();
        var ids = entries.Select(item => item.EntryId).ToList();
        var references = await db.FinancePayments.Where(item => item.PaidEventId != null && item.BankReference != null && db.FinanceEntries.Any(entry => entry.EventId == item.PaidEventId && ids.Contains(entry.Id)))
            .Select(item => new { EntryId = db.FinanceEntries.Where(entry => entry.EventId == item.PaidEventId).Select(entry => entry.Id).First(), item.BankReference }).ToDictionaryAsync(item => item.EntryId, item => item.BankReference);
        var waiting = await db.FinancePayments.AsNoTracking().Where(item => item.Run.BankAccountId == bank.Id && item.Status == FinancePaymentStatus.Sent && item.CurrencyId == bank.CurrencyId)
            .Select(item => new { item.Id, item.RunId, item.Run.Number, item.Amount, Payment = item.Number, item.BankReference, item.Party.Name, item.SentAt }).ToListAsync();
        var made = new List<FinanceBankLineSuggestionDto>();
        foreach (var line in lines)
        {
            var candidates = entries.Where(item => item.Amount == line.Amount && item.Date >= line.Date.AddDays(-before) && item.Date <= line.Date.AddDays(after)).Select(item =>
                Candidate(line, FinanceBankCandidateKind.LedgerLine, [item.Id], item.Date, item.Description, item.Reference, item.PartyName, item.Reference, references.GetValueOrDefault(item.EntryId))).ToList();
            if (line.Amount < 0)
            {
                candidates.AddRange(waiting.Where(item => item.Amount == -line.Amount).Select(item => Candidate(line, FinanceBankCandidateKind.Payment, [item.Id], DateOnly.FromDateTime(item.SentAt!.Value), $"Payment {item.Payment} to {item.Name}", item.BankReference ?? item.Payment, item.Name, item.Payment, item.BankReference)));
                candidates.AddRange(waiting.GroupBy(item => (item.RunId, item.Number)).Where(group => group.Count() > 1 && group.Sum(item => item.Amount) == -line.Amount).Select(group =>
                    Candidate(line, FinanceBankCandidateKind.PaymentRun, group.Select(item => item.Id).ToList(), DateOnly.FromDateTime(group.Max(item => item.SentAt!.Value)), $"{group.Count()} payments of run {group.Key.Number}", $"PAY{group.Key.Number:000000}", null, $"PAY{group.Key.Number:000000}")));
            }
            made.Add(new()
            {
                Line = new() { Id = line.Id, Date = line.Date, Amount = line.Amount, Reference = line.Reference, Description = line.Description, IsOpening = line.Order == 0, Explanation = line.Explanation, ExplainedBy = line.ExplainedBy is null ? null : $"{line.ExplainedBy.FirstName} {line.ExplainedBy.LastName}" },
                // What agrees in more ways comes first, then what is nearer in time.
                Candidates = candidates.OrderByDescending(item => item.Reasons.Count).ThenBy(item => Math.Abs(item.Date.DayNumber - line.Date.DayNumber)).Take(10).ToList(),
                IsCertain = candidates.Count == 1 && candidates[0].Reasons.Count > 2,
            });
        }
        // A ledger line that fits two bank lines is certain for neither.
        var twice = made.SelectMany(item => item.Candidates.SelectMany(candidate => candidate.Ids)).GroupBy(id => id).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        foreach (var item in made.Where(item => item.IsCertain && item.Candidates[0].Ids.Any(twice.Contains))) item.IsCertain = false;
        return made;
    }

    /// <summary>The first two reasons are always the amount and the date. More than that means a name or a number agrees too.</summary>
    private static FinanceBankCandidateDto Candidate(FinanceBankStatementLine line, FinanceBankCandidateKind kind, List<Guid> ids, DateOnly date, string description, string reference, string name, params string[] numbers)
    {
        var apart = Math.Abs(date.DayNumber - line.Date.DayNumber);
        var reasons = new List<string> { "Same amount", apart == 0 ? "Same day" : $"{apart} {(apart == 1 ? "day" : "days")} apart" };
        var text = $" {Plain($"{line.Reference} {line.Description}")} ";
        // Short numbers appear by chance, so they prove nothing.
        if (numbers.Where(item => item is not null).Select(Plain).Any(item => item.Replace(" ", "").Length >= 5 && text.Contains($" {item} "))) reasons.Add("Same reference");
        if (Plain(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Length >= 4 && !Common.Contains(word)).ToList() is { Count: > 0 } words && words.All(word => text.Contains($" {word} "))) reasons.Add("Same name");
        return new() { Kind = kind, Ids = ids, Date = date, Amount = line.Amount, Description = description, Reference = reference, Reasons = reasons };
    }

    private static readonly HashSet<string> Common = ["LIMITED", "COMPANY", "GHANA", "PRIVATE", "GROUP", "INTERNATIONAL"];
    private static string Plain(string text) => Marks().Replace(text ?? "", " ").Trim().ToUpperInvariant();
    [GeneratedRegex("[^A-Za-z0-9]+")] private static partial Regex Marks();
}
