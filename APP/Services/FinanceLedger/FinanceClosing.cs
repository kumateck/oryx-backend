using System.Data;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Closes a month once every check is ready or signed, and opens it again only when two people agree. Closing takes the
/// company's lock and then the month's row, which posting also takes, so no entry slips into a closed month.
/// </summary>
public sealed class FinanceClosing(ApplicationDbContext db, IEnumerable<IFinanceCloseCheck> checks)
{
    private static readonly Error NoMonth = Error.NotFound("FinanceLedger.Period", "The month was not found.");
    private static readonly Error NotOpen = Error.Conflict("FinanceLedger.PeriodClosed", "This month is already closed.");

    public async Task<Result<FinanceCloseOverviewDto>> Overview(Guid companyId, Guid actor)
    {
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var periods = await db.FinancePeriods.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.StartDate).ToListAsync();
        var closings = await db.FinancePeriodClosings.AsNoTracking().Where(item => item.CompanyId == companyId)
            .Select(item => new { item.PeriodId, item.Round, item.CreatedAt, By = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName }).ToListAsync();
        var asked = await db.FinancePeriodReopenings.Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval).Select(item => item.PeriodId).ToListAsync();
        var (next, last) = (periods.FirstOrDefault(item => item.Status != FinancePeriodStatus.Closed)?.Id, periods.LastOrDefault(item => item.Status == FinancePeriodStatus.Closed)?.Id);
        var overview = new FinanceCloseOverviewDto
        {
            Currency = await db.FinanceCompanies.Where(item => item.Id == companyId)
                .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync(),
        };
        foreach (var months in periods.GroupBy(item => item.Year).OrderByDescending(group => group.Key))
        {
            var year = await FinanceYears.Look(db, companyId, months.Key, months.First().StartDate, months.Last().EndDate);
            year.Months = months.Select(item =>
            {
                var closing = item.Status == FinancePeriodStatus.Closed ? closings.Where(other => other.PeriodId == item.Id).MaxBy(other => other.Round) : null;
                return new FinanceClosePeriodDto
                {
                    Id = item.Id, Number = item.Number, StartDate = item.StartDate, EndDate = item.EndDate, Status = item.Status, ClosedBy = closing?.By, ClosedAt = closing?.CreatedAt,
                    IsNextToClose = item.Id == next, IsLastClosed = item.Id == last, ReopeningWaits = asked.Contains(item.Id),
                };
            }).ToList();
            overview.Years.Add(year);
        }
        return overview;
    }

    public async Task<Result<FinanceCloseMonthDto>> Month(Guid companyId, Guid periodId, DateOnly today, Guid actor)
    {
        // One moment for every check, so the page never mixes figures from before and after an entry.
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var period = await db.FinancePeriods.AsNoTracking().FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId);
        if (period is null) return NoMonth;
        var month = new FinanceCloseMonthDto
        {
            Id = period.Id, Year = period.Year, Number = period.Number, StartDate = period.StartDate, EndDate = period.EndDate, Status = period.Status,
            Closings = await db.FinancePeriodClosings.AsNoTracking().Where(item => item.PeriodId == periodId).OrderByDescending(item => item.Round)
                .Select(item => new FinancePeriodClosingDto { ClosedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, ClosedAt = item.CreatedAt }).ToListAsync(),
            Reopenings = await db.FinancePeriodReopenings.AsNoTracking().Where(item => item.PeriodId == periodId).OrderByDescending(item => item.CreatedAt).Select(item => new FinancePeriodReopeningDto
            {
                Id = item.Id, Reason = item.Reason, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
                OwnMayApprove = db.FinanceSettingChanges.Where(change => change.CompanyId == companyId && change.Key == FinanceSecondPerson.Reopening && change.Status == FinanceDecision.Approved && change.DecidedAt <= item.CreatedAt)
                    .OrderByDescending(change => change.DecidedAt).Select(change => change.Value).FirstOrDefault() == FinanceSetting.Off,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
            }).ToListAsync(),
        };
        if (period.Status == FinancePeriodStatus.Closed)
        {
            var closing = await db.FinancePeriodClosings.AsNoTracking().Where(item => item.PeriodId == periodId).OrderByDescending(item => item.Round).FirstAsync();
            month.Tasks = closing.Tasks.Select(item => new FinanceCloseTaskDto
            {
                Key = item.Key, Name = item.Name, Detail = item.Detail, State = FinanceCloseState.Ready, Result = item.Result, Evidence = item.Evidence, SignedBy = item.SignedBy, SignedAt = item.SignedAt,
            }).ToList();
            month.IsLastClosed = !await db.FinancePeriods.AnyAsync(item => item.CompanyId == companyId && item.StartDate > period.StartDate && item.Status == FinancePeriodStatus.Closed);
            month.LateFacts = await db.FinanceEvents.CountAsync(item => item.CompanyId == companyId && item.Status == FinanceEventStatus.Waiting && item.Date >= period.StartDate && item.Date <= period.EndDate);
            return month;
        }
        var round = await Round(periodId);
        month.Tasks = await Tasks(companyId, period, round, today);
        month.Ready = month.Tasks.All(item => item.State == FinanceCloseState.Ready);
        month.SignedByMe = await FinanceSecondPerson.Needed(db, companyId, FinanceSecondPerson.Close, DateTime.UtcNow)
            && await db.FinanceCloseSignatures.AnyAsync(item => item.PeriodId == periodId && item.Round == round && item.CreatedById == actor);
        return month;
    }

    public Task<Result<Guid>> Sign(Guid companyId, Guid periodId, SignFinanceCloseTaskRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanSignFinanceCloseTask, actor, companyId, async () =>
        {
            var evidence = request.Evidence?.Trim();
            if (!Enum.IsDefined(request.Result)) return Error.Validation("FinanceLedger.CloseResult", "Choose the result.");
            if (string.IsNullOrEmpty(evidence) || evidence.Length > 1000) return Error.Validation("FinanceLedger.CloseEvidence", "Say what proves it, within 1000 characters: a document number, a file name or an explanation.");
            var period = await Lock(companyId, periodId);
            if (period is null) return NoMonth;
            if (period.Status != FinancePeriodStatus.Open) return NotOpen;
            if ((await Lines(companyId)).FirstOrDefault(item => item.Key == request.Task) is not { } line) return Error.NotFound("FinanceLedger.CloseTask", "The task was not found.");
            if (line.SignerId is { } signer && signer != actor) return Error.Forbidden("FinanceLedger.CloseSigner", "This task is signed by another person. The settings of the company say who.");
            var finding = await line.Look(await For(companyId, period, today));
            if (finding.State != FinanceCloseState.ToSign)
                return Error.Conflict("FinanceLedger.CloseTask", finding.State == FinanceCloseState.Ready ? "This needs no signature any more. Refresh the page." : $"This must be put right first; a signature cannot replace it. {finding.Detail}");
            if (request.Seen != Mark(finding)) return Error.Conflict("FinanceLedger.CloseSeen", "The figures changed while you were working. Look at them again, then sign.");
            var signature = new FinanceCloseSignature
            {
                Id = Guid.NewGuid(), CompanyId = companyId, PeriodId = periodId, Round = await Round(periodId), Task = line.Key, Result = request.Result, Evidence = evidence,
                Seen = Mark(finding), CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceCloseSignatures.Add(signature);
            await db.SaveChangesAsync();
            return signature.Id;
        });

    public Task<Result<Guid>> Close(Guid companyId, Guid periodId, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCloseFinancePeriod, actor, companyId, async () =>
        {
            // From here nobody can post in this month, by any route, and what is read below includes everything posted before.
            var period = await Lock(companyId, periodId);
            if (period is null) return NoMonth;
            if (period.Status != FinancePeriodStatus.Open) return NotOpen;
            var round = await Round(periodId);
            if (await FinanceSecondPerson.Needed(db, companyId, FinanceSecondPerson.Close, DateTime.UtcNow)
                && await db.FinanceCloseSignatures.AnyAsync(item => item.PeriodId == periodId && item.Round == round && item.CreatedById == actor))
                return Error.Forbidden("FinanceLedger.OwnWork", "You signed a task of this month, so another person must close it.");
            var tasks = await Tasks(companyId, period, round, today);
            if (tasks.FirstOrDefault(item => item.State != FinanceCloseState.Ready) is { } left)
                return Error.Conflict("FinanceLedger.CloseNotReady", $"{left.Name}: {(left.State == FinanceCloseState.ToSign ? left.Outdated ? "the books changed since it was signed, so it must be signed again." : "nobody signed this yet." : left.Detail)}");
            db.FinancePeriodClosings.Add(new()
            {
                Id = Guid.NewGuid(), CompanyId = companyId, PeriodId = periodId, Round = round, CreatedAt = DateTime.UtcNow, CreatedById = actor,
                LastEntryNumber = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LastEntryNumber).SingleAsync(),
                Tasks = tasks.Select(item => new FinanceClosedTask
                {
                    Key = item.Key, Name = item.Name, Detail = item.Detail, Result = item.Result, Evidence = item.Evidence, SignedBy = item.SignedBy, SignedAt = item.SignedAt,
                }).ToList(),
            });
            await db.SaveChangesAsync();
            period.Status = FinancePeriodStatus.Closed;
            await db.SaveChangesAsync();
            return periodId;
        });

    public Task<Result<Guid>> AskReopening(Guid companyId, Guid periodId, ReopenFinancePeriodRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRequestFinancePeriodReopening, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var period = await Lock(companyId, periodId);
            if (period is null) return NoMonth;
            if (await ReopeningRefused(period) is { } refusal) return refusal;
            if (await db.FinancePeriodReopenings.AnyAsync(item => item.PeriodId == periodId && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.ReopeningWaits", "Somebody already asked to open this month again. Decide that request first.");
            var asked = new FinancePeriodReopening { Id = Guid.NewGuid(), CompanyId = companyId, PeriodId = periodId, Reason = reason, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinancePeriodReopenings.Add(asked);
            await db.SaveChangesAsync();
            return asked.Id;
        });

    /// <summary>Approving opens the month and tries its waiting facts again. The person who asked may only withdraw, by rejecting.</summary>
    public Task<Result<Guid>> DecideReopening(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinancePeriodReopening : PermissionKeys.CanRejectFinancePeriodReopening, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var asked = await db.FinancePeriodReopenings.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (asked is null) return Error.NotFound("FinanceLedger.Reopening", "The request was not found.");
            if (asked.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This request is already decided.");
            if (decision == FinanceDecision.Approved && await FinanceSecondPerson.Refused(db, companyId, FinanceSecondPerson.Reopening, asked.CreatedById, actor, asked.CreatedAt, "Another person must approve opening a month you asked for.") is { } own) return own;
            var period = await Lock(companyId, asked.PeriodId);
            if (decision == FinanceDecision.Approved && await ReopeningRefused(period) is { } refusal) return refusal;
            (asked.Status, asked.DecidedAt, asked.DecidedById, asked.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            if (decision != FinanceDecision.Approved) return asked.Id;
            period.Status = FinancePeriodStatus.Open;
            await db.SaveChangesAsync();
            await FinanceEvents.TryWaitingNow(db, companyId);
            return asked.Id;
        });

    private async Task<Error> ReopeningRefused(FinancePeriod period)
    {
        if (period.Status != FinancePeriodStatus.Closed) return Error.Conflict("FinanceLedger.PeriodOpen", "This month is open.");
        var last = await db.FinancePeriods.Where(item => item.CompanyId == period.CompanyId && item.Status == FinancePeriodStatus.Closed).MaxAsync(item => item.StartDate);
        return last == period.StartDate ? null : Error.Conflict("FinanceLedger.ReopeningOrder", $"Months open again from the last closed one backwards. Open {last:MMMM yyyy} first.");
    }

    /// <summary>The month's row, held until the transaction ends. Posting and matching hold the same row, so they and this wait for each other.</summary>
    private async Task<FinancePeriod> Lock(Guid companyId, Guid periodId)
    {
        if (db.Database.IsRelational()) await db.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "FinancePeriods" WHERE "Id" = {periodId} AND "CompanyId" = {companyId} FOR UPDATE""");
        return await db.FinancePeriods.FirstOrDefaultAsync(item => item.Id == periodId && item.CompanyId == companyId);
    }

    private Task<int> Round(Guid periodId) => db.FinancePeriodReopenings.CountAsync(item => item.PeriodId == periodId && item.Status == FinanceDecision.Approved);

    private async Task<FinanceCloseMonth> For(Guid companyId, FinancePeriod period, DateOnly today) =>
        new(await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId), period, today);

    /// <summary>Long marks are shortened, so any check may use its whole detail as one.</summary>
    private static string Mark(FinanceCloseFinding finding)
    {
        var seen = finding.Seen ?? finding.Detail;
        return seen.Length <= 100 ? seen : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(seen)));
    }

    /// <summary>One line of the close: a check as this company wants it, or a task of its own.</summary>
    private sealed record Line(string Key, string Name, string Page, Guid? SignerId, Func<FinanceCloseMonth, Task<FinanceCloseFinding>> Look);

    private async Task<List<Line>> Lines(Guid companyId)
    {
        var values = await FinanceSettings.Values(db, companyId);
        return [
            .. checks.OrderBy(item => item.Order).ThenBy(item => item.Key, StringComparer.Ordinal).Select(check => new Line(check.Key, check.Name, check.Page, null, month => Look(check, month, values))),
            .. FinanceSettings.CloseTasks(values).Select(item => new Line(item.Key, item.Task.Name, null, item.Task.SignerId, _ => Task.FromResult(FinanceCloseFinding.ToSign(item.Task.Detail, $"{item.Task.Name}: {item.Task.Detail}")))),
        ];
    }

    private static async Task<FinanceCloseFinding> Look(IFinanceCloseCheck check, FinanceCloseMonth month, Dictionary<string, string> values)
    {
        var how = check.AlwaysRight ? FinanceCloseCheckSettings.Right : values.GetValueOrDefault(FinanceCloseCheckSettings.KeyOf(check), FinanceCloseCheckSettings.Right);
        if (how == FinanceCloseCheckSettings.LeftOut) return FinanceCloseFinding.Ready("Not checked. The settings of the company leave this out.");
        var finding = await check.Look(month);
        return how == FinanceCloseCheckSettings.Sign && finding.State == FinanceCloseState.Blocked ? FinanceCloseFinding.ToSign(finding.Detail) : finding;
    }

    private async Task<List<FinanceCloseTaskDto>> Tasks(Guid companyId, FinancePeriod period, int round, DateOnly today)
    {
        var month = await For(companyId, period, today);
        var signatures = (await db.FinanceCloseSignatures.AsNoTracking().Include(item => item.CreatedBy).Where(item => item.PeriodId == period.Id && item.Round == round).ToListAsync())
            .GroupBy(item => item.Task).ToDictionary(group => group.Key, group => group.MaxBy(item => item.CreatedAt));
        var tasks = new List<FinanceCloseTaskDto>();
        foreach (var check in await Lines(companyId))
        {
            var finding = await check.Look(month);
            var task = new FinanceCloseTaskDto { Key = check.Key, Name = check.Name, Page = check.Page, Detail = finding.Detail, State = finding.State, SignerId = check.SignerId };
            tasks.Add(task);
            if (finding.State != FinanceCloseState.ToSign) continue;
            (task.CanSign, task.Seen) = (true, Mark(finding));
            if (signatures.GetValueOrDefault(check.Key) is not { } signed) continue;
            (task.Result, task.Evidence, task.SignedBy, task.SignedAt) = (signed.Result, signed.Evidence, $"{signed.CreatedBy.FirstName} {signed.CreatedBy.LastName}", signed.CreatedAt);
            task.Outdated = signed.Seen != task.Seen;
            if (!task.Outdated) task.State = signed.Result == FinanceCloseResult.Problem ? FinanceCloseState.Blocked : FinanceCloseState.Ready;
        }
        return tasks;
    }
}
