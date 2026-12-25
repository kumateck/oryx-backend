using System.Globalization;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The versions of a company's yearly budget and its forecasts: prepared by one person, approved by another, and never
/// changed after that. A transfer moves budget between two accounts or cost centres. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceBudgets(ApplicationDbContext db)
{
    private const int MostLines = 5000;
    private const decimal Largest = 1_000_000_000_000m;
    private static readonly Error NoBudget = Error.NotFound("FinanceLedger.Budget", "The budget was not found.");
    private static readonly Error NoRequest = Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
    private static readonly Error NoLines = Error.Validation("FinanceLedger.BudgetLines", $"A budget has from 1 to {MostLines} lines.");
    private static readonly Error Edited = Error.Conflict("FinanceLedger.Changed", "Someone changed this budget. Refresh and try again.");

    public async Task<Result<Paginateable<List<FinanceBudgetSummaryDto>>>> List(Guid companyId, int? year, FinanceBudgetKind? kind, FinanceBudgetStatus? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var found = await FinanceLedgerPages.Of(Headers().Where(item => item.CompanyId == companyId && (year == null || item.Year == year) && (kind == null || item.Kind == kind) && (status == null || item.Status == status))
            .OrderByDescending(item => item.Year).ThenByDescending(item => item.Number), page, pageSize);
        var ids = found.Data.Select(item => item.Id).ToList();
        // The twelve amounts of a line are one value in the database, so they are added up here.
        var lines = (await db.FinanceBudgetLines.AsNoTracking().Where(line => ids.Contains(line.BudgetId)).Select(line => new { line.BudgetId, line.Account.Type, line.Months }).ToListAsync()).ToLookup(line => line.BudgetId);
        var current = new HashSet<Guid>();
        foreach (var shown in found.Data.Select(item => item.Year).Distinct())
            foreach (var version in new[] { await Current(db, companyId, shown), await Newest(db, companyId, shown, forecast: true) }) if (version is not null) current.Add(version.Id);
        return new Paginateable<List<FinanceBudgetSummaryDto>>
        {
            PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
            Data = found.Data.Select(item =>
            {
                var row = Fill(new FinanceBudgetSummaryDto(), item);
                (row.IsCurrent, row.Income, row.Costs) = (current.Contains(item.Id), lines[item.Id].Where(line => line.Type == FinanceAccountType.Income).Sum(line => line.Months.Sum()), lines[item.Id].Where(line => line.Type != FinanceAccountType.Income).Sum(line => line.Months.Sum()));
                return row;
            }).ToList(),
        };
    }

    public async Task<Result<FinanceBudgetDto>> Budget(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var budget = await Headers().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (budget is null) return NoBudget;
        var years = await FinanceBudgetYears.Of(db, companyId);
        var based = budget.BasedOnId is null ? null : await db.FinanceBudgets.AsNoTracking().Where(item => item.Id == budget.BasedOnId).Select(item => new FinanceBudgetLinkDto { Id = item.Id, Number = item.Number, Name = item.Name }).FirstOrDefaultAsync();
        var dto = Fill(new FinanceBudgetDto(), budget);
        (dto.StartDate, dto.BasedOn) = (years.Start(budget.Year), based);
        dto.Currency = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync();
        dto.OwnWork = await NeedsAnother(budget, actor);
        dto.IsCurrent = (budget.Kind == FinanceBudgetKind.Forecast ? await Newest(db, companyId, budget.Year, forecast: true) : await Current(db, companyId, budget.Year))?.Id == id;
        dto.Lines = await Shown(id);
        var before = based is null ? null : await Shown(based.Id);
        var totals = before?.ToDictionary(item => (item.AccountId, item.CostCentreId), item => item.Total);
        foreach (var line in dto.Lines) line.Before = totals?.GetValueOrDefault((line.AccountId, line.CostCentreId));
        // A transfer has no lines until it is approved, so nothing is missing from it. A forecast is not a change of the budget.
        if (before is not null && budget.Kind == FinanceBudgetKind.Revision)
            dto.Removed = before.ExceptBy(dto.Lines.Select(line => (line.AccountId, line.CostCentreId)), item => (item.AccountId, item.CostCentreId)).ToList();
        (dto.Income, dto.Costs) = (dto.Lines.Where(line => line.AccountType == FinanceAccountType.Income).Sum(line => line.Total), dto.Lines.Where(line => line.AccountType != FinanceAccountType.Income).Sum(line => line.Total));
        foreach (var move in budget.Moves)
            dto.Moves.Add(new() { From = await Place(move.FromAccountId, move.FromCostCentreId), To = await Place(move.ToAccountId, move.ToCostCentreId), Months = move.Months, Total = move.Months.Sum() });
        return dto;
    }

    private async Task<List<FinanceBudgetLineDto>> Shown(Guid id)
    {
        var lines = await db.FinanceBudgetLines.AsNoTracking().Where(line => line.BudgetId == id).Select(line => new FinanceBudgetLineDto
        {
            Id = line.Id, AccountId = line.AccountId, AccountNumber = line.Account.Number, AccountName = line.Account.Name, AccountType = line.Account.Type,
            CostCentreId = line.CostCentreId, CostCentreCode = line.CostCentre == null ? null : line.CostCentre.Code, CostCentreName = line.CostCentre == null ? null : line.CostCentre.Name, Months = line.Months,
        }).ToListAsync();
        foreach (var line in lines) line.Total = line.Months.Sum();
        return lines.OrderBy(line => line.AccountType == FinanceAccountType.Income ? 0 : 1).ThenBy(line => line.AccountNumber, StringComparer.Ordinal).ThenBy(line => line.CostCentreCode, StringComparer.Ordinal).ToList();
    }

    /// <summary>A budget with the company, the person and the notice that belong on every copy.</summary>
    public async Task<Result<FinanceBudgetExportDto>> Export(Guid companyId, Guid id, Guid actor)
    {
        var budget = await Budget(companyId, id, actor);
        if (budget.IsFailure) return budget.Error;
        return new FinanceBudgetExportDto
        {
            Notice = FinanceStatements.Notice, ExportedAt = DateTime.UtcNow, Budget = budget.Value,
            Company = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LegalName).SingleAsync(),
            ExportedBy = await db.Users.Where(user => user.Id == actor).Select(user => user.FirstName + " " + user.LastName).SingleAsync(),
        };
    }

    /// <summary>Starts the first budget of a year, or a revision once one is approved.</summary>
    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceBudgetRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceBudget, actor, companyId, async () =>
        {
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var years = await FinanceBudgetYears.Of(db, companyId);
            if (Wrong(request.RequestId, years, request.Year, request.Name, request.Reason) is { } wrong) return wrong;
            if (!Enum.IsDefined(request.Start) || request.ChangePercent is < -100 or > 1000 || decimal.Round(request.ChangePercent, 4) != request.ChangePercent)
                return Error.Validation("FinanceLedger.BudgetStart", "Choose where the lines come from, and a change from -100 to 1000 percent.");
            var current = await Current(db, companyId, request.Year);
            if (current is not null && string.IsNullOrWhiteSpace(request.Reason)) return Error.Validation("FinanceLedger.Reason", "This year already has an approved budget. Give the reason for the revision.");
            var decimals = await Decimals(companyId);
            List<FinanceBudgetLine> lines = [];
            if (request.StartVersionId is { } wanted)
            {
                if (!await db.FinanceBudgets.AnyAsync(item => item.Id == wanted && item.CompanyId == companyId)) return NoBudget;
                lines = await Lines(wanted);
            }
            else if (current is not null) lines = await Lines(current.Id);
            else if (request.Start == FinanceBudgetStart.Version) return Error.Validation("FinanceLedger.BudgetStart", "Choose the version to start from.");
            else if (request.Start == FinanceBudgetStart.LastYear)
            {
                if (request.ActualMonths is < 1 or > 12) return Error.Validation("FinanceLedger.ActualMonths", "Take from 1 to 12 months from the ledger.");
                if (!years.Has(request.Year - 1)) return Error.Validation("FinanceLedger.BudgetStart", $"The books have no year before {request.Year}. Start empty, or load a file.");
                lines = await Mixed(companyId, years, request.Year - 1, request.ActualMonths);
                if (lines.Count == 0) return Error.Conflict("FinanceLedger.BudgetStart", $"Nothing is posted on income or cost accounts in {request.Year - 1}. Start empty, or load a file.");
            }
            foreach (var line in lines) line.Months = line.Months.Select(month => Math.Round(month * (100 + request.ChangePercent) / 100, decimals, MidpointRounding.AwayFromZero)).ToList();
            return await Add(new() { CompanyId = companyId, RequestId = request.RequestId, Year = request.Year, Kind = current is null ? FinanceBudgetKind.Original : FinanceBudgetKind.Revision, Name = request.Name.Trim(), Reason = Text(request.Reason), BasedOnId = current?.Id }, lines, actor);
        });

    /// <summary>What was really posted for the first months, and the current budget for the rest. The person changes what they expect to differ.</summary>
    public Task<Result<Guid>> CreateForecast(Guid companyId, CreateFinanceForecastRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceForecast, actor, companyId, async () =>
        {
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var years = await FinanceBudgetYears.Of(db, companyId);
            if (Wrong(request.RequestId, years, request.Year, request.Name, request.Reason) is { } wrong) return wrong;
            if (request.ActualMonths is < 0 or > 12) return Error.Validation("FinanceLedger.ActualMonths", "Take from 0 to 12 months from the ledger.");
            var current = await Current(db, companyId, request.Year);
            return await Add(new() { CompanyId = companyId, RequestId = request.RequestId, Year = request.Year, Kind = FinanceBudgetKind.Forecast, Name = request.Name.Trim(), Reason = Text(request.Reason), BasedOnId = current?.Id, ActualMonths = request.ActualMonths },
                await Mixed(companyId, years, request.Year, request.ActualMonths), actor);
        });

    /// <summary>Asks to move budget from one line to another. The total of the year stays the same.</summary>
    public Task<Result<Guid>> CreateTransfer(Guid companyId, CreateFinanceBudgetTransferRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceBudgetTransfer, actor, companyId, async () =>
        {
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var reason = Text(request.Reason);
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var current = await Current(db, companyId, request.Year);
            if (current is null) return Error.Conflict("FinanceLedger.NoBudget", $"There is no approved budget for {request.Year} to move from.");
            var move = new FinanceBudgetMove { FromAccountId = request.FromAccountId, FromCostCentreId = request.FromCostCentreId, ToAccountId = request.ToAccountId, ToCostCentreId = request.ToCostCentreId, Months = request.Months ?? [] };
            if (WrongMonths(move.Months, await Decimals(companyId)) is { } amount) return amount;
            if (move.Months.Any(month => month < 0) || move.Months.Sum() == 0) return Error.Validation("FinanceLedger.TransferAmount", "Enter what to move, above zero.");
            if (await WrongPlace(companyId, move.ToAccountId, move.ToCostCentreId) is { } place) return place;
            var moved = await Moved(await Lines(current.Id), move, actor);
            if (moved.IsFailure) return moved.Error;
            return await Add(new()
            {
                CompanyId = companyId, RequestId = request.RequestId, Year = request.Year, Kind = FinanceBudgetKind.Transfer, Name = "Transfer", Reason = reason, Moves = [move],
                Status = FinanceBudgetStatus.AwaitingApproval, SubmittedAt = DateTime.UtcNow, SubmittedById = actor,
            }, [], actor);
        });

    /// <summary>Adds a line to a draft, or replaces the one for the same account and cost centre.</summary>
    public Task<Result<Guid>> SetLine(Guid companyId, Guid id, bool forecast, SetFinanceBudgetLineRequest request, Guid actor) =>
        Change(companyId, id, forecast, forecast ? PermissionKeys.CanEditFinanceForecast : PermissionKeys.CanEditFinanceBudget, request.Version, actor, async budget =>
        {
            var decimals = await Decimals(companyId);
            if (await WrongPlace(companyId, request.AccountId, request.CostCentreId) is { } place) return place;
            var months = request.Months;
            if (months is null)
            {
                if (request.Total is not { } total || Math.Abs(total) > Largest || decimal.Round(total, decimals) != total || !Enum.IsDefined(request.Spread))
                    return Error.Validation("FinanceLedger.BudgetAmount", $"Enter the total of the year with at most {decimals} decimals.");
                List<decimal> weights = [.. Enumerable.Repeat(1m, 12)];
                if (request.Spread == FinanceBudgetSpread.LastYear)
                {
                    var years = await FinanceBudgetYears.Of(db, companyId);
                    var last = !years.Has(budget.Year - 1) ? null : (await FinanceBudgetFigures.Actuals(db, companyId, years.Start(budget.Year - 1))).GetValueOrDefault((request.AccountId, request.CostCentreId));
                    if (last is null || last.Any(month => month < 0) || last.Sum() == 0) return Error.Conflict("FinanceLedger.BudgetSpread", "Last year has no figures here that can be followed. Spread the total evenly, or enter each month.");
                    weights = [.. last];
                }
                months = Spread(total, weights, decimals);
            }
            if (WrongMonths(months, decimals) is { } amount) return amount;
            var line = budget.Lines.FirstOrDefault(item => item.AccountId == request.AccountId && item.CostCentreId == request.CostCentreId);
            if (line is null)
            {
                if (budget.Lines.Count >= MostLines) return NoLines;
                line = new() { Id = Guid.NewGuid(), BudgetId = id, AccountId = request.AccountId, CostCentreId = request.CostCentreId };
                db.FinanceBudgetLines.Add(line);
            }
            (line.Months, line.ChangedById) = (months, actor);
            return null;
        });

    public Task<Result<Guid>> RemoveLine(Guid companyId, Guid id, bool forecast, Guid lineId, int version, Guid actor) =>
        Change(companyId, id, forecast, forecast ? PermissionKeys.CanEditFinanceForecast : PermissionKeys.CanEditFinanceBudget, version, actor, budget =>
        {
            var line = budget.Lines.FirstOrDefault(item => item.Id == lineId);
            if (line is null) return Task.FromResult(Error.NotFound("FinanceLedger.BudgetLine", "The line was not found."));
            db.FinanceBudgetLines.Remove(line);
            return Task.FromResult<Error>(null);
        });

    /// <summary>Replaces the lines of a draft with those of a file. One bad row stops all of it, and every bad row is named.</summary>
    public async Task<Result<FinanceBudgetImportDto>> Import(Guid companyId, Guid id, ImportFinanceBudgetRequest request, Guid actor)
    {
        var answer = new FinanceBudgetImportDto();
        var saved = await Change(companyId, id, false, PermissionKeys.CanImportFinanceBudget, request.Version, actor, async budget =>
        {
            var rows = (request.Rows ?? []).Where(row => row.Months?.Any(text => !string.IsNullOrWhiteSpace(text)) == true).ToList();
            if (rows.Count is 0 or > MostLines) return NoLines;
            var decimals = await Decimals(companyId);
            var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.Number, StringComparer.OrdinalIgnoreCase);
            var centres = await db.FinanceCostCentres.AsNoTracking().Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.Code, StringComparer.OrdinalIgnoreCase);
            var lines = new Dictionary<(Guid, Guid?), (int Row, FinanceBudgetLine Line)>();
            foreach (var row in rows)
            {
                var (made, problem) = Read(row, accounts, centres, decimals);
                if (problem is null && lines.TryGetValue((made.AccountId, made.CostCentreId), out var same)) problem = $"Row {same.Row} already has this account and cost centre.";
                if (problem is not null) { answer.Problems.Add(new() { Row = row.Row, Reason = problem }); continue; }
                (made.Id, made.BudgetId, made.ChangedById) = (Guid.NewGuid(), id, actor);
                lines[(made.AccountId, made.CostCentreId)] = (row.Row, made);
            }
            if (answer.Problems.Count > 0) return BadRows;
            db.FinanceBudgetLines.RemoveRange(budget.Lines);
            await db.SaveChangesAsync();
            db.FinanceBudgetLines.AddRange(lines.Values.Select(item => item.Line));
            answer.Loaded = lines.Count;
            return null;
        });
        return saved.IsFailure && saved.Errors[0].Code != BadRows.Code ? saved.Errors[0] : answer;
    }

    private static readonly Error BadRows = Error.Validation("FinanceLedger.BudgetRows", "Some rows cannot be used.");

    private static (FinanceBudgetLine Line, string Problem) Read(FinanceBudgetImportRow row, Dictionary<string, FinanceAccount> accounts, Dictionary<string, FinanceCostCentre> centres, int decimals)
    {
        var (number, code) = (row.Account?.Trim() ?? "", row.CostCentre?.Trim() ?? "");
        if (number == "") return (null, "The account number is missing.");
        if (!accounts.TryGetValue(number, out var account)) return (null, $"There is no account {number}.");
        if (!IsPlanned(account.Type)) return (null, $"Account {number} is not an income or cost account.");
        if (account.ClosedAt is not null) return (null, $"Account {number} is closed.");
        FinanceCostCentre centre = null;
        if (code != "" && !centres.TryGetValue(code, out centre)) return (null, $"There is no cost centre {code}.");
        if (centre?.ClosedAt is not null) return (null, $"Cost centre {code} is closed.");
        if (row.Months.Count != 12) return (null, "A row has twelve months.");
        var months = new List<decimal>();
        foreach (var text in row.Months)
        {
            if (string.IsNullOrWhiteSpace(text)) { months.Add(0); continue; }
            if (!decimal.TryParse(text.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var amount)) return (null, $"Month {months.Count + 1} is not a number: {(text.Length > 40 ? text[..40] : text)}.");
            months.Add(amount);
        }
        return WrongMonths(months, decimals) is { } wrong ? (null, wrong.Description) : (new() { AccountId = account.Id, CostCentreId = centre?.Id, Months = months }, null);
    }

    /// <summary>Sends a draft to another person. After this its lines are fixed.</summary>
    public Task<Result<Guid>> Submit(Guid companyId, Guid id, bool forecast, FinanceBudgetVersionRequest request, Guid actor) =>
        Change(companyId, id, forecast, forecast ? PermissionKeys.CanSubmitFinanceForecast : PermissionKeys.CanSubmitFinanceBudget, request.Version, actor, async budget =>
        {
            if (budget.Lines.Count == 0) return NoLines;
            if (await Overtaken(budget) is { } late) return late;
            (budget.Status, budget.SubmittedAt, budget.SubmittedById) = (FinanceBudgetStatus.AwaitingApproval, DateTime.UtcNow, actor);
            return null;
        });

    /// <summary>Puts a draft aside. It stays on record.</summary>
    public Task<Result<Guid>> Discard(Guid companyId, Guid id, bool forecast, FinanceBudgetVersionRequest request, Guid actor) =>
        Change(companyId, id, forecast, forecast ? PermissionKeys.CanEditFinanceForecast : PermissionKeys.CanEditFinanceBudget, request.Version, actor, budget =>
        {
            (budget.Status, budget.DecidedAt, budget.DecidedById) = (FinanceBudgetStatus.Discarded, DateTime.UtcNow, actor);
            return Task.FromResult<Error>(null);
        });

    public Task<Result<Guid>> Approve(Guid companyId, Guid id, FinanceBudgetTask task, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, task switch { FinanceBudgetTask.Forecast => PermissionKeys.CanApproveFinanceForecast, FinanceBudgetTask.Transfer => PermissionKeys.CanApproveFinanceBudgetTransfer, _ => PermissionKeys.CanApproveFinanceBudget }, actor, companyId, async () =>
        {
            var waiting = await Waiting(companyId, id, task);
            if (waiting.IsFailure) return waiting.Error;
            var budget = waiting.Value;
            if (await NeedsAnother(budget, actor)) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve what you prepared, changed or submitted.");
            if (budget.Kind == FinanceBudgetKind.Transfer)
            {
                // The budget may have changed since it was asked for, so the move is made on what counts now.
                var current = await Current(db, companyId, budget.Year);
                var moved = await Moved(await Lines(current.Id), budget.Moves[0], budget.CreatedById);
                if (moved.IsFailure) return moved.Error;
                foreach (var line in moved.Value) (line.Id, line.BudgetId) = (Guid.NewGuid(), id);
                db.FinanceBudgetLines.AddRange(moved.Value);
                await db.SaveChangesAsync();
                // Saved with the approval: the database lets a move follow a version only then.
                budget.BasedOnId = current.Id;
            }
            else if (await Overtaken(budget) is { } late) return late;
            return await Decide(budget, FinanceBudgetStatus.Approved, null, actor);
        });

    /// <summary>Refuses it with a reason. The person who prepared it may take it back this way too.</summary>
    public Task<Result<Guid>> Reject(Guid companyId, Guid id, FinanceBudgetTask task, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, task switch { FinanceBudgetTask.Forecast => PermissionKeys.CanRejectFinanceForecast, FinanceBudgetTask.Transfer => PermissionKeys.CanRejectFinanceBudgetTransfer, _ => PermissionKeys.CanRejectFinanceBudget }, actor, companyId, async () =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var waiting = await Waiting(companyId, id, task);
            return waiting.IsFailure ? waiting.Error : await Decide(waiting.Value, FinanceBudgetStatus.Rejected, reason, actor);
        });

    /// <summary>The approved budget that counts for a year now. A forecast never does.</summary>
    internal static Task<FinanceBudget> Current(ApplicationDbContext db, Guid companyId, int year) => Newest(db, companyId, year, forecast: false);

    /// <summary>The first approved version of a year, before any revision or transfer.</summary>
    internal static Task<FinanceBudget> Original(ApplicationDbContext db, Guid companyId, int year) =>
        db.FinanceBudgets.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == companyId && item.Year == year && item.Kind == FinanceBudgetKind.Original && item.Status == FinanceBudgetStatus.Approved);

    internal static Task<FinanceBudget> Newest(ApplicationDbContext db, Guid companyId, int year, bool forecast)
    {
        var approved = db.FinanceBudgets.AsNoTracking().Where(item => item.CompanyId == companyId && item.Year == year && item.Status == FinanceBudgetStatus.Approved && item.Kind == FinanceBudgetKind.Forecast == forecast);
        // Each approved budget version is based on the one before, so the current one is the one no other is based on.
        return forecast ? approved.OrderByDescending(item => item.DecidedAt).ThenByDescending(item => item.Number).FirstOrDefaultAsync()
            : approved.FirstOrDefaultAsync(item => !db.FinanceBudgets.Any(next => next.BasedOnId == item.Id && next.Status == FinanceBudgetStatus.Approved && next.Kind != FinanceBudgetKind.Forecast));
    }

    /// <summary>Shares a total by weights so that the parts, each rounded, add up to it exactly.</summary>
    internal static List<decimal> Spread(decimal total, IReadOnlyList<decimal> weights, int decimals)
    {
        var (all, seen, given) = (weights.Sum(), 0m, 0m);
        return weights.Select(weight =>
        {
            seen += weight;
            var part = Math.Round(total * (seen / all), decimals, MidpointRounding.AwayFromZero) - given;
            given += part;
            return part;
        }).ToList();
    }

    internal static bool IsPlanned(FinanceAccountType type) => type is FinanceAccountType.Income or FinanceAccountType.Expense;

    private async Task<Result<Guid>> Decide(FinanceBudget budget, FinanceBudgetStatus status, string reason, Guid actor)
    {
        (budget.Status, budget.DecidedAt, budget.DecidedById, budget.DecisionReason) = (status, DateTime.UtcNow, actor, reason);
        budget.Version++;
        await db.SaveChangesAsync();
        return budget.Id;
    }

    private async Task<Result<FinanceBudget>> Waiting(Guid companyId, Guid id, FinanceBudgetTask task)
    {
        var budget = await db.FinanceBudgets.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        // The stored kind decides which key is needed, so an address for another kind finds nothing.
        if (budget is null || task != budget.Kind switch { FinanceBudgetKind.Forecast => FinanceBudgetTask.Forecast, FinanceBudgetKind.Transfer => FinanceBudgetTask.Transfer, _ => FinanceBudgetTask.Budget }) return NoBudget;
        return budget.Status == FinanceBudgetStatus.AwaitingApproval ? budget
            : Error.Conflict("FinanceLedger.Decided", budget.Status == FinanceBudgetStatus.Draft ? "This is still a draft. Submit it first." : "This is already decided.");
    }

    /// <summary>The person prepared, changed or submitted it, and the company asks for a second person for this kind.</summary>
    private async Task<bool> NeedsAnother(FinanceBudget budget, Guid actor) =>
        (budget.CreatedById == actor || budget.SubmittedById == actor || budget.UpdatedById == actor || await db.FinanceBudgetLines.AnyAsync(line => line.BudgetId == budget.Id && line.ChangedById == actor))
        && await FinanceSecondPerson.Needed(db, budget.CompanyId, FinanceBudgetSettings.Of(budget.Kind), budget.CreatedAt);

    /// <summary>Another version was approved while this one was prepared. Approving it would undo that change without anyone seeing it.</summary>
    private async Task<Error> Overtaken(FinanceBudget budget) => budget.Kind != FinanceBudgetKind.Forecast && (await Current(db, budget.CompanyId, budget.Year))?.Id != budget.BasedOnId
        ? Error.Conflict("FinanceLedger.BudgetOvertaken", "Another version of this budget was approved in the meantime. Start a new revision from it.") : null;

    /// <summary>Runs one change to a draft and counts it, so two people do not overwrite each other.</summary>
    private Task<Result<Guid>> Change(Guid companyId, Guid id, bool forecast, string key, int version, Guid actor, Func<FinanceBudget, Task<Error>> change) =>
        FinanceLedgerWork.Write<Guid>(db, key, actor, companyId, async () =>
        {
            var budget = await db.FinanceBudgets.Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (budget is null || budget.Kind == FinanceBudgetKind.Forecast != forecast || budget.Kind == FinanceBudgetKind.Transfer) return NoBudget;
            if (budget.Status != FinanceBudgetStatus.Draft) return Error.Conflict("FinanceLedger.BudgetFixed", "Only a draft can change. Start a new version instead.");
            if (budget.Version != version) return Edited;
            if (await change(budget) is { } refused) return refused;
            (budget.UpdatedAt, budget.UpdatedById) = (DateTime.UtcNow, actor);
            budget.Version++;
            await db.SaveChangesAsync();
            return id;
        });

    private async Task<Result<Guid>> Add(FinanceBudget budget, List<FinanceBudgetLine> lines, Guid actor)
    {
        if (lines.Count > MostLines) return NoLines;
        (budget.Id, budget.CreatedAt, budget.CreatedById) = (Guid.NewGuid(), DateTime.UtcNow, actor);
        budget.Number = (await db.FinanceBudgets.Where(item => item.CompanyId == budget.CompanyId && item.Year == budget.Year).MaxAsync(item => (int?)item.Number) ?? 0) + 1;
        budget.Lines = lines.Select(line => new FinanceBudgetLine { Id = Guid.NewGuid(), AccountId = line.AccountId, CostCentreId = line.CostCentreId, Months = line.Months, ChangedById = actor }).ToList();
        db.FinanceBudgets.Add(budget);
        await db.SaveChangesAsync();
        return budget.Id;
    }

    /// <summary>The first months as posted, the others from the approved budget of that year. A line that is zero all year is left out.</summary>
    private async Task<List<FinanceBudgetLine>> Mixed(Guid companyId, FinanceBudgetYears years, int year, int actualMonths)
    {
        var actuals = await FinanceBudgetFigures.Actuals(db, companyId, years.Start(year));
        var planned = await Current(db, companyId, year) is { } current ? (await Lines(current.Id)).ToDictionary(line => (line.AccountId, line.CostCentreId), line => line.Months) : [];
        return actuals.Keys.Union(planned.Keys).Select(key => new FinanceBudgetLine
        {
            AccountId = key.Item1, CostCentreId = key.Item2,
            Months = Enumerable.Range(0, 12).Select(month => month < actualMonths ? actuals.GetValueOrDefault(key)?[month] ?? 0 : planned.GetValueOrDefault(key)?[month] ?? 0).ToList(),
        }).Where(line => planned.ContainsKey((line.AccountId, line.CostCentreId)) || line.Months.Any(month => month != 0)).ToList();
    }

    private Task<List<FinanceBudgetLine>> Lines(Guid budgetId) => db.FinanceBudgetLines.AsNoTracking().Where(line => line.BudgetId == budgetId).ToListAsync();

    /// <summary>The lines after a move. The line that gives must have it, in every month.</summary>
    private async Task<Result<List<FinanceBudgetLine>>> Moved(List<FinanceBudgetLine> lines, FinanceBudgetMove move, Guid person)
    {
        if ((move.FromAccountId, move.FromCostCentreId) == (move.ToAccountId, move.ToCostCentreId)) return Error.Validation("FinanceLedger.Transfer", "Choose two different places. To move budget between months, revise the budget.");
        var from = lines.FirstOrDefault(line => line.AccountId == move.FromAccountId && line.CostCentreId == move.FromCostCentreId);
        if (from is null) return Error.Conflict("FinanceLedger.Transfer", "The budget has no line to take this from.");
        var types = await db.FinanceAccounts.Where(item => item.Id == move.FromAccountId || item.Id == move.ToAccountId).Select(item => item.Type).Distinct().ToListAsync();
        if (types is not [FinanceAccountType.Expense]) return Error.Validation("FinanceLedger.Transfer", "Budget moves between two cost accounts.");
        for (var month = 0; month < 12; month++)
            if (move.Months[month] > 0 && from.Months[month] < move.Months[month])
                return Error.Conflict("FinanceLedger.TransferAmount", $"Month {month + 1} has only {from.Months[month]:#,##0.00} to give.");
        var to = lines.FirstOrDefault(line => line.AccountId == move.ToAccountId && line.CostCentreId == move.ToCostCentreId);
        if (to is null) lines.Add(to = new() { AccountId = move.ToAccountId, CostCentreId = move.ToCostCentreId, Months = [.. Enumerable.Repeat(0m, 12)] });
        from.Months = from.Months.Select((amount, month) => amount - move.Months[month]).ToList();
        to.Months = to.Months.Select((amount, month) => amount + move.Months[month]).ToList();
        (from.ChangedById, to.ChangedById) = (person, person);
        return lines;
    }

    private async Task<Error> WrongPlace(Guid companyId, Guid accountId, Guid? centreId)
    {
        var account = await db.FinanceAccounts.AsNoTracking().FirstOrDefaultAsync(item => item.Id == accountId && item.CompanyId == companyId);
        if (account is null || !IsPlanned(account.Type)) return Error.Validation("FinanceLedger.Account", "Choose an income or cost account of this company.");
        if (account.ClosedAt is not null) return Error.Validation("FinanceLedger.AccountClosed", $"Account {account.Number} {account.Name} is closed.");
        if (centreId is null) return null;
        var centre = await db.FinanceCostCentres.AsNoTracking().FirstOrDefaultAsync(item => item.Id == centreId && item.CompanyId == companyId);
        if (centre is null) return Error.Validation("FinanceLedger.CostCentre", "Choose a cost centre of this company.");
        return centre.ClosedAt is null ? null : Error.Validation("FinanceLedger.CostCentreClosed", $"Cost centre {centre.Code} {centre.Name} is closed.");
    }

    private static Error WrongMonths(List<decimal> months, int decimals) => months.Count != 12 ? Error.Validation("FinanceLedger.BudgetAmount", "Enter twelve months.")
        : months.Any(month => Math.Abs(month) > Largest || decimal.Round(month, decimals) != month) ? Error.Validation("FinanceLedger.BudgetAmount", $"Enter each month with at most {decimals} decimals.") : null;

    private static Error Wrong(Guid requestId, FinanceBudgetYears years, int year, string name, string reason)
    {
        if (requestId == Guid.Empty) return NoRequest;
        if (!years.Has(year)) return Error.Validation("FinanceLedger.BudgetYear", $"Choose a year from {years.First} to {years.Last}.");
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100) return Error.Validation("FinanceLedger.BudgetName", "Enter a name, within 100 characters.");
        return FinanceLedgerService.ReasonRefused(false, Text(reason));
    }

    private async Task<Guid?> Sent(Guid companyId, Guid requestId) => await db.FinanceBudgets.Where(item => item.CompanyId == companyId && item.RequestId == requestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();
    private Task<int> Decimals(Guid companyId) => db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();
    private static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private IQueryable<FinanceBudget> Headers() => db.FinanceBudgets.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.SubmittedBy).Include(item => item.DecidedBy);

    private async Task<string> Place(Guid accountId, Guid? centreId)
    {
        var account = await db.FinanceAccounts.Where(item => item.Id == accountId).Select(item => item.Number + " " + item.Name).FirstOrDefaultAsync();
        var centre = centreId is null ? null : await db.FinanceCostCentres.Where(item => item.Id == centreId).Select(item => item.Code + " " + item.Name).FirstOrDefaultAsync();
        return centre is null ? account : $"{account}, {centre}";
    }

    private static T Fill<T>(T dto, FinanceBudget item) where T : FinanceBudgetSummaryDto
    {
        static string Name(DOMAIN.Entities.Users.User user) => user is null ? null : user.FirstName + " " + user.LastName;
        (dto.Id, dto.Year, dto.Number, dto.Kind, dto.Name, dto.Reason, dto.Status, dto.ActualMonths) = (item.Id, item.Year, item.Number, item.Kind, item.Name, item.Reason, item.Status, item.ActualMonths);
        (dto.CreatedById, dto.CreatedBy, dto.CreatedAt, dto.SubmittedBy, dto.DecidedBy, dto.DecidedAt, dto.DecisionReason, dto.Version) =
            (item.CreatedById, Name(item.CreatedBy), item.CreatedAt, Name(item.SubmittedBy), Name(item.DecidedBy), item.DecidedAt, item.DecisionReason, item.Version);
        return dto;
    }
}

/// <summary>What is being decided. A revision is decided like a budget.</summary>
public enum FinanceBudgetTask { Budget, Forecast, Transfer }

/// <summary>The financial years a company can plan. Months of a year follow its first day, also before its periods are opened.</summary>
internal sealed record FinanceBudgetYears(int First, DateOnly FirstDay, int Ahead)
{
    public int Last => Math.Max(First, DateTime.UtcNow.Year) + Ahead;

    public static async Task<FinanceBudgetYears> Of(ApplicationDbContext db, Guid companyId)
    {
        var first = await db.FinancePeriods.Where(item => item.CompanyId == companyId).OrderBy(item => item.StartDate).Select(item => new { item.Year, item.StartDate }).FirstAsync();
        return new(first.Year, first.StartDate, int.Parse(await FinanceSettings.Value(db, companyId, FinanceBudgetSettings.YearsAhead, FinanceBudgetSettings.FiveYears), CultureInfo.InvariantCulture));
    }

    public bool Has(int year) => year >= First && year <= Last;
    public DateOnly Start(int year) => FirstDay.AddYears(year - First);

    /// <summary>The year and month (from 1) a day belongs to, or nothing before the books begin.</summary>
    public (int Year, int Month)? Month(DateOnly day)
    {
        var months = (day.Year - FirstDay.Year) * 12 + day.Month - FirstDay.Month;
        return months < 0 ? null : (First + months / 12, months % 12 + 1);
    }
}

/// <summary>What a company sets for its budgets. What happens over budget is on the page of the budget rules, from a date.</summary>
public sealed class FinanceBudgetSettings : IFinanceSettingSource
{
    public const string Budget = "approval.budget", Transfer = "approval.budget-transfer", Forecast = "approval.forecast", Rule = "approval.budget-rule", YearsAhead = "budget.years-ahead", FiveYears = "5";

    public static string Of(FinanceBudgetKind kind) => kind switch { FinanceBudgetKind.Transfer => Transfer, FinanceBudgetKind.Forecast => Forecast, _ => Budget };

    public IEnumerable<FinanceSetting> All()
    {
        yield return FinanceSecondPersonSettings.Of(Budget, "Budgets", "On: a person who prepared, changed or submitted a budget cannot approve it.");
        yield return FinanceSecondPersonSettings.Of(Transfer, "Moves of budget");
        yield return FinanceSecondPersonSettings.Of(Forecast, "Forecasts", "On: a person who prepared, changed or submitted a forecast cannot approve it.");
        yield return FinanceSecondPersonSettings.Of(Rule, "Rules for going over budget");
        yield return new(YearsAhead, "Budgets", "Years a budget can be made ahead", "Counted from this year.", FinanceSettingKind.Number, FiveYears, Lowest: 1, Highest: 10, Unit: "years");
    }
}
