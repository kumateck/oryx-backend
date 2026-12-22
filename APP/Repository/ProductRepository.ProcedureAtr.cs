using APP.Services.Authorization;
using APP.Services.NotificationService;
using APP.Utils;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Routes;
using DOMAIN.Entities.Users;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class ProductRepository
{
    public async Task<Result<List<ProcedureAtrMatchDto>>> GetProcedureAtrMatches(Guid productId, List<Guid> sourceArdIds)
    {
        if (await DeletedProductGuard.Refuse(context, productId) is { } deleted) return deleted;
        if (!await context.Products.AnyAsync(product => product.Id == productId)) return ProductErrors.NotFound(productId);
        return await ProductProcedureCopy.Match(context, productId, sourceArdIds ?? []);
    }

    /// <summary>
    /// Alerts everyone who may create product analytical raw data that this product needs some before a procedure can be copied to it.
    /// Whoever may change the product's procedure may ask. The same document is asked for once a day at most.
    /// </summary>
    public async Task<Result> RequestProcedureAtr(RequestProcedureAtrRequest request, Guid productId, Guid userId, string permissionContext = null)
    {
        if (await DeletedProductGuard.Refuse(context, productId) is { } deleted) return deleted;
        var grants = await CurrentPermissionSet.Load(context, userId);
        ProductVerb[] changes = [ProductVerb.Add, ProductVerb.Edit, ProductVerb.Delete];
        if (!changes.Any(verb => ProductPermissions.Key(ProductPermissions.Parse(permissionContext), ProductSection.Procedure, verb) is { } key && grants.Contains(key)))
            return Error.Forbidden("Product.Permission", "You need permission to change this product's procedure before asking QC for its ATR.");
        var product = await context.Products.IgnoreAutoIncludes().AsNoTracking().Where(item => item.Id == productId)
            .Select(item => new { item.Code, item.Name }).FirstOrDefaultAsync();
        if (product is null) return ProductErrors.NotFound(productId);

        var matches = await ProductProcedureCopy.Match(context, productId, request?.SourceArdIds ?? []);
        if (matches.Count == 0 || matches.Any(match => match.Status is ProcedureAtrMatchStatus.SourceUnavailable))
            return Error.Validation("Route.AtrRequest", "Choose the ATRs the product is missing. An ATR removed from the original procedure cannot be asked for.");
        var needed = matches.Where(match => match.Status is not ProcedureAtrMatchStatus.Ready).DistinctBy(match => (match.Stage, match.AnalysisType)).ToList();
        if (needed.Count == 0) return Error.Conflict("Route.AtrRequest", $"{product.Name} already has these ATRs. Check again to use them.");
        var creators = await PermissionHolders.Query(context, [PermissionKeys.CanCreateProductArd]).IgnoreAutoIncludes().Select(user => user.Id).ToListAsync();
        if (creators.Count == 0)
            return Error.Conflict("Route.AtrRequest", "Nobody in QC can create product analytical raw data yet. Ask an administrator to give someone that permission.");

        var sender = await context.Users.IgnoreAutoIncludes().Where(user => user.Id == userId).Select(user => $"{user.FirstName} {user.LastName}").FirstOrDefaultAsync();
        var keys = needed.ToDictionary(match => $"procedure-atr:{productId:N}:{match.Stage}:{match.AnalysisType}:{match.Status}:{DateTime.UtcNow:yyyyMMdd}");
        var asked = await context.Set<AlertDispatchRequest>().Where(alert => keys.Keys.Contains(alert.SourceKey)).Select(alert => alert.SourceKey).ToListAsync();
        foreach (var (key, match) in keys.Where(item => !asked.Contains(item.Key)))
        {
            var test = ProductProcedureCopy.Test(match.Stage, match.AnalysisType);
            var need = match.Status == ProcedureAtrMatchStatus.Missing ? $"has no {test} ATR. Create its analytical raw data" : $"has more than one {test} ATR. Keep only the current one";
            new AlertRequestStager(context).Stage($"{product.Code} {product.Name} {need} so that a procedure can be copied to it. Asked by {sender}.",
                NotificationType.ProductAtrNeeded, users: creators.Select(id => new User { Id = id }).ToList(), sourceKey: key,
                relatedEntityType: "Product", relatedEntityId: productId, relatedEntityCode: product.Code, relatedEntityName: product.Name);
        }
        return Result.Success();
    }
}
