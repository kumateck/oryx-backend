using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.MaterialSpecifications;
using DOMAIN.Entities.ProductSpecifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

#nullable enable
namespace APP.Services.Forms;

/// <summary>
/// An analytical raw data worksheet belongs to one specification: its product stage's, or its material's.
/// The specification number is read from that specification and never kept on the worksheet.
/// </summary>
internal static class ArdSpecificationLink
{
    internal static async Task<Result<Guid>> ForProduct(ApplicationDbContext db, Guid productId, TestStage stage) =>
        Only(await db.ProductSpecifications.AsNoTracking().Where(spec => spec.ProductId == productId && spec.TestStage == stage)
            .Select(spec => spec.Id).Take(2).ToListAsync(), "ProductArd.Specification", "product stage");

    internal static async Task<Result<Guid>> ForMaterial(ApplicationDbContext db, Guid materialId) =>
        Only(await db.MaterialSpecifications.AsNoTracking().Where(spec => spec.MaterialId == materialId)
            .Select(spec => spec.Id).Take(2).ToListAsync(), "MaterialArd.Specification", "material");

    private static Result<Guid> Only(List<Guid> ids, string code, string owner) => ids.Count switch
    {
        1 => ids[0],
        0 => Error.Validation(code, $"This {owner} has no specification. Create the specification first."),
        _ => Error.Conflict(code, $"This {owner} has more than one specification. Remove the ones no longer used first."),
    };

    /// <summary>Links worksheets that were waiting for a specification to the ones just created.</summary>
    internal static async Task Adopt(ApplicationDbContext db, IReadOnlyCollection<ProductSpecification> created)
    {
        var products = created.Select(spec => spec.ProductId).Distinct().ToList();
        var waiting = await db.ProductAnalyticalRawData.Include(ard => ard.ProductStandardTestProcedure)
            .Where(ard => ard.ProductSpecificationId == null && products.Contains(ard.ProductStandardTestProcedure.ProductId)).ToListAsync();
        foreach (var ard in waiting)
            ard.ProductSpecificationId = created.FirstOrDefault(spec =>
                spec.ProductId == ard.ProductStandardTestProcedure.ProductId && spec.TestStage == ard.Stage)?.Id;
    }

    internal static async Task Adopt(ApplicationDbContext db, IReadOnlyCollection<MaterialSpecification> created)
    {
        var materials = created.Select(spec => spec.MaterialId).Distinct().ToList();
        var waiting = await db.MaterialAnalyticalRawData.Include(ard => ard.MaterialStandardTestProcedure)
            .Where(ard => ard.MaterialSpecificationId == null && materials.Contains(ard.MaterialStandardTestProcedure.MaterialId)).ToListAsync();
        foreach (var ard in waiting)
            ard.MaterialSpecificationId = created.FirstOrDefault(spec => spec.MaterialId == ard.MaterialStandardTestProcedure.MaterialId)?.Id;
    }
}
