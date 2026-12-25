using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What each kind of document needs, when it is prepared and again when it is approved.</summary>
public sealed partial class FinanceExpenses
{
    private const decimal Largest = 1_000_000_000_000m;

    private static Error Wrong(string text) => Error.Validation("FinanceLedger.Expense", text);
    private static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool IsAmount(decimal? amount) => amount is > 0 and <= Largest && decimal.Round(amount.Value, 2) == amount;

    /// <summary>Puts a request into a document that is still a draft, or says what is wrong with it.</summary>
    /// <param name="kept">Receipts the document already had, which another person may have added.</param>
    private async Task<Error> Fill(FinanceExpenseDocument document, SaveFinanceExpenseRequest request, DateOnly today, Guid actor, HashSet<Guid> kept = null)
    {
        document.Title = Text(request.Title);
        if (document.Title?.Length > 300) return Wrong("Keep the description within 300 characters.");
        document.Date = request.Date ?? today;
        if (document.Kind != FinanceExpenseKind.ProjectCapitalise && document.Date > today || document.Date.Year is < 2000 or > 2100) return Wrong("Choose a day that is not after today.");
        if (await ReceiptRefused(document.CompanyId, request.ReceiptId, actor, kept) is { } receipt) return receipt;
        return document.Kind switch
        {
            FinanceExpenseKind.Claim => await FillClaim(document, request, today, actor, kept),
            FinanceExpenseKind.Advance => await FillAdvance(document, request, actor),
            FinanceExpenseKind.AdvanceReturn => await FillReturn(document, request),
            FinanceExpenseKind.PettyCashVoucher or FinanceExpenseKind.PettyCashTopUp or FinanceExpenseKind.PettyCashBanking or FinanceExpenseKind.PettyCashCount => await FillCash(document, request, today, actor),
            FinanceExpenseKind.ServiceBill => await FillBill(document, request, today, actor),
            FinanceExpenseKind.PrepaidEnd => await FillPrepaidEnd(document, request),
            _ => await FillProject(document, request),
        };
    }

    private async Task<Error> FillClaim(FinanceExpenseDocument document, SaveFinanceExpenseRequest request, DateOnly today, Guid actor, HashSet<Guid> kept)
    {
        if (document.Title is null) return Wrong("Say what the claim is for.");
        if (await Person(document, request.EmployeeId, actor) is { } person) return person;
        document.AdvanceId = request.AdvanceId;
        if (await AdvanceRefused(document) is { } advance) return advance;
        if (await FillLines(document, request, null, today, actor, kept) is { } lines) return lines;
        document.Date = document.Lines.Max(line => line.Date);
        return null;
    }

    private async Task<Error> FillAdvance(FinanceExpenseDocument document, SaveFinanceExpenseRequest request, Guid actor)
    {
        if (document.Title is null) return Wrong("Say what the advance is for.");
        if (await Person(document, request.EmployeeId, actor) is { } person) return person;
        if (await Money(document, request) is { } money) return money;
        var rules = await FinanceExpenseSetup.SettingsOf(db, document.CompanyId, document.Date);
        document.DueDate = request.DueDate ?? document.Date.AddDays(rules.AdvanceDays);
        return document.DueDate < document.Date || document.DueDate > document.Date.AddDays(rules.LongestAdvanceDays) ? Wrong($"The person must account for the advance within {rules.LongestAdvanceDays} days.") : null;
    }

    private async Task<Error> FillReturn(FinanceExpenseDocument document, SaveFinanceExpenseRequest request)
    {
        var advance = await db.FinanceExpenseDocuments.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.AdvanceId && item.CompanyId == document.CompanyId && item.Kind == FinanceExpenseKind.Advance);
        if (advance is null) return Wrong("Choose the advance the money is from.");
        document.Title ??= $"Money given back from {FinanceExpenseDocument.NumberOf(advance.Kind, advance.Number)}";
        (document.AdvanceId, document.EmployeeId, document.CurrencyId, document.Amount) = (advance.Id, advance.EmployeeId, advance.CurrencyId, request.Amount);
        if (!IsAmount(document.Amount)) return Wrong("Enter the amount that was given back, above zero with at most 2 decimals.");
        if (await AdvanceRefused(document) is { } refused) return refused;
        if (document.Date < advance.PaidOn) return Wrong("The money cannot be given back before the advance was paid.");
        if (await ReturnFits(document) is { } misfit) return misfit;
        if (request.BoxId is not { } boxId) return null;
        var box = await Box(document.CompanyId, boxId);
        if (box.IsFailure) return box.Error;
        document.BoxId = boxId;
        return box.Value.CurrencyId == advance.CurrencyId ? null : Wrong("This box holds another currency.");
    }

    private async Task<Error> FillCash(FinanceExpenseDocument document, SaveFinanceExpenseRequest request, DateOnly today, Guid actor)
    {
        var found = await Box(document.CompanyId, request.BoxId ?? Guid.Empty);
        if (found.IsFailure) return found.Error;
        var box = found.Value;
        (document.BoxId, document.CurrencyId) = (box.Id, box.CurrencyId);
        document.ReceiptId = request.ReceiptId;
        if (document.Kind == FinanceExpenseKind.PettyCashVoucher)
        {
            if (document.Title is null) return Wrong("Say what the cash was spent on.");
            document.CurrencyId = null;
            if (await FillLines(document, request, box.CurrencyId, today, actor) is { } lines) return lines;
            if (document.Lines.FirstOrDefault(line => line.ReceiptId is null && line.NoReceiptReason is null) is { } bare) return Wrong($"Add the receipt to line {bare.Order}, or say why there is none.");
            return await TooLittle(box, document.Lines.Sum(line => line.Amount));
        }
        document.Amount = request.Amount;
        if (document.Kind == FinanceExpenseKind.PettyCashCount)
        {
            document.Title ??= $"Count of {box.Name}";
            // What the box should hold is only known now, so a count is always of today.
            document.Date = today;
            if (request.Amount is not (>= 0 and <= Largest) || decimal.Round(request.Amount.Value, 2) != request.Amount) return Wrong("Enter the cash that was counted, zero or more with at most 2 decimals.");
            if (await db.FinanceExpenseDocuments.AnyAsync(item => item.BoxId == box.Id && item.Kind == FinanceExpenseKind.PettyCashCount && item.Status == FinanceExpenseStatus.Submitted))
                return Error.Conflict("FinanceLedger.PettyCash", "The last count found a difference that nobody decided yet. Decide it first.");
            var (books, _, waiting) = await FinancePettyCash.State(db, box.Id);
            document.Expected = books + waiting;
            return null;
        }
        if (!IsAmount(document.Amount)) return Wrong("Enter an amount above zero with at most 2 decimals.");
        document.Title ??= document.Kind == FinanceExpenseKind.PettyCashTopUp ? $"Top-up of {box.Name}" : $"Cash of {box.Name} taken to the bank";
        return document.Kind == FinanceExpenseKind.PettyCashTopUp ? await TopUpFits(document, box) : await TooLittle(box, document.Amount!.Value);
    }

    private async Task<Error> FillBill(FinanceExpenseDocument document, SaveFinanceExpenseRequest request, DateOnly today, Guid actor)
    {
        (document.Document, document.ReceiptId, document.ServiceMemoId) = (Text(request.Document), request.ReceiptId, request.ServiceMemoId);
        if (document.Title is null) return Wrong("Say what the bill is for.");
        if (document.Document is null || document.Document.Length > 100) return Wrong("Enter the number on the bill, within 100 characters.");
        var days = 0;
        if (request.ServiceMemoId is { } memoId)
        {
            var memo = await db.ServiceMemos.AsNoTracking().IgnoreAutoIncludes().Where(item => item.Id == memoId).Select(item => new { item.Approved, item.Paid, item.ServiceProviderId, item.ServiceProvider.Name }).FirstOrDefaultAsync();
            if (memo is not { Approved: true }) return Wrong("Choose an approved service memo.");
            if (memo.Paid) return Error.Conflict("FinanceLedger.Expense", "This service memo is already marked as paid in daily work.");
            (document.PartyKey, document.PartyName) = ($"service-provider:{memo.ServiceProviderId}", memo.Name);
            days = await db.FinanceParties.Where(item => item.CompanyId == document.CompanyId && item.Key == document.PartyKey).Select(item => item.PaymentDays).FirstOrDefaultAsync();
        }
        else
        {
            var party = await db.FinanceParties.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.PartyId && item.CompanyId == document.CompanyId);
            if (party is null || party.Key.StartsWith("employee:")) return Wrong("Choose the supplier who sent the bill.");
            (document.PartyKey, document.PartyName, days) = (party.Key, party.Name, party.PaymentDays);
        }
        var longest = (await FinanceExpenseSetup.SettingsOf(db, document.CompanyId, document.Date)).LongestBillDays;
        document.DueDate = request.DueDate ?? document.Date.AddDays(days);
        if (document.DueDate < document.Date || document.DueDate > document.Date.AddDays(longest)) return Wrong($"The bill is due on its own day or up to {longest} days later.");
        if (await BillTwice(document) is { } twice) return twice;
        if (request.CurrencyId is not { } currency) return Wrong("Choose the currency of the bill.");
        return await FillLines(document, request, currency, today, actor);
    }

    private async Task<Error> BillTwice(FinanceExpenseDocument document)
    {
        var number = document.Document.ToLower();
        var same = await db.FinanceExpenseDocuments.Where(item => item.CompanyId == document.CompanyId && item.Id != document.Id && item.Kind == FinanceExpenseKind.ServiceBill && item.PartyKey == document.PartyKey && item.Document.ToLower() == number
            && (item.Status == FinanceExpenseStatus.Submitted || item.Status == FinanceExpenseStatus.Approved)).Select(item => (int?)item.Number).FirstOrDefaultAsync();
        return same is { } found ? Error.Conflict("FinanceLedger.Expense", $"Bill {document.Document} of {document.PartyName} is already entered as {FinanceExpenseDocument.NumberOf(FinanceExpenseKind.ServiceBill, found)}.") : null;
    }

    private async Task<Error> FillPrepaidEnd(FinanceExpenseDocument document, SaveFinanceExpenseRequest request)
    {
        var item = await db.FinancePrepaidCosts.AsNoTracking().Include(row => row.Line).FirstOrDefaultAsync(row => row.Id == request.PrepaidId && row.CompanyId == document.CompanyId);
        if (item is null) return Wrong("Choose the prepaid cost.");
        if (document.Title is null) return Wrong("Say why the rest becomes an expense now.");
        document.PrepaidId = item.Id;
        if (await db.FinanceExpenseDocuments.AnyAsync(other => other.PrepaidId == item.Id && other.Status == FinanceExpenseStatus.Submitted)) return Error.Conflict("FinanceLedger.Expense", "Somebody already asked for this. Decide that first.");
        return await PrepaidFits(document);
    }

    private async Task<Error> FillProject(FinanceExpenseDocument document, SaveFinanceExpenseRequest request)
    {
        var project = await db.FinanceProjects.FirstOrDefaultAsync(item => item.Id == request.ProjectId && item.CompanyId == document.CompanyId);
        if (project is null) return Wrong("Choose the project.");
        (document.ProjectId, document.Project, document.AccountId) = (project.Id, project, request.AccountId);
        if (document.Title is null) return Wrong(document.Kind == FinanceExpenseKind.ProjectFinish ? "Say how the project ended." : "Say why the costs are an asset from this day.");
        if (await db.FinanceExpenseDocuments.AnyAsync(other => other.ProjectId == project.Id && other.Status == FinanceExpenseStatus.Submitted)) return Error.Conflict("FinanceLedger.Expense", "Another decision about this project waits. Decide it first.");
        return await ProjectFits(document);
    }

    // ---- Lines ----

    private async Task<Error> FillLines(FinanceExpenseDocument document, SaveFinanceExpenseRequest request, Guid? currency, DateOnly today, Guid actor, HashSet<Guid> kept = null)
    {
        var given = request.Lines ?? [];
        if (given.Count is < 1 or > 100) return Wrong("Enter from 1 to 100 costs.");
        var companyId = document.CompanyId;
        var rules = await FinanceExpenseSetup.SettingsOf(db, companyId, document.Date);
        var categories = await db.FinanceExpenseCategories.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedAt == null).Select(item => item.Id).ToListAsync();
        var projects = await db.FinanceProjects.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedAt == null).Select(item => item.Id).ToListAsync();
        var currencies = await db.Currencies.Select(item => item.Id).ToListAsync();
        var centres = await db.FinanceCostCentres.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedAt == null).Select(item => item.Id).ToListAsync();
        foreach (var item in given)
        {
            var order = document.Lines.Count + 1;
            Error Line(string text) => Wrong($"Line {order}: {text}");
            var date = item.Date == default ? document.Date : item.Date;
            if (date > today || date.Year < 2000) return Line("choose the day of the cost, not after today.");
            if (!categories.Contains(item.CategoryId)) return Line("choose the type of expense.");
            if (item.ProjectId is { } project && !projects.Contains(project)) return Line("choose an open project.");
            if (item.CostCentreId is { } centre && !centres.Contains(centre)) return Line("choose an open cost centre.");
            var line = new FinanceExpenseLine
            {
                Id = Guid.NewGuid(), CompanyId = companyId, DocumentId = document.Id, Order = order, Date = date, CategoryId = item.CategoryId, ProjectId = item.ProjectId, CostCentreId = item.CostCentreId, Description = Text(item.Description),
                CurrencyId = currency ?? item.CurrencyId ?? Guid.Empty, Amount = item.Amount, Merchant = Text(item.Merchant), ReceiptNumber = Text(item.ReceiptNumber), ReceiptId = item.ReceiptId, NoReceiptReason = item.ReceiptId is null ? Text(item.NoReceiptReason) : null,
            };
            if (line.Description is null || line.Description.Length > 300) return Line("say what it was, within 300 characters.");
            if (line.Merchant?.Length > 200 || line.ReceiptNumber?.Length > 100 || line.NoReceiptReason?.Length > 300) return Line("the shop, the receipt number or the reason is too long.");
            if (item.AllowanceId is not null && await FillAllowance(document, line, item, rules, today) is { } wrong) return Line(wrong);
            if (!currencies.Contains(line.CurrencyId)) return Line("choose the currency.");
            if (!IsAmount(line.Amount)) return Line("enter an amount above zero with at most 2 decimals.");
            if (await ReceiptRefused(companyId, line.ReceiptId, actor, kept) is { } receipt) return receipt;
            if (item.SpreadMonths is { } months)
            {
                if (document.Kind != FinanceExpenseKind.ServiceBill) return Line("only a bill can be spread over months.");
                if (months < 2 || months > rules.MostSpreadMonths) return Line($"spread it over 2 to {rules.MostSpreadMonths} months.");
                var from = item.SpreadFrom ?? date;
                if (from < date.AddYears(-1) || from > date.AddYears(2)) return Line("the first month is at most a year before the bill or two years after it.");
                (line.SpreadMonths, line.SpreadFrom) = (months, new DateOnly(from.Year, from.Month, 1));
            }
            document.Lines.Add(line);
        }
        return null;
    }

    /// <summary>Takes the allowance of the place and the level of the person that counts on the first day, or the one for everybody, and works out the amount.</summary>
    private async Task<string> FillAllowance(FinanceExpenseDocument document, FinanceExpenseLine line, SaveFinanceExpenseLineRequest item, FinanceExpenseSettings rules, DateOnly today)
    {
        if (document.Kind != FinanceExpenseKind.Claim) return "an allowance is for a claim only.";
        var place = await db.FinanceTravelAllowances.Where(rate => rate.Id == item.AllowanceId && rate.CompanyId == document.CompanyId).Select(rate => rate.Place).FirstOrDefaultAsync();
        var level = await db.Employees.Where(person => person.Id == document.EmployeeId).Select(person => person.Level).FirstOrDefaultAsync();
        var allowance = place is null ? null : await db.FinanceTravelAllowances.AsNoTracking().Where(rate => rate.CompanyId == document.CompanyId && rate.Place == place && rate.Status == FinanceDecision.Approved && rate.FromDate <= line.Date && (rate.Level == null || rate.Level == level))
            .OrderBy(rate => rate.Level == null).ThenByDescending(rate => rate.FromDate).FirstOrDefaultAsync();
        if (allowance is null) return "there is no approved allowance for this place and this person on that day.";
        var to = item.ToDate ?? line.Date;
        if (to < line.Date || to > today || to.DayNumber - line.Date.DayNumber >= rules.LongestTripDays) return $"the last day is from the first day to today, and a trip is at most {rules.LongestTripDays} days.";
        var most = to.DayNumber - line.Date.DayNumber + 1;
        var days = item.Days ?? most;
        if (days <= 0 || days > most || days * 2 != decimal.Truncate(days * 2)) return $"enter whole or half days, at most {most}.";
        (line.AllowanceId, line.ToDate, line.Days, line.CurrencyId, line.Amount) = (allowance.Id, to, days, allowance.CurrencyId, Math.Round(allowance.DailyAmount * days, 2, MidpointRounding.AwayFromZero));
        return null;
    }

    /// <summary>The account of a cost: of its type, or of the project from the day its costs are an asset.</summary>
    private static Guid AccountFor(FinanceExpenseLine line) =>
        line.Project is { CapitaliseFrom: { } from, CapitalAccountId: { } asset } && line.Date >= from && !line.Category.NeverCapitalise ? asset : line.Category.AccountId;

    // ---- Checks that count again at approval ----

    /// <summary>Whether something the document uses was closed since.</summary>
    private async Task<Error> Stale(FinanceExpenseDocument document)
    {
        if (document.Lines.FirstOrDefault(line => line.Category.ClosedAt is not null) is { } type) return Error.Conflict("FinanceLedger.Expense", $"The type {type.Category.Name} on line {type.Order} was closed.");
        if (document.Lines.FirstOrDefault(line => line.Project?.ClosedAt is not null) is { } project) return Error.Conflict("FinanceLedger.Expense", $"Project {project.Project.Code} on line {project.Order} is finished.");
        if (document.Box?.ClosedAt is not null) return Error.Conflict("FinanceLedger.Expense", $"{document.Box.Name} was closed.");
        return document.Kind == FinanceExpenseKind.Claim ? await AdvanceRefused(document) : null;
    }

    private async Task<Error> StillFits(FinanceExpenseDocument document) => document.Kind switch
    {
        FinanceExpenseKind.AdvanceReturn => await ReturnFits(document),
        FinanceExpenseKind.PettyCashTopUp => await TopUpFits(document, document.Box),
        FinanceExpenseKind.PettyCashBanking => await TooLittle(document.Box, document.Amount!.Value),
        FinanceExpenseKind.ServiceBill => await BillTwice(document),
        FinanceExpenseKind.PrepaidEnd => await PrepaidFits(document),
        FinanceExpenseKind.ProjectCapitalise or FinanceExpenseKind.ProjectFinish => await ProjectFits(document),
        _ => null,
    };

    private async Task<Error> AdvanceRefused(FinanceExpenseDocument document)
    {
        if (document.AdvanceId is not { } id) return null;
        var advance = await db.FinanceExpenseDocuments.AsNoTracking().Where(item => item.Id == id && item.CompanyId == document.CompanyId && item.Kind == FinanceExpenseKind.Advance)
            .Select(item => new { item.EmployeeId, item.Status, item.PaidOn }).FirstOrDefaultAsync();
        return advance is null || advance.EmployeeId != document.EmployeeId ? Wrong("Choose an advance of the same person.")
            : advance.Status != FinanceExpenseStatus.Approved || advance.PaidOn is null ? Error.Conflict("FinanceLedger.Expense", "This advance was not paid out, or its entry was reversed.") : null;
    }

    private async Task<Error> ReturnFits(FinanceExpenseDocument document)
    {
        if (await FinanceExpensePosting.Advance(db, document.CompanyId, document.AdvanceId!.Value) is not { } advance) return Error.Conflict("FinanceLedger.Expense", "The advance is not in the books yet. Try again in a moment.");
        var waiting = await db.FinanceExpenseDocuments.Where(item => item.AdvanceId == document.AdvanceId && item.Id != document.Id && item.Kind == FinanceExpenseKind.AdvanceReturn
            && (item.Status == FinanceExpenseStatus.Submitted || item.Status == FinanceExpenseStatus.Approved && !db.FinanceEvents.Any(fact => fact.CompanyId == item.CompanyId && fact.SourceKey == "expense:" + item.Id.ToString() && fact.Status == FinanceEventStatus.Posted))).SumAsync(item => item.Amount) ?? 0;
        return document.Amount <= advance.CurrencyOpen - waiting ? null : Error.Conflict("FinanceLedger.Expense", $"Only {advance.CurrencyOpen - waiting:#,##0.00} of this advance is left.");
    }

    private async Task<Error> TopUpFits(FinanceExpenseDocument document, FinancePettyCashBox box)
    {
        var (books, _, waiting) = await FinancePettyCash.State(db, box.Id);
        var asked = await db.FinanceExpenseDocuments.Where(item => item.BoxId == box.Id && item.Id != document.Id && item.Kind == FinanceExpenseKind.PettyCashTopUp && item.Status == FinanceExpenseStatus.Submitted).SumAsync(item => item.Amount) ?? 0;
        var room = Math.Max(0, box.FixedAmount - books - waiting - asked);
        return document.Amount <= room ? null : Error.Conflict("FinanceLedger.PettyCash", $"{box.Name} has a fixed amount of {box.FixedAmount:#,##0.00}. At most {room:#,##0.00} can be added now.");
    }

    private async Task<Error> TooLittle(FinancePettyCashBox box, decimal amount)
    {
        var (books, _, waiting) = await FinancePettyCash.State(db, box.Id);
        return amount <= books + waiting ? null : Error.Conflict("FinanceLedger.PettyCash", $"{box.Name} should hold only {books + waiting:#,##0.00}.");
    }

    private async Task<Error> PrepaidFits(FinanceExpenseDocument document)
    {
        var item = await db.FinancePrepaidCosts.AsNoTracking().FirstAsync(row => row.Id == document.PrepaidId);
        var months = $"prepaid:{item.Id}:";
        if ((await FinanceExpensePosting.PrepaidState(db, item)).Left <= 0) return Error.Conflict("FinanceLedger.Expense", "Nothing is left of this prepaid cost.");
        if (item.StoppedAt is null && await db.FinanceEvents.AnyAsync(fact => fact.CompanyId == item.CompanyId && fact.SourceKey.StartsWith(months) && fact.Status == FinanceEventStatus.Waiting))
            return Error.Conflict("FinanceLedger.Expense", "An earlier month of this cost is not in the books yet. Solve what it waits for first.");
        var last = await db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.PrepaidCost && move.ItemId == item.Id).MaxAsync(move => move.Entry.Date);
        return document.Date >= last ? null : Wrong($"Choose a day from {last:d MMMM yyyy}, the last change of this cost.");
    }

    private async Task<Error> ProjectFits(FinanceExpenseDocument document)
    {
        var project = document.Project;
        if (project.ClosedAt is not null) return Error.Conflict("FinanceLedger.Project", "This project is finished.");
        var accounts = db.FinanceAccounts.Where(FinanceExpenseSetup.CanBeNamed(document.CompanyId)).Where(item => item.Id == document.AccountId);
        if (document.Kind == FinanceExpenseKind.ProjectCapitalise)
            return project.CapitaliseFrom is not null ? Error.Conflict("FinanceLedger.Project", "The costs of this project are already an asset.")
                : await accounts.AnyAsync(item => item.Type == FinanceAccountType.Asset && item.Role == null) ? null : Wrong("Choose an open asset account that has no use of its own.");
        if (await FinanceProjects.Unfinished(db, project.Id) is { } waits) return waits;
        var capital = project.CapitalAccountId is { } from ? await FinanceExpensePosting.CapitalOf(db, project.Id, from) : 0;
        if (capital == 0) return document.AccountId is null ? null : Wrong("This project has no asset to move, so leave the account empty.");
        // The asset register takes the cost over from this entry, so the accounts it stands behind are allowed here.
        return document.AccountId != project.CapitalAccountId && await accounts.AnyAsync(item => (item.Role == null && (item.Type == FinanceAccountType.Asset || item.Type == FinanceAccountType.Expense))
                || item.Role == FinanceAccountRole.AssetCost || item.Role == FinanceAccountRole.IntangibleAssets) ? null
            : Wrong("Choose the account the asset moves to: another asset account, or an expense when the project is given up.");
    }

    // ---- Shared ----

    private async Task<Error> Person(FinanceExpenseDocument document, Guid? wanted, Guid actor)
    {
        var person = await db.Employees.AsNoTracking().IgnoreAutoIncludes().Where(item => wanted == null ? item.UserId == actor : item.Id == wanted).Select(item => new { item.Id, item.UserId }).FirstOrDefaultAsync();
        if (person is null) return Wrong(wanted is null ? "Your account is not linked to an employee record. Ask HR to link it." : "Choose the employee.");
        if (person.UserId != actor && !(await CurrentPermissionSet.Load(db, actor)).Contains(PermissionKeys.CanEnterFinanceExpensesForOthers))
            return Error.Forbidden("FinanceLedger.Permission", $"You need {PermissionKeys.CanEnterFinanceExpensesForOthers} to do this for another person.");
        document.EmployeeId = person.Id;
        return null;
    }

    private async Task<Error> Money(FinanceExpenseDocument document, SaveFinanceExpenseRequest request)
    {
        (document.CurrencyId, document.Amount) = (request.CurrencyId, request.Amount);
        if (!IsAmount(request.Amount)) return Wrong("Enter an amount above zero with at most 2 decimals.");
        return await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId) ? null : Wrong("Choose the currency.");
    }

    private async Task<Result<FinancePettyCashBox>> Box(Guid companyId, Guid id)
    {
        var box = await db.FinancePettyCashBoxes.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.ClosedAt == null);
        return box is null ? Wrong("Choose an open petty cash box.") : box;
    }

    /// <summary>Only the person who added a receipt can put it on a document, or its number alone would open the file of somebody else.</summary>
    private async Task<Error> ReceiptRefused(Guid companyId, Guid? id, Guid actor, HashSet<Guid> kept) =>
        id is null || kept?.Contains(id.Value) == true || await db.FinanceExpenseReceipts.AnyAsync(item => item.Id == id && item.CompanyId == companyId && item.CreatedById == actor)
            ? null : Error.Validation("FinanceLedger.Receipt", "Add the receipt again: it was not found among the files you added.");
}
