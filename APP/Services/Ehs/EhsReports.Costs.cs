using System.Globalization;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What an incident cost. Costs are a part of the incident: locked with it, and never posted to finance. They and their history need their own key to be seen.</summary>
public sealed partial class EhsReports
{
    private const decimal MostOfCost = 1_000_000_000;
    private static readonly Error NoCost = Error.NotFound("Ehs.Cost", "This cost was not found in the incident.");

    public Task<Result<Guid>> AddCost(Guid id, SaveEhsIncidentCostRequest request, Guid actor) => ChangeCosts(id, PermissionKeys.CanCreateIncidentCost, request.Version, actor, async report =>
    {
        var cost = new EhsIncidentCost { Id = Guid.NewGuid(), ReportId = report.Id };
        if (await Fill(cost, request) is { } problem) return problem;
        db.EhsIncidentCosts.Add(cost);
        NoteCost(report, "Cost added", null, await Describe(cost), cost.Id);
        return null;
    });

    public Task<Result<Guid>> SaveCost(Guid id, Guid costId, SaveEhsIncidentCostRequest request, Guid actor) => ChangeCosts(id, PermissionKeys.CanEditIncidentCost, request.Version, actor, async report =>
    {
        var cost = await db.EhsIncidentCosts.FirstOrDefaultAsync(item => item.Id == costId && item.ReportId == id);
        if (cost is null) return NoCost;
        var before = await Values(cost);
        if (await Fill(cost, request) is { } problem) return problem;
        foreach (var ((field, was), (_, now)) in before.Zip(await Values(cost)))
            if (was != now) NoteCost(report, field, was, now, cost.Id);
        return null;
    });

    public Task<Result<Guid>> RemoveCost(Guid id, Guid costId, int version, Guid actor) => ChangeCosts(id, PermissionKeys.CanDeleteIncidentCost, version, actor, async report =>
    {
        var cost = await db.EhsIncidentCosts.FirstOrDefaultAsync(item => item.Id == costId && item.ReportId == id);
        if (cost is null) return NoCost;
        NoteCost(report, "Cost removed", await Describe(cost), null, cost.Id);
        db.EhsIncidentCosts.Remove(cost);
        return null;
    });

    private Task<Result<Guid>> ChangeCosts(Guid id, string key, int version, Guid actor, Func<EhsReport, Task<Error>> change) =>
        Change(EhsReportKind.Incident, id, key, version, actor, async (report, access) =>
            // Somebody who cannot see the costs would change them without knowing what is there.
            !access.Holds(PermissionKeys.CanViewIncidentCosts) ? EhsWork.Refused(PermissionKeys.CanViewIncidentCosts) : Closed(report) ?? await change(report));

    private async Task<Error> Fill(EhsIncidentCost cost, SaveEhsIncidentCostRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || TooLong(request.Title, 200)) return Error.Validation("Ehs.Title", "Give the cost a title of 200 characters or fewer.");
        if (TooLong(request.Notes, 2000)) return Error.Validation("Ehs.TooLong", "Keep the notes to 2000 characters or fewer.");
        if (request.Date.Year < 2000 || request.Date > DateOnly.FromDateTime(DateTime.UtcNow)) return Error.Validation("Ehs.Day", "Choose the day of the cost, today or earlier.");
        if (Wrong(request.Rate)) return Error.Validation("Ehs.Rate", "Enter a rate above zero, with at most four decimals.");
        if (Wrong(request.Quantity)) return Error.Validation("Ehs.Quantity", "Enter a quantity above zero, with at most four decimals.");
        var total = Math.Round(request.Rate * request.Quantity, 2, MidpointRounding.AwayFromZero);
        if (total == 0) return Error.Validation("Ehs.Total", "The total is less than 0.01. Enter a higher rate or quantity.");
        await EhsWork.Lock(db, "lists");
        if (!await Chosen(EhsListKind.CostType, [request.TypeId], [cost.TypeId])) return Error.Validation("Ehs.Type", "Choose the type of cost from the list.");
        if (request.CurrencyId == Guid.Empty || request.CurrencyId != cost.CurrencyId && !await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("Ehs.Currency", "Choose a currency from the list.");
        if (request.ActionId is { } action && action != cost.ActionId && !await db.EhsActions.AnyAsync(item => item.Id == action && item.ReportId == cost.ReportId))
            return Error.Validation("Ehs.Action", "Choose one of the actions of this incident.");

        cost.Title = request.Title.Trim();
        cost.TypeId = request.TypeId;
        cost.CurrencyId = request.CurrencyId;
        cost.Date = request.Date;
        (cost.Rate, cost.Quantity, cost.Total) = (request.Rate, request.Quantity, total);
        cost.Notes = Clean(request.Notes);
        cost.ActionId = request.ActionId;
        return null;

        static bool Wrong(decimal amount) => amount is <= 0 or > MostOfCost || decimal.Round(amount, 4) != amount;
    }

    private async Task<List<(string Field, string Value)>> Values(EhsIncidentCost cost) =>
    [
        ("Cost title", cost.Title), ("Cost type", await Names([cost.TypeId])), ("Cost currency", await CurrencyOf(cost)), ("Cost date", cost.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
        ("Cost rate", Amount(cost.Rate)), ("Cost quantity", Amount(cost.Quantity)), ("Cost total", Amount(cost.Total)), ("Cost notes", cost.Notes),
        ("Cost action", cost.ActionId is null ? null : await db.EhsActions.IgnoreQueryFilters().Where(item => item.Id == cost.ActionId).Select(item => item.Number).FirstOrDefaultAsync()),
    ];

    private async Task<string> Describe(EhsIncidentCost cost) => $"{cost.Title}: {Amount(cost.Rate)} × {Amount(cost.Quantity)} = {Amount(cost.Total)} {await CurrencyOf(cost)}".Trim();

    private Task<string> CurrencyOf(EhsIncidentCost cost) => db.Currencies.IgnoreQueryFilters().Where(item => item.Id == cost.CurrencyId).Select(item => item.Name).FirstOrDefaultAsync();

    private static string Amount(decimal amount) => amount.ToString("#,##0.00##", CultureInfo.InvariantCulture);

    private void NoteCost(EhsReport report, string change, string was, string now, Guid cost) =>
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), ReportId = report.Id, PartId = cost, Change = change, OldValue = was, NewValue = now, AboutCosts = true });
}
