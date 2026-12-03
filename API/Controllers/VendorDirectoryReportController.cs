using APP.Utils;
using DOMAIN.Entities.Reports.Procurement;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API.Controllers;

[Route("api/v{version:apiVersion}/report")]
[ApiController]
public sealed class VendorDirectoryReportController(ApplicationDbContext context) : ControllerBase
{
    [HttpGet("supplier-directory", Name = "GetSupplierDirectoryReport")]
    [Authorize(PermissionKeys.CanViewSupplierDirectoryReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<SupplierDirectoryRow>))]
    public async Task<IResult> Suppliers(CancellationToken cancellationToken) =>
        TypedResults.Ok(await context.Suppliers.AsNoTracking()
            .OrderBy(supplier => supplier.Name).ThenBy(supplier => supplier.Id)
            .Select(supplier => new SupplierDirectoryRow(supplier.Id, supplier.Name, supplier.Type,
                supplier.Country == null ? null : supplier.Country.Name,
                supplier.Currency == null ? null : supplier.Currency.Name,
                supplier.Address, supplier.ContactPerson, supplier.Email, supplier.ContactNumber))
            .ToListAsync(cancellationToken));

    [HttpGet("manufacturer-directory", Name = "GetManufacturerDirectoryReport")]
    [Authorize(PermissionKeys.CanViewManufacturerDirectoryReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ManufacturerDirectoryRow>))]
    public async Task<IResult> Manufacturers(CancellationToken cancellationToken) =>
        TypedResults.Ok(await context.Manufacturers.AsNoTracking()
            .OrderBy(manufacturer => manufacturer.Name).ThenBy(manufacturer => manufacturer.Id)
            .Select(manufacturer => new ManufacturerDirectoryRow(manufacturer.Id, manufacturer.Name,
                manufacturer.Country == null ? null : manufacturer.Country.Name, manufacturer.Email,
                manufacturer.Address, manufacturer.ApprovedAt, manufacturer.ValidityDate))
            .ToListAsync(cancellationToken));
}
