using AutoMapper;
using DOMAIN.Entities.Procurement.Manufacturers;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.Requisitions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.ApprovedVendorLists;

/// <summary>
/// The default manufacturer of a material bought from a supplier. The current approved vendor list decides it (owner,
/// 2026-12-23): the manufacturer on the supplier's active line for the material. When the list names several, the one marked
/// default on the supplier's record is kept, otherwise the line valid longest. A material the list does not restrict keeps
/// the default marked on the supplier's record.
/// </summary>
public sealed class ApprovedDefaultManufacturers
{
    private readonly Dictionary<(Guid Supplier, Guid Material), List<Guid>> approved;
    private readonly Dictionary<Guid, Manufacturer> manufacturers;
    private readonly HashSet<(Guid Supplier, Guid Material, Guid Manufacturer)> marked;

    private ApprovedDefaultManufacturers(Dictionary<(Guid, Guid), List<Guid>> approved, Dictionary<Guid, Manufacturer> manufacturers,
        HashSet<(Guid, Guid, Guid)> marked) => (this.approved, this.manufacturers, this.marked) = (approved, manufacturers, marked);

    public static async Task<ApprovedDefaultManufacturers> Load(ApplicationDbContext context, IEnumerable<Guid?> materialIds)
    {
        var ids = materialIds.OfType<Guid>().Distinct().ToList();
        var eligibility = ids.Count == 0 ? [] : await ApprovedVendorRules.Eligibility(context, ids, DateTime.UtcNow.Date);
        var approved = eligibility.SelectMany(material => material.Approved.Select(pair => (material.MaterialId, pair)))
            .GroupBy(row => (row.pair.SupplierId, row.MaterialId))
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.pair.ValidityDate).ThenBy(row => row.pair.ManufacturerId)
                .Select(row => row.pair.ManufacturerId).Distinct().ToList());
        var named = approved.Values.SelectMany(rows => rows).Distinct().ToList();
        var manufacturers = named.Count == 0 ? [] : await context.Manufacturers.AsNoTracking().Include(item => item.Country)
            .Where(item => named.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var marks = named.Count == 0 ? [] : await context.SupplierManufacturers.AsNoTracking()
            .Where(link => link.Default && link.MaterialId != null && ids.Contains(link.MaterialId.Value))
            .Select(link => new { link.SupplierId, MaterialId = link.MaterialId.Value, link.ManufacturerId }).ToListAsync();
        return new(approved, manufacturers, marks.Select(link => (link.SupplierId, link.MaterialId, link.ManufacturerId)).ToHashSet());
    }

    /// <summary>The approved default, or null when the list names none for this supplier and material.</summary>
    public Manufacturer For(Guid? supplierId, Guid? materialId)
    {
        if (supplierId is not { } supplier || materialId is not { } material || !approved.TryGetValue((supplier, material), out var rows)) return null;
        var known = rows.Where(manufacturers.ContainsKey).ToList();
        if (known.Count == 0) return null;
        var chosen = known.Where(id => marked.Contains((supplier, material, id))).Select(id => (Guid?)id).FirstOrDefault() ?? known[0];
        return manufacturers[chosen];
    }

    public static async Task Apply(ApplicationDbContext context, IMapper mapper, IReadOnlyCollection<SupplierQuotationRequest> requests)
    {
        var defaults = await Load(context, requests.SelectMany(request => request.Items).Select(item => item.Material?.Id));
        foreach (var request in requests)
            foreach (var item in request.Items)
                if (defaults.For(request.Supplier?.Id, item.Material?.Id) is { } manufacturer)
                    item.DefaultManufacturer = mapper.Map<ManufacturerListDto>(manufacturer);
    }

    public static async Task Apply(ApplicationDbContext context, IMapper mapper, IReadOnlyCollection<SupplierQuotationDto> quotations)
    {
        var defaults = await Load(context, quotations.SelectMany(quotation => quotation.Items).Select(item => item.Material?.Id));
        foreach (var quotation in quotations)
            foreach (var item in quotation.Items)
                if (defaults.For(quotation.Supplier?.Id, item.Material?.Id) is { } manufacturer)
                    item.DefaultManufacturer = mapper.Map<ManufacturerListDto>(manufacturer);
    }

    /// <summary>Marks the approved manufacturer as the default on a supplier's own material rows.</summary>
    public static async Task Apply(ApplicationDbContext context, Guid supplierId, IReadOnlyCollection<SupplierManufacturerDto> rows)
    {
        var defaults = await Load(context, rows.Select(row => row.Material?.Id));
        foreach (var material in rows.GroupBy(row => row.Material?.Id))
        {
            var manufacturer = defaults.For(supplierId, material.Key);
            if (manufacturer is null || material.All(row => row.Manufacturer?.Id != manufacturer.Id)) continue;
            foreach (var row in material) row.Default = row.Manufacturer?.Id == manufacturer.Id;
        }
    }
}
