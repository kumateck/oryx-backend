using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Materials;

/// <summary>
/// Whether a supplier supplies a material in a quantity unit. The approved vendor list links suppliers to materials
/// without a unit, and quotations count in the material's stock unit (mg) where the supplier's record may say kg, so a
/// link without a unit, or with one that converts to the unit asked for, counts.
/// </summary>
public static class SupplierMaterialAssociation
{
    public static async Task<bool> Exists(ApplicationDbContext context, Guid supplierId, Guid materialId, Guid uomId)
    {
        var links = await context.SupplierManufacturers.AsNoTracking()
            .Where(link => link.SupplierId == supplierId && link.MaterialId == materialId)
            .Select(link => new { link.UoMId, Symbol = link.UoM.Symbol }).ToListAsync();
        if (links.Any(link => link.UoMId is null || link.UoMId == uomId)) return true;
        if (links.Count == 0) return false;
        var symbol = await context.UnitOfMeasures.Where(unit => unit.Id == uomId).Select(unit => unit.Symbol).FirstOrDefaultAsync();
        return links.Any(link => UomConverter.CanPrice(symbol, link.Symbol));
    }
}
