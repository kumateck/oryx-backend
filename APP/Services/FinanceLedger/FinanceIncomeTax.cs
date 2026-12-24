using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The income tax calculation of a year: current tax, levies on profit, and deferred tax. ORYX prepares it from the books and what a person
/// adds; another person approves it, and its entry is posted then. It does not decide the law. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceIncomeTax(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private static readonly Error NoPaper = Error.NotFound("FinanceLedger.IncomeTax", "The income tax calculation was not found.");
    private static Error Wrong(string why) => Error.Validation("FinanceLedger.IncomeTax", why);

    private sealed record Worked(FinanceIncomeTaxResult Result, DateOnly From, List<string> WithoutLabel, List<(Guid Id, Guid Account, decimal Ledger)> Certificates, FinanceIncomeTaxResult Before);

    public async Task<Result<List<FinanceIncomeTaxPaperDto>>> List(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var papers = await db.FinanceIncomeTaxPapers.AsNoTracking().Include(item => item.Entry).Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => item.CompanyId == companyId)
            .OrderByDescending(item => item.ToDate).ThenByDescending(item => item.CreatedAt).ToListAsync();
        var list = new List<FinanceIncomeTaxPaperDto>();
        foreach (var paper in papers)
        {
            // Only one that can still be decided, or the newest approved one, can be out of date in a way that matters.
            var profit = paper.Status == FinanceDecision.Rejected ? null : await Profit(companyId, paper.FromDate, paper.ToDate);
            list.Add(new()
            {
                Id = paper.Id, Notice = FinanceTaxCodes.Notice, Kind = paper.Kind, FromDate = paper.FromDate, ToDate = paper.ToDate, Input = paper.Input, Result = paper.Result, Status = paper.Status,
                Entry = paper.Entry is null ? null : new() { Id = paper.Entry.Id, Number = paper.Entry.Number, Status = paper.Entry.Status },
                OutOfDate = profit is not null && (profit.Before != paper.Result.ProfitBeforeTax - (paper.Kind == FinanceIncomeTaxKind.Estimate ? paper.Input.ExpectedProfit : 0) || profit.LeftOut != paper.Result.LeftOut),
                AccountsWithoutLabel = profit?.WithoutLabel ?? [], CreatedById = paper.CreatedById, CreatedBy = $"{paper.CreatedBy.FirstName} {paper.CreatedBy.LastName}",
                DecidedBy = paper.DecidedBy is null ? null : $"{paper.DecidedBy.FirstName} {paper.DecidedBy.LastName}", DecisionReason = paper.DecisionReason,
            });
        }
        return list;
    }

    public Task<Result<Guid>> Prepare(Guid companyId, PrepareFinanceIncomeTaxRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceIncomeTax, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceIncomeTaxPapers.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            if (!Enum.IsDefined(request.Kind)) return Wrong("Choose an estimate or the calculation itself.");
            if (await db.FinanceIncomeTaxPapers.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.IncomeTaxWaiting", "A calculation is already waiting for approval. Decide it first.");
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var worked = await Work(company, request.Kind, request.ToDate, request.Input ?? new());
            if (worked.IsFailure) return worked.Error;
            var paper = new FinanceIncomeTaxPaper
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Kind = request.Kind, FromDate = worked.Value.From, ToDate = request.ToDate, Input = request.Input ?? new(), Result = worked.Value.Result,
                CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            if (request.Kind == FinanceIncomeTaxKind.Final)
            {
                var entry = await Entry(company, paper, worked.Value, actor);
                if (entry.IsFailure) return entry.Error;
                if (entry.Value is not null) { db.FinanceEntries.Add(entry.Value); paper.EntryId = entry.Value.Id; await db.SaveChangesAsync(); }
            }
            db.FinanceIncomeTaxPapers.Add(paper);
            await db.SaveChangesAsync();
            return paper.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceIncomeTax : PermissionKeys.CanRejectFinanceIncomeTax, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var paper = await db.FinanceIncomeTaxPapers.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (paper is null) return NoPaper;
            if (paper.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This calculation is already decided.");
            var entry = paper.EntryId is { } entryId ? await db.FinanceEntries.SingleAsync(item => item.Id == entryId) : null;
            if (decision == FinanceDecision.Approved)
            {
                if (paper.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a calculation you prepared.");
                var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
                var worked = await Work(company, paper.Kind, paper.ToDate, paper.Input);
                if (worked.IsFailure) return worked.Error;
                if (JsonSerializer.Serialize(worked.Value.Result) != JsonSerializer.Serialize(paper.Result))
                    return Error.Conflict("FinanceLedger.IncomeTaxOutOfDate", "The books or the rates changed since this was prepared. Reject it and prepare it again.");
                if (paper.Kind == FinanceIncomeTaxKind.Final && worked.Value.WithoutLabel.Count > 0)
                    return Error.Conflict("FinanceLedger.IncomeTaxLabels", $"Decide how tax treats these accounts first: {string.Join(", ", worked.Value.WithoutLabel.Take(5))}{(worked.Value.WithoutLabel.Count > 5 ? $" and {worked.Value.WithoutLabel.Count - 5} more" : "")}.");
                if (entry is not null)
                {
                    var posted = await ledger.PostWaiting(companyId, entry, actor);
                    if (posted.IsFailure) return posted.Error;
                    db.FinanceTaxReturnLines.AddRange(worked.Value.Certificates.Select(item => new FinanceTaxReturnLine { Id = Guid.NewGuid(), CompanyId = companyId, PaperId = paper.Id, TaxLineId = item.Id }));
                    await db.SaveChangesAsync();
                }
            }
            else if (entry is not null) (entry.Status, entry.DecidedAt, entry.DecidedById, entry.DecisionReason) = (FinanceEntryStatus.Rejected, DateTime.UtcNow, actor, reason);
            (paper.Status, paper.DecidedAt, paper.DecidedById, paper.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return paper.Id;
        });

    private sealed record BookProfit(decimal Before, decimal LeftOut, List<string> WithoutLabel);

    /// <summary>The profit before income tax in the books, what the labels leave out, and the accounts nobody decided about.</summary>
    private async Task<BookProfit> Profit(Guid companyId, DateOnly from, DateOnly to)
    {
        var rows = await db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date >= from && line.Entry.Date <= to
                && (line.Account.Type == FinanceAccountType.Income || line.Account.Type == FinanceAccountType.Expense) && line.Account.Group != FinanceStatementGroup.IncomeTax)
            .GroupBy(line => new { line.AccountId, line.Account.Number, line.Account.Name }).Select(group => new { group.Key, Result = group.Sum(line => line.Credit - line.Debit) }).ToListAsync();
        var labels = await db.FinanceTaxAccountLabels.AsNoTracking().Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.AccountId, item => item.Label);
        return new(rows.Sum(item => item.Result), -rows.Where(item => labels.GetValueOrDefault(item.Key.AccountId) == FinanceTaxLabel.LeftOut).Sum(item => item.Result),
            rows.Where(item => !labels.ContainsKey(item.Key.AccountId)).Select(item => $"{item.Key.Number} {item.Key.Name}").Order(StringComparer.Ordinal).ToList());
    }

    private async Task<Result<Worked>> Work(FinanceCompany company, FinanceIncomeTaxKind kind, DateOnly to, FinanceIncomeTaxInput input)
    {
        var period = await db.FinancePeriods.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == company.Id && item.StartDate <= to && item.EndDate >= to);
        if (period is null || period.EndDate != to) return Wrong("Choose the last day of a month of the company's financial year.");
        var from = await db.FinancePeriods.Where(item => item.CompanyId == company.Id && item.Year == period.Year).MinAsync(item => item.StartDate);
        if (kind == FinanceIncomeTaxKind.Final && input.ExpectedProfit != 0) return Wrong("Only an estimate can count profit that is still expected.");
        decimal Round(decimal amount) => Math.Round(amount, company.LedgerDecimals, MidpointRounding.AwayFromZero);
        if (input.Adjustments.Any(item => string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Reason) || Round(item.Amount) != item.Amount)) return Wrong("Every adjustment needs a name, an amount and a reason.");
        if (input.Shares.Any(item => string.IsNullOrWhiteSpace(item.Proof) || item.Amount <= 0 || Round(item.Amount) != item.Amount)) return Wrong("Income at another rate needs an amount above zero and its proof. Without proof it stays at the general rate.");
        if (input.Differences.Any(item => string.IsNullOrWhiteSpace(item.Name))) return Wrong("Name every difference between the books and tax.");
        var pack = (await FinanceTaxCodes.Pack(db, company.Id))?.IncomeTax;

        var books = await Profit(company.Id, from, to);
        var result = new FinanceIncomeTaxResult { ProfitBeforeTax = books.Before + input.ExpectedProfit, LeftOut = books.LeftOut, Adjustments = input.Adjustments.Sum(item => item.Amount) };
        var income = result.ProfitBeforeTax + result.LeftOut + result.Adjustments;
        foreach (var loss in input.Losses)
        {
            if (loss.Used <= 0 || loss.Used > loss.Available || loss.Year >= period.Year) return Wrong("A loss is from an earlier year, and no more than is available can be used.");
            if (pack is null) return Wrong("The country pack does not say how long a loss can be used. Ask your tax adviser.");
            if (loss.Year + pack.LossYears < period.Year) return Wrong($"The loss of {loss.Year} could be used until {loss.Year + pack.LossYears}.");
        }
        if (input.Losses.DistinctBy(item => item.Year).Count() != input.Losses.Count) return Wrong("Give each loss year once.");
        result.LossesUsed = input.Losses.Sum(item => item.Used);
        if (result.LossesUsed > Math.Max(0, income)) return Wrong("More losses are used than there is income.");
        result.Chargeable = income - result.LossesUsed;

        var general = await ProfitCode(company.Id, input.GeneralCode, to);
        if (general.IsFailure) return general.Error;
        var shared = input.Shares.Sum(item => item.Amount);
        if (shared > Math.Max(0, result.Chargeable)) return Wrong("The parts at another rate are more than the income for tax.");
        var parts = new List<(FinanceTaxCode Code, decimal Amount)> { (general.Value, Math.Max(0, result.Chargeable) - shared) };
        foreach (var share in input.Shares)
        {
            var code = await ProfitCode(company.Id, share.Code, to);
            if (code.IsFailure) return code.Error;
            parts.Add((code.Value, share.Amount));
        }
        result.Taxes = parts.Where(item => item.Amount > 0).SelectMany(item => item.Code.Parts.Select(part => new FinanceIncomeTaxLine { Name = $"{item.Code.Name}: {part.Name}", Base = item.Amount, Rate = part.Rate, Amount = Round(item.Amount * part.Rate!.Value / 100) })).ToList();
        result.IncomeTax = result.Taxes.Sum(item => item.Amount);
        foreach (var name in input.LevyCodes.Distinct())
        {
            var code = await ProfitCode(company.Id, name, to);
            if (code.IsFailure) return code.Error;
            var value = Math.Max(0, result.ProfitBeforeTax);
            result.Levies.AddRange(code.Value.Parts.Select(part => new FinanceIncomeTaxLine { Name = part.Name, Base = value, Rate = part.Rate, Amount = Round(value * part.Rate!.Value / 100) }));
        }
        result.Levy = result.Levies.Sum(item => item.Amount);

        if (company.TaxCurrencyId is not { } taxCurrency) return Error.Conflict("FinanceLedger.TaxCurrency", "Choose the tax currency in the company settings first.");
        var rate = await ledger.RateOn(company, taxCurrency, to);
        if (rate.IsFailure) return rate.Error;
        result.IncomeTaxInTaxCurrency = InTax(company, rate.Value.Rate, result.IncomeTax);

        // Everything posted on the year so far, so a later calculation posts only what changed.
        var before = (await db.FinanceIncomeTaxPapers.AsNoTracking().Where(item => item.CompanyId == company.Id && item.FromDate == from && item.Kind == FinanceIncomeTaxKind.Final && item.Status == FinanceDecision.Approved).ToListAsync())
            .MaxBy(item => item.DecidedAt)?.Result;
        result.AlreadyPosted = (before?.IncomeTax ?? 0) + (before?.Levy ?? 0);
        result.DeferredBefore = -await Balance(company.Id, FinanceAccountRole.DeferredTax, to);
        if (input.Differences.Count > 0 || result.DeferredBefore != 0)
        {
            // A rate that is law on the last day is used for deferred tax, also when it starts later.
            var name = string.IsNullOrWhiteSpace(input.DeferredCode) ? input.GeneralCode : input.DeferredCode;
            var law = await db.FinanceTaxCodes.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Code == name && item.Kind == FinanceTaxKind.Profit && item.Status == FinanceDecision.Approved)
                .OrderByDescending(item => item.FromDate).ThenByDescending(item => item.Version).FirstOrDefaultAsync();
            if (law is null) return Error.Conflict("FinanceLedger.TaxCode", $"There is no approved tax code {name} for deferred tax.");
            var percent = law.Parts.Sum(item => item.Rate!.Value);
            result.Deferred = input.Differences.Select(item =>
            {
                var tax = item.InTaxCurrency ? InLedger(taxCurrency, rate.Value.Rate, item.TaxValue) : item.TaxValue;
                var difference = item.Liability ? tax - item.BookValue : item.BookValue - tax;
                return new FinanceIncomeTaxLine { Name = item.Name, Base = Round(difference), Rate = percent, Amount = Round(difference * percent / 100) };
            }).ToList();
            result.DeferredTax = result.Deferred.Sum(item => item.Amount);
            if (result.DeferredTax < 0 && string.IsNullOrWhiteSpace(input.DeferredAssetReason)) return Wrong("Deferred tax is an asset here. Write why enough profit is probable to use it, or leave it out.");
        }

        var certificates = (await db.FinanceTaxLines.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Code.Kind == FinanceTaxKind.WithheldByCustomer && item.Code.Return == null && item.EntryLineId != null
                && item.Entry.Status == FinanceEntryStatus.Posted && item.Entry.Date <= to && !db.FinanceTaxReturnLines.Any(taken => taken.TaxLineId == item.Id))
            .Select(item => new { item.Id, item.EntryLine.AccountId, item.LedgerAmount, Proven = item.Evidence != null }).ToListAsync());
        result.ProvenCertificates = certificates.Where(item => item.Proven).Sum(item => item.LedgerAmount);
        result.UnprovenCertificates = certificates.Where(item => !item.Proven).Sum(item => item.LedgerAmount);
        result.PaidInAdvance = await Balance(company.Id, FinanceAccountRole.IncomeTaxPaidInAdvance, to);
        result.StillToPay = result.IncomeTax - (before?.IncomeTax ?? 0) - result.PaidInAdvance - result.ProvenCertificates;
        result.WhyNotGeneralRate = Why(input, result, general.Value.Parts.Sum(item => item.Rate!.Value), Round);
        return new Worked(result, from, books.WithoutLabel, certificates.Where(item => item.Proven).Select(item => (item.Id, item.AccountId, item.LedgerAmount)).ToList(), before);
    }

    /// <summary>From profit at the general rate to the income tax charge of the year, levy apart.</summary>
    private static List<FinanceIncomeTaxLine> Why(FinanceIncomeTaxInput input, FinanceIncomeTaxResult result, decimal general, Func<decimal, decimal> round)
    {
        FinanceIncomeTaxLine Line(string name, decimal value) => new() { Name = name, Base = value, Rate = general, Amount = round(value * general / 100) };
        var lines = new List<FinanceIncomeTaxLine> { Line("Profit before tax at the general rate", result.ProfitBeforeTax) };
        lines.AddRange(input.Adjustments.Where(item => item.Permanent).Select(item => Line(item.Name, item.Amount)));
        if (input.Shares.Sum(item => item.Amount) is var shared && shared > 0)
            lines.Add(new() { Name = "Income at other rates", Base = shared, Amount = result.IncomeTax - round(Math.Max(0, result.Chargeable) * general / 100) });
        if (result.LossesUsed > 0) lines.Add(Line("Losses of earlier years", -result.LossesUsed));
        var charge = result.IncomeTax + result.DeferredTax - result.DeferredBefore;
        if (charge - lines.Sum(item => item.Amount) is var rest && rest != 0) lines.Add(new() { Name = "Other differences", Amount = rest });
        lines.Add(new() { Name = "Income tax charge", Amount = charge });
        return lines;
    }

    private async Task<Result<FinanceTaxCode>> ProfitCode(Guid companyId, string code, DateOnly date)
    {
        var found = await FinanceTaxCodes.On(db, companyId, code, date);
        return found.IsFailure || found.Value.Kind == FinanceTaxKind.Profit ? found : Wrong($"{code} is not a tax on profit.");
    }

    private Task<decimal> Balance(Guid companyId, FinanceAccountRole role, DateOnly to) => db.FinanceEntryLines.AsNoTracking()
        .Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= to && line.Account.Role == role).SumAsync(line => line.Debit - line.Credit);

    /// <summary>Not rounded to the ledger decimals: only the tax worked out from it is.</summary>
    private static decimal InLedger(Guid taxCurrency, FinanceRate rate, decimal amount) => amount == 0 ? 0 : Math.Sign(amount) * FinanceLedgerService.InLedger(Math.Abs(amount), taxCurrency, rate, 10);

    private static decimal InTax(FinanceCompany company, FinanceRate rate, decimal amount) =>
        new FinanceTaxRates(company, company.LedgerCurrencyId, company.TaxCurrencyId!.Value, null, rate).InTax(amount);

    /// <summary>The entry of a calculation: the charge of the year less what was posted, what was paid already, and the rest as a debt in the tax currency.</summary>
    private async Task<Result<FinanceEntry>> Entry(FinanceCompany company, FinanceIncomeTaxPaper paper, Worked worked, Guid actor)
    {
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Role != null).ToDictionaryAsync(item => item.Role!.Value, item => item.Id);
        var (result, before) = (worked.Result, worked.Before);
        var lines = new List<CreateFinanceEntryLineRequest>();
        FinanceAccountRole? missing = null;
        void Add(Guid account, decimal signed, string note, Guid? currency = null, decimal? amount = null, Guid? rate = null)
        {
            if (signed != 0) lines.Add(new FinanceSettledLine { AccountId = account, Side = signed > 0 ? FinanceSide.Debit : FinanceSide.Credit, CurrencyId = currency ?? company.LedgerCurrencyId, Amount = Math.Abs(amount ?? signed), Ledger = Math.Abs(signed), RateId = rate, Note = note });
        }
        void On(FinanceAccountRole role, decimal signed, string note)
        {
            if (signed != 0 && !accounts.ContainsKey(role)) missing ??= role; else if (signed != 0) Add(accounts[role], signed, note);
        }
        var (current, levy, deferred) = (result.IncomeTax - (before?.IncomeTax ?? 0), result.Levy - (before?.Levy ?? 0), result.DeferredTax - result.DeferredBefore);
        On(FinanceAccountRole.IncomeTaxExpense, current, "Income tax of the year");
        On(FinanceAccountRole.IncomeTaxExpense, levy, "Levies on profit");
        On(FinanceAccountRole.IncomeTaxExpense, deferred, "Deferred tax");
        On(FinanceAccountRole.DeferredTax, -deferred, "Deferred tax");
        On(FinanceAccountRole.IncomeTaxPaidInAdvance, -result.PaidInAdvance, "Paid during the year");
        foreach (var held in worked.Certificates.GroupBy(item => item.Account)) Add(held.Key, -held.Sum(item => item.Ledger), "Kept back by customers, with certificate");
        var owed = current + levy - result.PaidInAdvance - result.ProvenCertificates;
        if (owed != 0 && !accounts.ContainsKey(FinanceAccountRole.IncomeTaxPayable)) missing ??= FinanceAccountRole.IncomeTaxPayable;
        if (missing is { } role) return Error.Conflict("FinanceLedger.Role", $"No open account is set for {FinanceEventTypes.Words(role)}.");
        if (owed != 0)
        {
            var rate = await ledger.RateOn(company, company.TaxCurrencyId!.Value, paper.ToDate);
            if (rate.IsFailure) return rate.Error;
            var amount = Math.Sign(owed) * InTax(company, rate.Value.Rate, Math.Abs(owed));
            Add(accounts[FinanceAccountRole.IncomeTaxPayable], -owed, "Still to pay", company.TaxCurrencyId, amount == 0 ? owed : amount, rate.Value.Rate?.Id);
        }
        if (lines.Count == 0) return (FinanceEntry)null;
        return await ledger.Compose(company.Id, Guid.NewGuid(), paper.ToDate, $"Income tax for {paper.FromDate:MMMM yyyy} to {paper.ToDate:MMMM yyyy}", lines, actor);
    }

    public async Task<Result<List<FinanceTaxAccountLabelDto>>> Labels(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && (item.Type == FinanceAccountType.Income || item.Type == FinanceAccountType.Expense) && item.Group != FinanceStatementGroup.IncomeTax)
            .Select(item => new FinanceTaxAccountLabelDto { AccountId = item.Id, Number = item.Number, Name = item.Name, Type = item.Type, Label = db.FinanceTaxAccountLabels.Where(label => label.AccountId == item.Id).Select(label => (FinanceTaxLabel?)label.Label).FirstOrDefault() }).ToListAsync();
        return accounts.OrderBy(item => item.Number, StringComparer.Ordinal).ToList();
    }

    public Task<Result<Guid>> SetLabel(Guid companyId, Guid accountId, SetFinanceTaxAccountLabelRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceTaxAccountLabels, actor, companyId, async () =>
        {
            if (!Enum.IsDefined(request.Label)) return Wrong("Choose how tax treats the account.");
            if (!await db.FinanceAccounts.AnyAsync(item => item.Id == accountId && item.CompanyId == companyId && (item.Type == FinanceAccountType.Income || item.Type == FinanceAccountType.Expense))) return FinanceLedgerSetupService.NoAccount;
            var label = await db.FinanceTaxAccountLabels.FirstOrDefaultAsync(item => item.AccountId == accountId);
            if (label is null) db.FinanceTaxAccountLabels.Add(label = new() { Id = Guid.NewGuid(), CompanyId = companyId, AccountId = accountId });
            (label.Label, label.UpdatedAt, label.UpdatedById) = (request.Label, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return accountId;
        });
}
