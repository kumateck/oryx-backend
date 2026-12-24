using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.FinanceLedger;

/// <summary>
/// What an approver must look at before a document is approved: limits, missing receipts, and costs that look as if they were claimed
/// before, by anybody. It says what was found and leaves the decision to the person.
/// </summary>
internal sealed class FinanceExpenseWarnings(ApplicationDbContext db, FinanceLedgerService ledger, FinanceCompany company)
{
    private readonly List<FinanceExpenseWarningDto> found = [];

    /// <param name="document">With its lines, their types, projects and receipts, and with its box.</param>
    public async Task<List<FinanceExpenseWarningDto>> Of(FinanceExpenseDocument document, DateOnly today)
    {
        var day = document.SubmittedAt is { } sent ? DateOnly.FromDateTime(sent) : today;
        // The rules of the day it was sent: nobody is measured by rules that came later.
        var rules = await FinanceExpenseSetup.SettingsOf(db, company.Id, day < today ? day : today);
        switch (document.Kind)
        {
            case FinanceExpenseKind.Claim:
                await Twice(document);
                await Receipts(document, rules, today);
                await Limits(document, rules, today);
                foreach (var line in document.Lines.Where(line => day.DayNumber - line.Date.DayNumber > rules.OldestDays))
                    Add(FinanceExpenseWarningCode.OldCost, line.Order, $"This cost is {day.DayNumber - line.Date.DayNumber} days old. The rule is at most {rules.OldestDays} days.");
                await Overlaps(document);
                break;
            case FinanceExpenseKind.PettyCashVoucher:
                await Twice(document);
                await Receipts(document, rules, today);
                await Limits(document, rules, today);
                var total = document.Lines.Sum(line => line.Amount);
                if (rules.LimitOf(document.Box.Id)?.One is { } limit && total > limit) Add(FinanceExpenseWarningCode.AbovePaymentLimit, null, $"This payment is {total:#,##0.00}. One payment from {document.Box.Name} may be at most {limit:#,##0.00}.");
                break;
            case FinanceExpenseKind.ServiceBill:
                await Twice(document);
                if (document.ReceiptId is null) Add(FinanceExpenseWarningCode.NoReceipt, null, "No copy of the bill is attached.");
                await Memo(document);
                break;
            case FinanceExpenseKind.Advance: await Advance(document, rules, today); break;
            case FinanceExpenseKind.ProjectFinish: await Small(document, rules); return found;
            default: return found;
        }
        await Budgets(document, today);
        return found;
    }

    private void Add(FinanceExpenseWarningCode code, int? line, string detail, string of = null) => found.Add(new() { Key = $"{code}:{line}:{of}", Code = code, Line = line, Detail = detail });

    /// <summary>Documents that count: sent or approved, and not reversed.</summary>
    private IQueryable<FinanceExpenseLine> Others(FinanceExpenseDocument document) => db.FinanceExpenseLines.AsNoTracking()
        .Where(line => line.CompanyId == company.Id && line.DocumentId != document.Id && (line.Document.Status == FinanceExpenseStatus.Submitted || line.Document.Status == FinanceExpenseStatus.Approved));

    /// <summary>The same receipt file, the same receipt number of one shop, or the same day, amount and currency: in this document or in another, of any person.</summary>
    private async Task Twice(FinanceExpenseDocument document)
    {
        var prints = document.Lines.Select(line => line.Receipt?.Fingerprint).Append(document.Receipt?.Fingerprint).OfType<string>().Distinct().ToList();
        var numbers = document.Lines.Where(HasNumber).Select(line => line.ReceiptNumber.ToLower()).Distinct().ToList();
        var days = document.Lines.Select(line => line.Date).Distinct().ToList();
        var others = await Others(document).Where(line => line.Receipt != null && prints.Contains(line.Receipt.Fingerprint) || line.Document.Receipt != null && prints.Contains(line.Document.Receipt.Fingerprint)
                || line.ReceiptNumber != null && numbers.Contains(line.ReceiptNumber.ToLower()) || days.Contains(line.Date))
            .Include(line => line.Receipt).Include(line => line.Document).ThenInclude(other => other.Receipt).OrderBy(line => line.Document.CreatedAt).ThenBy(line => line.Order).ToListAsync();
        // A bill with many lines has one file, so it is compared once.
        if (document.Receipt?.Fingerprint is { } bill && others.FirstOrDefault(line => line.Receipt?.Fingerprint == bill || line.Document.Receipt?.Fingerprint == bill) is { } copy)
            Add(FinanceExpenseWarningCode.PossibleDuplicate, null, $"The same file is on {FinanceExpenseDocument.NumberOf(copy.Document.Kind, copy.Document.Number)}.", copy.DocumentId.ToString());
        if (document.Kind == FinanceExpenseKind.ServiceBill) return;
        foreach (var line in document.Lines)
            foreach (var other in others.Concat(document.Lines.Where(item => item.Order < line.Order)))
            {
                var print = line.Receipt?.Fingerprint;
                var why = print is not null && (other.Receipt?.Fingerprint == print || other.DocumentId != document.Id && other.Document.Receipt?.Fingerprint == print) ? "the same receipt file"
                    : HasNumber(line) && HasNumber(other) && Same(line.ReceiptNumber, other.ReceiptNumber) && Same(line.Merchant, other.Merchant) ? "the same receipt number"
                    : line.AllowanceId is null && other.AllowanceId is null && (line.Date, line.Amount, line.CurrencyId) == (other.Date, other.Amount, other.CurrencyId) ? "the same day and amount" : null;
                if (why is null) continue;
                var where = other.DocumentId == document.Id ? $"line {other.Order} of this document" : $"{FinanceExpenseDocument.NumberOf(other.Document.Kind, other.Document.Number)}, line {other.Order}";
                Add(FinanceExpenseWarningCode.PossibleDuplicate, line.Order, $"It has {why} as {where}.", other.Id.ToString());
            }
    }

    private static bool HasNumber(FinanceExpenseLine line) => !string.IsNullOrEmpty(line.ReceiptNumber) && !string.IsNullOrEmpty(line.Merchant);
    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    private async Task Receipts(FinanceExpenseDocument document, FinanceExpenseSettings rules, DateOnly today)
    {
        foreach (var line in document.Lines.Where(line => line.ReceiptId is null && line.AllowanceId is null))
            if (await Worth(line.Amount, line.CurrencyId, line.Date, today) is not { } worth || worth >= rules.ReceiptFrom)
                Add(FinanceExpenseWarningCode.NoReceipt, line.Order, $"No receipt. Reason given: {line.NoReceiptReason ?? "none"}.");
    }

    private async Task Limits(FinanceExpenseDocument document, FinanceExpenseSettings rules, DateOnly today)
    {
        foreach (var line in document.Lines.Where(line => rules.LimitOf(line.CategoryId) is not null))
        {
            if (await Worth(line.Amount, line.CurrencyId, line.Date, today) is not { } worth) { Unchecked(line.Order); continue; }
            if (rules.LimitOf(line.CategoryId)!.One is { } item && worth > item)
                Add(FinanceExpenseWarningCode.AboveItemLimit, line.Order, $"{line.Category.Name} is at most {item:#,##0.00} each. This is {worth:#,##0.00}, both in the ledger currency.");
        }
        if (document.EmployeeId is not { } person) return;
        foreach (var group in document.Lines.Where(line => rules.LimitOf(line.CategoryId)?.Month is not null).GroupBy(line => (line.CategoryId, line.Date.Year, line.Date.Month)))
        {
            var first = new DateOnly(group.Key.Year, group.Key.Month, 1);
            var end = first.AddMonths(1);
            var before = await Others(document).Where(line => line.Document.EmployeeId == person && line.CategoryId == group.Key.CategoryId && line.Date >= first && line.Date < end).ToListAsync();
            var sum = 0m;
            foreach (var line in before.Concat(group)) sum += await Worth(line.Amount, line.CurrencyId, line.Date, today) ?? 0;
            var category = group.First().Category;
            var most = rules.LimitOf(category.Id)!.Month;
            if (sum > most) Add(FinanceExpenseWarningCode.AboveMonthLimit, null, $"{category.Name} is at most {most:#,##0.00} a month for one person. {first:MMMM yyyy} comes to {sum:#,##0.00}, both in the ledger currency.", $"{category.Id}:{first:yyyyMM}");
        }
    }

    private void Unchecked(int? line)
    {
        if (found.All(item => (item.Code, item.Line) != (FinanceExpenseWarningCode.LimitNotChecked, line)))
            Add(FinanceExpenseWarningCode.LimitNotChecked, line, "There is no approved exchange rate for this currency, so ORYX could not compare it with the limits.");
    }

    private async Task Overlaps(FinanceExpenseDocument document)
    {
        var trips = document.Lines.Where(line => line.AllowanceId is not null).ToList();
        if (trips.Count == 0) return;
        var others = await Others(document).Where(line => line.Document.EmployeeId == document.EmployeeId && line.AllowanceId != null).Include(line => line.Document).ToListAsync();
        foreach (var line in trips)
            foreach (var other in others.Concat(trips.Where(item => item.Order < line.Order)).Where(other => other.Date <= (line.ToDate ?? line.Date) && line.Date <= (other.ToDate ?? other.Date)))
                Add(FinanceExpenseWarningCode.AllowanceOverlaps, line.Order, other.DocumentId == document.Id ? $"These days overlap with line {other.Order}."
                    : $"This person already claimed an allowance for some of these days on {FinanceExpenseDocument.NumberOf(other.Document.Kind, other.Document.Number)}.", other.Id.ToString());
    }

    private async Task Memo(FinanceExpenseDocument document)
    {
        if (document.ServiceMemoId is not { } id) return;
        var memo = await db.ServiceMemos.AsNoTracking().IgnoreAutoIncludes().Where(item => item.Id == id)
            .Select(item => new { item.MemoNumber, Agreed = item.AgreedServiceCharge + item.AgreedMaterialsCost, item.ServiceQuotation.CurrencyId }).FirstOrDefaultAsync();
        if (memo is null) return;
        var billed = await Others(document).Where(line => line.Document.ServiceMemoId == id).Select(line => new { line.CurrencyId, line.Amount }).ToListAsync();
        if (document.Lines.Select(line => line.CurrencyId).Concat(billed.Select(line => line.CurrencyId)).Any(currency => currency != memo.CurrencyId))
        {
            Add(FinanceExpenseWarningCode.LimitNotChecked, null, $"The bill is in another currency than memo {memo.MemoNumber}, so ORYX could not compare it with the agreed price.");
            return;
        }
        var total = document.Lines.Sum(line => line.Amount) + billed.Sum(line => line.Amount);
        if (total > memo.Agreed) Add(FinanceExpenseWarningCode.AboveAgreedPrice, null, $"Memo {memo.MemoNumber} agreed {memo.Agreed:#,##0.00}. With this bill it comes to {total:#,##0.00}.");
    }

    private async Task Advance(FinanceExpenseDocument document, FinanceExpenseSettings rules, DateOnly today)
    {
        if (rules.AdvanceLimit is { } limit)
        {
            if (await Worth(document.Amount!.Value, document.CurrencyId!.Value, document.Date, today) is not { } worth) Unchecked(null);
            else if (worth > limit) Add(FinanceExpenseWarningCode.AboveAdvanceLimit, null, $"An advance is at most {limit:#,##0.00}. This is {worth:#,##0.00}, both in the ledger currency.");
        }
        var others = await db.FinanceExpenseDocuments.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Id != document.Id && item.Kind == FinanceExpenseKind.Advance
            && item.EmployeeId == document.EmployeeId && (item.Status == FinanceExpenseStatus.Submitted || item.Status == FinanceExpenseStatus.Approved)).OrderBy(item => item.Number).ToListAsync();
        foreach (var other in others)
        {
            if (await FinanceExpensePosting.Advance(db, company.Id, other.Id) is { Open: 0 }) continue;
            var name = FinanceExpenseDocument.NumberOf(other.Kind, other.Number);
            if (other.PaidOn is not null && other.DueDate < today) Add(FinanceExpenseWarningCode.AdvanceLate, null, $"{name} should have been accounted for by {other.DueDate:d MMMM yyyy}.", other.Id.ToString());
            else Add(FinanceExpenseWarningCode.AdvanceStillOpen, null, $"{name} of the same person is still open.", other.Id.ToString());
        }
    }

    /// <summary>A project that ends as an asset although it cost less than the company keeps assets for.</summary>
    private async Task Small(FinanceExpenseDocument document, FinanceExpenseSettings rules)
    {
        if (rules.AssetFrom is not { } from || document.ProjectId is not { } id) return;
        if (!await db.FinanceAccounts.AnyAsync(item => item.Id == document.AccountId && item.Type == FinanceAccountType.Asset)) return;
        var project = await db.FinanceProjects.AsNoTracking().SingleAsync(item => item.Id == id);
        if (project.CapitalAccountId is not { } account) return;
        var worth = await FinanceExpensePosting.CapitalOf(db, id, account);
        if (worth < from) Add(FinanceExpenseWarningCode.BelowAssetAmount, null, $"The asset is worth {worth:#,##0.00}. The company keeps assets from {from:#,##0.00}, both in the ledger currency. Below that it is usually an expense.");
    }

    private async Task Budgets(FinanceExpenseDocument document, DateOnly today)
    {
        foreach (var group in document.Lines.Where(line => line.Project?.Budget is not null).GroupBy(line => line.ProjectId!.Value))
        {
            var project = group.First().Project;
            // What waits for the books counts too, or two bills could each fit and be too much together.
            var waiting = await Others(document).Where(line => line.ProjectId == group.Key && !db.FinanceEvents.Any(fact => fact.CompanyId == company.Id && fact.SourceKey == "expense:" + line.DocumentId.ToString() && fact.Status == FinanceEventStatus.Posted)).ToListAsync();
            var sum = (project.SpentBefore ?? 0) + await FinanceProjects.CostOf(db, group.Key);
            foreach (var line in waiting.Concat(group))
            {
                if (await Worth(line.Amount, line.CurrencyId, line.Date, today) is not { } worth) { Unchecked(line.DocumentId == document.Id ? line.Order : null); continue; }
                sum += worth;
            }
            if (sum > project.Budget) Add(FinanceExpenseWarningCode.AboveProjectBudget, null, $"The budget of project {project.Code} is {project.Budget:#,##0.00}. With this document it comes to {sum:#,##0.00}, both in the ledger currency.", project.Id.ToString());
        }
    }

    /// <summary>In the ledger currency, at the rate of the day of the cost or else of today. Null when there is no rate.</summary>
    private async Task<decimal?> Worth(decimal amount, Guid currency, DateOnly date, DateOnly today)
    {
        foreach (var day in new[] { date, today })
            if (await ledger.RateOn(company, currency, day) is { IsSuccess: true } rate) return FinanceLedgerService.InLedger(amount, currency, rate.Value.Rate, company.LedgerDecimals);
        return null;
    }
}
