using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Routes;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// A procedure's ATR instructions point to its own product's analytical raw data. <see cref="Match"/> finds the receiving
/// product's document for each one before a copy; <see cref="Check"/> refuses a save that still holds anything else.
/// </summary>
internal static class ProductProcedureCopy
{
    internal static async Task<List<ProcedureAtrMatchDto>> Match(ApplicationDbContext db, Guid productId, IReadOnlyCollection<Guid> sourceArdIds)
    {
        var ids = sourceArdIds.Distinct().ToList();
        // A document removed from the sending product still says which stage and kind of test the step needs.
        var sources = await db.ProductAnalyticalRawData.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(ard => ids.Contains(ard.Id)).Select(ard => new { ard.Id, ard.Stage, ard.AnalysisType }).ToDictionaryAsync(ard => ard.Id);
        var own = await db.ProductAnalyticalRawData.IgnoreAutoIncludes().AsNoTracking()
            .Where(ard => ard.DeletedAt == null && ard.ProductStandardTestProcedure.DeletedAt == null && ard.ProductStandardTestProcedure.ProductId == productId)
            .Select(ard => new { ard.Id, ard.Stage, ard.AnalysisType, ard.ProductStandardTestProcedure.StpNumber }).ToListAsync();
        return ids.Select(id =>
        {
            if (!sources.TryGetValue(id, out var source)) return new ProcedureAtrMatchDto { SourceArdId = id, Status = ProcedureAtrMatchStatus.SourceUnavailable };
            var matches = own.Where(ard => ard.Stage == source.Stage && ard.AnalysisType == source.AnalysisType).ToList();
            // The product's own document stays selected even where an older duplicate exists for the stage.
            var match = matches.SingleOrDefault(ard => ard.Id == id) ?? (matches.Count == 1 ? matches[0] : null);
            return new ProcedureAtrMatchDto { SourceArdId = id, Stage = source.Stage, AnalysisType = source.AnalysisType, ArdId = match?.Id, StpNumber = match?.StpNumber,
                Status = match is not null ? ProcedureAtrMatchStatus.Ready : matches.Count == 0 ? ProcedureAtrMatchStatus.Missing : ProcedureAtrMatchStatus.Duplicate };
        }).ToList();
    }

    /// <summary>Refuses rows holding an ATR with no document, a removed document or another product's document, naming every affected step.</summary>
    internal static async Task<Result> Check(ApplicationDbContext db, Guid productId, string productName, IReadOnlyCollection<CreateRouteRequest> rows)
    {
        var atrs = rows.SelectMany(row => row.ResponsibleUsers.Where(party => party.Action == OperationAction.Atr).Select(party => party.ProductAnalyticalRawDataId)
            .Concat(row.ResponsibleRoles.Where(party => party.Action == OperationAction.Atr).Select(party => party.ProductAnalyticalRawDataId))
            .Distinct().Select(ardId => (Row: row, ArdId: ardId))).OrderBy(atr => atr.Row.Order).ToList();
        if (atrs.Count == 0) return Result.Success();
        var ids = atrs.Where(atr => atr.ArdId.HasValue).Select(atr => atr.ArdId.Value).Distinct().ToList();
        var documents = await db.ProductAnalyticalRawData.IgnoreAutoIncludes().AsNoTracking()
            .Where(ard => ard.DeletedAt == null && ard.ProductStandardTestProcedure.DeletedAt == null && ids.Contains(ard.Id))
            .Select(ard => new { ard.Id, ard.ProductStandardTestProcedure.ProductId }).ToDictionaryAsync(ard => ard.Id, ard => ard.ProductId);
        var wrong = atrs.Where(atr => !atr.ArdId.HasValue || !documents.TryGetValue(atr.ArdId.Value, out var owner) || owner != productId).ToList();
        if (wrong.Count == 0) return Result.Success();

        var foreign = wrong.Where(atr => atr.ArdId.HasValue && documents.ContainsKey(atr.ArdId.Value)).Select(atr => atr.ArdId.Value).Distinct().ToList();
        var matches = (await Match(db, productId, foreign)).ToDictionary(match => match.SourceArdId);
        var ownerIds = foreign.Select(id => documents[id]).Distinct().ToList();
        var owners = await db.Products.IgnoreQueryFilters().IgnoreAutoIncludes().Where(product => ownerIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, product => product.Name);
        var operationIds = wrong.Select(atr => atr.Row.OperationId).Distinct().ToList();
        var operations = await db.Operations.IgnoreQueryFilters().IgnoreAutoIncludes().Where(operation => operationIds.Contains(operation.Id))
            .ToDictionaryAsync(operation => operation.Id, operation => operation.Name);

        var problems = wrong.Select(atr =>
        {
            var step = operations.TryGetValue(atr.Row.OperationId, out var name) ? $"Step {atr.Row.Order} ({name})" : $"Step {atr.Row.Order}";
            if (!atr.ArdId.HasValue || atr.ArdId == Guid.Empty) return $"{step} has an ATR with no analytical raw data selected.";
            if (!documents.TryGetValue(atr.ArdId.Value, out var owner)) return $"{step} uses an ATR that has been removed.";
            var match = matches[atr.ArdId.Value];
            var test = Test(match.Stage, match.AnalysisType);
            return $"{step} uses the {test} ATR of {owners.GetValueOrDefault(owner, "another product")}. " + match.Status switch
            {
                ProcedureAtrMatchStatus.Ready => $"Select {productName}'s own {test} ATR.",
                ProcedureAtrMatchStatus.Duplicate => $"{productName} has more than one {test} ATR: ask QC to keep one, or remove this ATR from the procedure.",
                _ => $"{productName} has no {test} ATR: ask QC to create it, or remove this ATR from the procedure.",
            };
        });
        return Error.Validation("Route.AtrProduct", $"The procedure was not saved. {string.Join(" ", problems)}");
    }

    internal static string Test(TestStage? stage, AnalysisType? type) => $"{stage} {type?.ToString().ToLowerInvariant()}";

    /// <summary>The rows to store: analytical raw data belongs to an ATR instruction only.</summary>
    internal static List<CreateRouteRequest> Clean(IEnumerable<CreateRouteRequest> rows)
    {
        static Guid? Ard(OperationAction action, Guid? id) => action == OperationAction.Atr ? id : null;
        return rows.Select(row => new CreateRouteRequest {
            OperationId = row.OperationId, EstimatedTime = row.EstimatedTime, Order = row.Order, IsCritical = row.IsCritical,
            Resources = row.Resources.Select(r => new CreateRouteResource { ResourceId = r.ResourceId }).ToList(),
            WorkCenters = row.WorkCenters.Select(w => new CreateRouteWorkCenter { WorkCenterId = w.WorkCenterId }).ToList(),
            ResponsibleUsers = row.ResponsibleUsers.Select(p => new CreateRouteResponsibleUser { UserId = p.UserId, Action = p.Action, ProductAnalyticalRawDataId = Ard(p.Action, p.ProductAnalyticalRawDataId) }).ToList(),
            ResponsibleRoles = row.ResponsibleRoles.Select(p => new CreateRouteResponsibleRole { RoleId = p.RoleId, Action = p.Action, ProductAnalyticalRawDataId = Ard(p.Action, p.ProductAnalyticalRawDataId) }).ToList(),
        }).ToList();
    }
}
