using System.Data;
using System.Globalization;
using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What a company can set for itself, described once. The page and the checks of a new value follow from it.</summary>
/// <param name="Key">Small letters, dots and dashes, at most 60. History keeps it, so it never changes.</param>
/// <param name="Default">The value of a company that never changed it.</param>
public sealed record FinanceSetting(string Key, string Group, string Name, string Explanation, FinanceSettingKind Kind, string Default,
    IReadOnlyList<FinanceSettingChoiceDto> Choices = null, int? Lowest = null, int? Highest = null, string Unit = null)
{
    public const string On = "on", Off = "off";

    public bool Allows(string value) => Kind switch
    {
        FinanceSettingKind.Switch => value is On or Off,
        FinanceSettingKind.Choice => Choices.Any(item => item.Value == value),
        _ => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= (Lowest ?? 0) && number <= (Highest ?? int.MaxValue) && value == number.ToString(CultureInfo.InvariantCulture),
    };

    public string Words(string value) => value is null ? null : Kind switch
    {
        FinanceSettingKind.Switch => value == On ? "On" : "Off",
        FinanceSettingKind.Choice => Choices.FirstOrDefault(item => item.Value == value)?.Name ?? value,
        _ => Unit is null ? value : $"{value} {Unit}",
    };
}

/// <summary>An area adds its settings by registering one of these: <c>services.AddScoped&lt;IFinanceSettingSource, MySettings&gt;()</c>.</summary>
public interface IFinanceSettingSource { IEnumerable<FinanceSetting> All(); }

/// <summary>
/// The types of document that need a second person, unless the company switched that off. Payment runs, bank accounts of the
/// company and bank details of suppliers are never here: they always need two people.
/// </summary>
public static class FinanceSecondPerson
{
    public const string Entry = "approval.entry", Rate = "approval.rate", PostingRule = "approval.posting-rule", ProductionRate = "approval.production-rate",
        Reopening = "approval.reopening", Close = "approval.close", GroupDealing = "approval.group-dealing", BatchHours = "approval.batch-hours";

    /// <summary>Null when this person may decide it. The setting that counted when the document was made decides, not today's.</summary>
    public static async Task<Error> Refused(ApplicationDbContext db, Guid companyId, string document, Guid preparedBy, Guid actor, DateTime preparedAt, string message) =>
        preparedBy == actor && await Needed(db, companyId, document, preparedAt) ? Error.Forbidden("FinanceLedger.OwnWork", message) : null;

    public static async Task<bool> Needed(ApplicationDbContext db, Guid companyId, string document, DateTime moment) =>
        await FinanceSettings.Value(db, companyId, document, FinanceSetting.On, moment) != FinanceSetting.Off;
}

public sealed class FinanceSecondPersonSettings : IFinanceSettingSource
{
    public IEnumerable<FinanceSetting> All()
    {
        yield return Of(FinanceSecondPerson.Entry, "Ledger entries");
        yield return Of(FinanceSecondPerson.Rate, "Exchange rates");
        yield return Of(FinanceSecondPerson.PostingRule, "Posting rules");
        yield return Of(FinanceSecondPerson.ProductionRate, "Labour and overhead rates");
        yield return Of(FinanceSecondPerson.BatchHours, "Hours of a production batch");
        yield return Of(FinanceSecondPerson.Close, "Closing a month", "On: a person who signed a task of the month cannot close it.");
        yield return Of(FinanceSecondPerson.Reopening, "Opening a closed month again");
        yield return Of(FinanceSecondPerson.GroupDealing, "Dealings with group companies", "On: the person who prepared a dealing cannot send it. The other company always accepts through another person.");
    }

    public static FinanceSetting Of(string key, string name, string explanation = "On: the person who prepared it cannot approve it.") =>
        new(key, "Second person", name, explanation, FinanceSettingKind.Switch, FinanceSetting.On);
}

/// <summary>How each check of the month close counts for a company.</summary>
public sealed class FinanceCloseCheckSettings(IEnumerable<IFinanceCloseCheck> checks) : IFinanceSettingSource
{
    public const string Right = "right", Sign = "sign", LeftOut = "left-out";

    public static string KeyOf(IFinanceCloseCheck check) => $"close.{check.Key}";

    public IEnumerable<FinanceSetting> All() => checks.Where(item => !item.AlwaysRight).OrderBy(item => item.Order).ThenBy(item => item.Key, StringComparer.Ordinal).Select(item =>
        new FinanceSetting(KeyOf(item), "Month close", item.Name, "What happens when this check finds a problem.", FinanceSettingKind.Choice, Right,
            [new() { Value = Right, Name = "The month cannot close" }, new() { Value = Sign, Name = "A person may sign it with a reason" }, new() { Value = LeftOut, Name = "Not checked" }]));
}

/// <summary>The settings of a company. Every change needs another person; that rule itself has no switch.</summary>
public sealed class FinanceSettings(ApplicationDbContext db, IEnumerable<IFinanceSettingSource> sources)
{
    private const string TaskPrefix = "task.";

    /// <summary>The value in use at a moment, or now.</summary>
    public static async Task<string> Value(ApplicationDbContext db, Guid companyId, string key, string standard, DateTime? moment = null) =>
        await db.FinanceSettingChanges.AsNoTracking().Where(item => item.CompanyId == companyId && item.Key == key && item.Status == FinanceDecision.Approved && (moment == null || item.DecidedAt <= moment))
            .OrderByDescending(item => item.DecidedAt).Select(item => item.Value).FirstOrDefaultAsync() ?? standard;

    /// <summary>Every value a company changed, by key.</summary>
    internal static async Task<Dictionary<string, string>> Values(ApplicationDbContext db, Guid companyId) =>
        (await db.FinanceSettingChanges.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).Select(item => new { item.Key, item.Value, item.DecidedAt }).ToListAsync())
            .GroupBy(item => item.Key).ToDictionary(group => group.Key, group => group.MaxBy(item => item.DecidedAt).Value);

    /// <summary>The company's own close tasks that are in use, by the key their signatures carry.</summary>
    internal static List<(string Key, FinanceOwnCloseTask Task)> CloseTasks(Dictionary<string, string> values) =>
        values.Where(item => item.Key.StartsWith(TaskPrefix, StringComparison.Ordinal)).Select(item => (item.Key, Read(item.Value))).Where(item => item.Item2.InUse)
            .OrderBy(item => item.Item2.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Key, StringComparer.Ordinal).ToList();

    private static FinanceOwnCloseTask Read(string value) => JsonSerializer.Deserialize<FinanceOwnCloseTask>(value, JsonSerializerOptions.Web);

    private List<FinanceSetting> Known() => sources.SelectMany(item => item.All()).ToList();

    public async Task<Result<FinanceSettingsDto>> Read(Guid companyId, Guid actor)
    {
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var known = Known();
        var values = await Values(db, companyId);
        var changes = await db.FinanceSettingChanges.AsNoTracking().Where(item => item.CompanyId == companyId).OrderByDescending(item => item.CreatedAt).Take(200)
            .Include(item => item.CreatedBy).Include(item => item.DecidedBy).ToListAsync();
        var waiting = (await db.FinanceSettingChanges.Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval).Select(item => item.Key).ToListAsync()).ToHashSet();
        var tasks = CloseTasks(values);
        var signers = tasks.Select(item => item.Task.SignerId).OfType<Guid>()
            .Concat(changes.Where(item => item.Key.StartsWith(TaskPrefix, StringComparison.Ordinal)).SelectMany(item => new[] { item.OldValue, item.Value }).Where(item => item is not null).Select(item => Read(item).SignerId).OfType<Guid>())
            .Distinct().ToList();
        var names = await db.Users.Where(item => signers.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.FirstName + " " + item.LastName);
        string Words(string key, string value)
        {
            if (value is null) return null;
            if (!key.StartsWith(TaskPrefix, StringComparison.Ordinal)) return known.FirstOrDefault(item => item.Key == key)?.Words(value) ?? value;
            var task = Read(value);
            return !task.InUse ? "Not in use" : $"{task.Name}. {task.Detail}{(task.SignerId is { } id ? $" Signed by {names.GetValueOrDefault(id, "a person")}." : "")}";
        }
        return new FinanceSettingsDto
        {
            Settings = known.Select(item => new FinanceSettingDto
            {
                Key = item.Key, Group = item.Group, Name = item.Name, Explanation = item.Explanation, Kind = item.Kind, Value = values.GetValueOrDefault(item.Key, item.Default), Default = item.Default,
                Choices = [.. item.Choices ?? []], Lowest = item.Lowest, Highest = item.Highest, Unit = item.Unit, ChangeWaits = waiting.Contains(item.Key),
            }).ToList(),
            CloseTasks = tasks.Select(item => new FinanceOwnCloseTaskDto
            {
                Id = Guid.ParseExact(item.Key[TaskPrefix.Length..], "N"), Name = item.Task.Name, Detail = item.Task.Detail, SignerId = item.Task.SignerId,
                Signer = item.Task.SignerId is { } id ? names.GetValueOrDefault(id) : null, ChangeWaits = waiting.Contains(item.Key),
            }).ToList(),
            People = await db.FinanceCompanyMembers.Where(item => item.CompanyId == companyId).OrderBy(item => item.User.FirstName).ThenBy(item => item.User.LastName)
                .Select(item => new FinanceSettingPersonDto { Id = item.UserId, Name = item.User.FirstName + " " + item.User.LastName }).ToListAsync(),
            Changes = changes.Select(item => new FinanceSettingChangeDto
            {
                Id = item.Id, Key = item.Key, Name = item.Key.StartsWith(TaskPrefix, StringComparison.Ordinal) ? $"Close task: {Read(item.Value).Name}" : known.FirstOrDefault(other => other.Key == item.Key) is { } setting ? $"{setting.Group}: {setting.Name}" : item.Key,
                OldValue = Words(item.Key, item.OldValue), Value = Words(item.Key, item.Value), Reason = item.Reason, Status = item.Status, CreatedById = item.CreatedById,
                CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}", CreatedAt = item.CreatedAt, DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}",
                DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
            }).ToList(),
        };
    }

    public Task<Result<Guid>> Ask(Guid companyId, ChangeFinanceSettingRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanChangeFinanceSettings, actor, companyId, async () =>
        {
            if (Known().FirstOrDefault(item => item.Key == request.Key) is not { } setting) return Error.NotFound("FinanceLedger.Setting", "The setting was not found.");
            if (request.Value is null || !setting.Allows(request.Value))
                return Error.Validation("FinanceLedger.SettingValue", setting.Kind == FinanceSettingKind.Number ? $"Enter a whole number from {setting.Lowest ?? 0} to {setting.Highest ?? int.MaxValue}." : "Choose one of the values.");
            return await Add(companyId, setting.Key, await Value(db, companyId, setting.Key, setting.Default), request.Value, request.Reason, actor);
        });

    public Task<Result<Guid>> AskCloseTask(Guid companyId, ChangeFinanceCloseTaskRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanChangeFinanceSettings, actor, companyId, async () =>
        {
            var (name, detail) = (request.Name?.Trim(), request.Detail?.Trim());
            if (string.IsNullOrEmpty(name) || name.Length > 150) return Error.Validation("FinanceLedger.CloseTaskName", "Give the task a name of at most 150 characters.");
            if (string.IsNullOrEmpty(detail) || detail.Length > 500) return Error.Validation("FinanceLedger.CloseTaskDetail", "Say what to do, within 500 characters.");
            if (request.SignerId is { } signer && !await FinanceLedgerWork.IsMember(db, companyId, signer)) return Error.Validation("FinanceLedger.CloseTaskSigner", "The person who signs must have access to this company.");
            if (request.Id is null && !request.InUse) return Error.Validation("FinanceLedger.CloseTaskUse", "A new task is in use.");
            var key = $"{TaskPrefix}{request.Id ?? Guid.NewGuid():N}";
            var old = await Value(db, companyId, key, null);
            if (request.Id is not null && old is null) return Error.NotFound("FinanceLedger.CloseTask", "The task was not found.");
            return await Add(companyId, key, old, JsonSerializer.Serialize(new FinanceOwnCloseTask { Name = name, Detail = detail, SignerId = request.SignerId, InUse = request.InUse }, JsonSerializerOptions.Web), request.Reason, actor);
        });

    private async Task<Result<Guid>> Add(Guid companyId, string key, string old, string value, string reason, Guid actor)
    {
        reason = reason?.Trim();
        if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
        if (old == value) return Error.Validation("FinanceLedger.SettingSame", "This is already the value in use.");
        if (await db.FinanceSettingChanges.AnyAsync(item => item.CompanyId == companyId && item.Key == key && item.Status == FinanceDecision.AwaitingApproval))
            return Error.Conflict("FinanceLedger.SettingWaits", "A change of this setting already waits. Decide it first.");
        var change = new FinanceSettingChange { Id = Guid.NewGuid(), CompanyId = companyId, Key = key, OldValue = old, Value = value, Reason = reason, CreatedAt = DateTime.UtcNow, CreatedById = actor };
        db.FinanceSettingChanges.Add(change);
        await db.SaveChangesAsync();
        return change.Id;
    }

    /// <summary>The person who asked may only withdraw, by rejecting.</summary>
    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceSettings : PermissionKeys.CanRejectFinanceSettings, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var change = await db.FinanceSettingChanges.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (change is null) return Error.NotFound("FinanceLedger.SettingChange", "The change was not found.");
            if (change.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This change is already decided.");
            if (decision == FinanceDecision.Approved && change.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a change of a setting.");
            (change.Status, change.DecidedAt, change.DecidedById, change.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return change.Id;
        });
}
