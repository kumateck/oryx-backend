using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Routes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;

namespace APP.Repository;

public partial class ProductRepository
{
    private static readonly Error ReleaseTestsChanged = Error.Conflict("ReleaseTests.Changed",
        "The required tests changed since you opened them. Load them again before changing them.");

    public async Task<Result<ProductReleaseTestsDto>> GetProductReleaseTests(Guid productId)
    {
        if (!await context.Products.IgnoreAutoIncludes().AnyAsync(product => product.Id == productId)) return ProductErrors.NotFound(productId);
        var history = await context.ProductReleaseTestRevisions.AsNoTracking().Where(item => item.ProductId == productId)
            .OrderByDescending(item => item.Number)
            .Select(item => new ProductReleaseTestRevisionDto
            {
                Number = item.Number, Intermediate = item.Intermediate, Bulk = item.Bulk, Finished = item.Finished,
                Reason = item.Reason, ChangedAt = item.ChangedAt,
                ChangedBy = new CollectionItemDto { Id = item.ChangedById, Name = item.ChangedBy.FirstName + " " + item.ChangedBy.LastName },
            }).ToListAsync();
        var current = history.FirstOrDefault();
        var result = new ProductReleaseTestsDto
        {
            Number = current?.Number ?? 0, Intermediate = current?.Intermediate ?? false, Bulk = current?.Bulk ?? false,
            Finished = current?.Finished ?? true, History = history,
            FinishedMicrobialRequired = await FinishedMicrobialRequired(productId),
        };
        result.Gaps = await ReleaseTestGaps(productId, result);
        return result;
    }

    public async Task<Result> UpdateProductReleaseTests(Guid productId, UpdateProductReleaseTestsRequest request, Guid userId)
    {
        if (await DeletedProductGuard.Refuse(context, productId) is { } deleted) return deleted;
        if (!await context.Products.IgnoreAutoIncludes().AnyAsync(product => product.Id == productId)) return ProductErrors.NotFound(productId);
        var reason = request.Reason?.Trim();
        if (reason is not { Length: >= 3 and <= 500 })
            return Error.Validation("ReleaseTests.Reason", "Give the reason for this change, in 3 to 500 characters.");
        if (!request.Intermediate && !request.Bulk && !request.Finished)
            return Error.Validation("ReleaseTests.Stages", "At least one stage must be tested before a batch can be released.");
        var current = await context.ProductReleaseTestRevisions.AsNoTracking().Where(item => item.ProductId == productId)
            .OrderByDescending(item => item.Number).FirstOrDefaultAsync();
        if ((current?.Number ?? 0) != request.SeenNumber) return ReleaseTestsChanged;
        if (current is not null && (current.Intermediate, current.Bulk, current.Finished) == (request.Intermediate, request.Bulk, request.Finished))
            return Error.Validation("ReleaseTests.Unchanged", "Nothing was changed.");
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanEditProductReleaseTests))
            return Error.Forbidden("ReleaseTests.Permission", "You need permission to change the tests required for release.");

        context.ProductReleaseTestRevisions.Add(new ProductReleaseTestRevision
        {
            Id = Guid.NewGuid(), ProductId = productId, Number = request.SeenNumber + 1, Intermediate = request.Intermediate,
            Bulk = request.Bulk, Finished = request.Finished, Reason = reason, ChangedById = userId, ChangedAt = DateTime.UtcNow,
        });
        try { await context.SaveChangesAsync(); }
        // Two people saved at once: the number is unique for a product, so the second is told to look again.
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            context.ChangeTracker.Clear();
            return ReleaseTestsChanged;
        }
        return Result.Success();
    }

    // The same choice a test request makes: the latest verified requirement decides.
    private async Task<bool> FinishedMicrobialRequired(Guid productId) => await context.MicrobialRequirements.IgnoreAutoIncludes().AsNoTracking()
        .Where(item => item.Subject == RequirementSubject.Product && item.ProductId == productId && item.Stage == TestStage.Finished && item.IsVerified)
        .OrderByDescending(item => item.VerifiedAt).ThenByDescending(item => item.CreatedAt)
        .Select(item => item.Required).FirstOrDefaultAsync();

    /// <summary>What would stop a required test from being requested for a new batch of the product.</summary>
    private async Task<List<ReleaseTestGapDto>> ReleaseTestGaps(Guid productId, ProductReleaseTestsDto tests)
    {
        var documents = await context.ProductAnalyticalRawData.IgnoreAutoIncludes().AsNoTracking()
            .Where(ard => ard.IsVerified && ard.ProductStandardTestProcedure.ProductId == productId)
            .Select(ard => new { ard.Stage, ard.AnalysisType }).ToListAsync();
        // Only a critical step can hold a test request, given by its people or its roles.
        var asked = await context.Routes.IgnoreAutoIncludes().AsNoTracking().Where(route => route.ProductId == productId && route.IsCritical)
            .SelectMany(route => route.ResponsibleUsers.Where(party => party.Action == OperationAction.Atr && party.ProductAnalyticalRawDataId != null)
                .Select(party => party.ProductAnalyticalRawData.Stage)).Distinct().ToListAsync();
        asked.AddRange(await context.Routes.IgnoreAutoIncludes().AsNoTracking().Where(route => route.ProductId == productId && route.IsCritical)
            .SelectMany(route => route.ResponsibleRoles.Where(party => party.Action == OperationAction.Atr && party.ProductAnalyticalRawDataId != null)
                .Select(party => party.ProductAnalyticalRawData.Stage)).Distinct().ToListAsync());

        var gaps = new List<ReleaseTestGapDto>();
        foreach (var (stage, required) in new[] { (TestStage.Intermediate, tests.Intermediate), (TestStage.Bulk, tests.Bulk), (TestStage.Finished, tests.Finished) })
        {
            if (!required) continue;
            foreach (var type in stage == TestStage.Finished && tests.FinishedMicrobialRequired ? new[] { AnalysisType.Chemical, AnalysisType.Microbial } : [AnalysisType.Chemical])
                if (documents.Count(item => item.Stage == stage && item.AnalysisType == type) != 1)
                    gaps.Add(new() { Stage = stage, Kind = ReleaseTestGapKind.AnalyticalRawData, AnalysisType = type });
            if (!asked.Contains(stage)) gaps.Add(new() { Stage = stage, Kind = ReleaseTestGapKind.ProcedureStep });
        }
        return gaps;
    }
}
