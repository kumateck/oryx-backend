using APP.Services.Rnd;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Repository;

/// <summary>Approval is what starts development. A redevelopment keeps a copy of the product as it was at that moment.</summary>
internal static class RndProjectApproval
{
    internal static bool CanDecide(RndProject project) => project.Status is RndProjectStatus.Intake or RndProjectStatus.FeasibilityReview;

    internal static async Task Apply(ApplicationDbContext context, RndProject project)
    {
        (project.Approved, project.Status) = (true, RndProjectStatus.InDevelopment);
        if (project.Purpose != RndProjectPurpose.Redevelopment || project.BaselineAt is not null || project.ProductId is not { } productId) return;
        var product = await context.Products.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(item => item.Id == productId);
        if (product is null) return;
        var bom = await ActiveBom(context, productId);
        project.BaselineJson = RndJson.Write(new RndProjectBaseline
        {
            ProductCode = product.Code, ProductName = product.Name, GenericName = product.GenericName, MasterFormulaNumber = product.MasterFormulaNumber,
            BillOfMaterialsVersion = bom.Version, Lines = bom.Lines,
        });
        project.BaselineAt = DateTime.UtcNow;
    }

    internal static async Task<(int? Version, List<RndDraftBomLineDto> Lines)> ActiveBom(ApplicationDbContext context, Guid productId)
    {
        var link = await context.ProductBillOfMaterials.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.ProductId == productId && item.IsActive && item.DeletedAt == null).OrderByDescending(item => item.EffectiveDate)
            .Select(item => new { item.Version, item.BillOfMaterialId }).FirstOrDefaultAsync();
        if (link is null) return (null, []);
        var lines = await context.BillOfMaterialItems.IgnoreQueryFilters().AsNoTracking().Where(item => item.BillOfMaterialId == link.BillOfMaterialId && item.DeletedAt == null)
            .OrderBy(item => item.Order).Select(item => new RndDraftBomLineDto
            {
                Order = item.Order, MaterialId = item.MaterialId, MaterialCode = item.Material.Code, MaterialName = item.Material.Name, Grade = item.Grade,
                BaseQuantity = item.BaseQuantity, PrescribedQuantity = item.PrescribedQuantity, Unit = item.BaseUoM.Symbol,
            }).ToListAsync();
        return (link.Version, lines);
    }
}
