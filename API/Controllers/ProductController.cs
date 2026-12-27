using API.Authorization;
using APP.Services.Authorization;
using API.Filters;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Equipments;
using DOMAIN.Entities.Routes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[Route("api/v{version:apiVersion}/product")]
[ApiController]
[Authorize]
public class ProductController(IProductRepository repository) : ControllerBase
{
    // Product CRUD operations (existing)

    /// <summary>
    /// Creates a new product.
    /// </summary>
    [HttpPost]
    [ProductPermission(ProductSection.Info, ProductVerb.Create)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateProduct([FromBody] CreateProductRequest request, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateProduct(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific product by its ID.
    /// </summary>
    [HttpGet("{productId}")]
    [AnyPermission("CanCreateProductionProduct", "CanViewApprovedProducts", "CanViewFgProducts", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProduct(Guid productId)
    {
        var result = await repository.GetProduct(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of products.
    /// </summary>
    [ReportHistory(PermissionKeys.CanViewQcAndQaReport, PermissionKeys.CanViewFgtnReport, OrAnyHubReport = true)]
    [HttpGet]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanCreateProductionProduct", "CanCreateRndAnalyticalMethod", "CanCreateRndProject", "CanEditProductSchedule", "CanEditRndAnalyticalMethod", "CanEditRndProject", "CanLinkRndProjectProduct", "CanRemoveProductsFromProductSchedule", "CanViewCustomers", "CanViewFgProducts", "CanViewFgtnReport", "CanViewHumanResourcesReport", "CanViewPlannedProducts", "CanViewProcurementReport", "CanViewProductSchedules", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts", "CanViewQcAndQaReport", "CanViewRoutineSetup", "CanViewRoutineTests", "CanViewStoreAndInventoryReport", "CanViewWarehouseReport", "CanViewWaterQuality", OrAnyHubReport = true)]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<ProductListDto>>)
    )]
    public async Task<IResult> GetProducts(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] Division? division = null,
        [FromQuery] string category = null,
        [FromQuery] bool? isVerified = null
    )
    {
        var result = await repository.GetProducts(
            page,
            pageSize,
            searchQuery,
            departmentId,
            division,
            category,
            isVerified
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of product categories.
    /// </summary>
    [HttpGet("categories")]
    [AnyPermission("CanViewProductCategories", "CanViewProductionProducts", "CanCreateProductionProduct")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductCategory>))]
    public async Task<IResult> GetProductCategories()
    {
        var result = await repository.GetProductCategories();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific product by its ID.
    /// </summary>
    [HttpPut("{productId}")]
    [ProductPermission(ProductSection.Info, ProductVerb.Edit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateProduct(
        [FromBody] UpdateProductRequest request,
        Guid productId
    , [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateProduct(request, productId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific product package description by its ID.
    /// </summary>
    [HttpPut("package-description/{productId}")]
    [ProductPermission(ProductSection.PackingOrder, ProductVerb.Edit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateProductPackage(
        [FromBody] UpdateProductPackageDescriptionRequest request,
        Guid productId
    , [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateProductPackageDescription(
            request,
            productId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific product by its ID.
    /// </summary>
    [HttpDelete("{productId}")]
    [ProductPermission(ProductSection.Info, ProductVerb.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteProduct(Guid productId, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteProduct(productId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the active bom for the product.
    /// </summary>
    [HttpGet("{productId}/bom")]
    [AnyPermission("CanCreateProductionProduct", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductBillOfMaterialDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetBillOfMaterial(Guid productId)
    {
        var result = await repository.GetBillOfMaterialByProductId(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new route for a product.
    /// </summary>
    [HttpPost("{productId}/routes")]
    [ProductPermission(ProductSection.Procedure, ProductVerb.Save)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateRoute(
        [FromBody] List<CreateRouteRequest> request,
        Guid productId
    , [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateRoute(request, productId, Guid.Parse(userId), context);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// For each ATR of a procedure being copied, the receiving product's own analytical raw data for the same stage and kind of test.
    /// </summary>
    [HttpGet("{productId}/procedure-atr-matches")]
    [AnyPermission(PermissionKeys.CanAddProductionProductProcedure, PermissionKeys.CanEditProductionProductProcedure, PermissionKeys.CanDeleteProductionProductProcedure,
        PermissionKeys.CanAddQaProductProcedure, PermissionKeys.CanEditQaProductProcedure, PermissionKeys.CanDeleteQaProductProcedure)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProcedureAtrMatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProcedureAtrMatches(Guid productId, [FromQuery] List<Guid> sourceArdIds)
    {
        var result = await repository.GetProcedureAtrMatches(productId, sourceArdIds);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Asks QC to create the analytical raw data a product needs before a procedure can be copied to it.
    /// </summary>
    [HttpPost("{productId}/procedure-atr-requests")]
    [PermissionCheckedInAction("Needs an add, edit or delete key for the product's procedure, in the context the request names.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RequestProcedureAtr([FromBody] RequestProcedureAtrRequest request, Guid productId, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.RequestProcedureAtr(request, productId, Guid.Parse(userId), context);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// The tests a product must pass before QA may release a batch, what its setup is missing for them, and the changes made.
    /// </summary>
    [HttpGet("{productId:guid}/release-tests", Name = "GetProductReleaseTests")]
    [Authorize(PermissionKeys.CanViewProductReleaseTests)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductReleaseTestsDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductReleaseTests(Guid productId)
    {
        var result = await repository.GetProductReleaseTests(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes the tests a product must pass before QA may release a batch. Every change is kept with its reason.
    /// </summary>
    [HttpPut("{productId:guid}/release-tests", Name = "UpdateProductReleaseTests")]
    [Authorize(PermissionKeys.CanEditProductReleaseTests)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateProductReleaseTests(Guid productId, [FromBody] UpdateProductReleaseTestsRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.UpdateProductReleaseTests(productId, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific route by its ID.
    /// </summary>
    [HttpGet("routes/{routeId}")]
    [AnyPermission("CanViewProductionProductProcedure", "CanViewProductionProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RouteDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRoute(Guid routeId)
    {
        var result = await repository.GetRoute(routeId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of routes.
    /// </summary>
    [HttpGet("{productId}/routes")]
    [AnyPermission("CanCreateProductionProduct", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<RouteDto>))]
    public async Task<IResult> GetRoutes(Guid productId)
    {
        var result = await repository.GetRoutes(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific route by its ID.
    /// </summary>
    [HttpDelete("routes/{routeId}")]
    [ProductPermission(ProductSection.Procedure, ProductVerb.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteRoute(Guid routeId, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteRoute(routeId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new product package.
    /// </summary>
    [HttpPost("{productId}/packages")]
    [ProductPermission(ProductSection.PackingMaterials, ProductVerb.Save)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateProductPackage(
        [FromBody] List<CreateProductPackageRequest> request,
        Guid productId
    , [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateProductPackage(request, productId, Guid.Parse(userId), context);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Saves a product's packing styles and records revisions for changes.
    /// </summary>
    [HttpPost("{productId}/packing")]
    [ProductPermission(ProductSection.PackingStyles, ProductVerb.Save)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateProductPacking(
        [FromBody] List<CreateProductPacking> request,
        Guid productId
    , [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateProductPacking(request, productId, Guid.Parse(userId), ProductPermissions.Parse(context));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Saves a product's packing styles from the finished goods warehouse (approved products).
    /// Same behaviour as the product packing save, behind its own permission.
    /// </summary>
    [HttpPost("{productId}/packing/approved-product")]
    [Authorize(PermissionKeys.CanEditApprovedProductPackingStyle)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> SaveApprovedProductPacking(
        [FromBody] List<CreateProductPacking> request,
        Guid productId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateProductPacking(request, productId, Guid.Parse(userId), productContext: null);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves packings lists for a product
    /// </summary>
    [HttpGet("{productId}/packing")]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanCreateProductionProduct", "CanEditProductSchedule", "CanRemoveProductsFromProductSchedule", "CanViewCustomers", "CanViewPlannedProducts", "CanViewProductSchedules", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ProductPackingDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductPackings([FromRoute] Guid productId)
    {
        var result = await repository.GetProductPackings(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists packing style revisions for the Production product page.</summary>
    [HttpGet("{productId}/packing/history/production")]
    [Authorize(PermissionKeys.CanViewProductionProductPackingStyleHistory)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ProductPackingRevisionDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IResult> GetProductionPackingStyleHistory(Guid productId) => GetPackingStyleHistory(productId);

    /// <summary>Lists packing style revisions for the QA product page.</summary>
    [HttpGet("{productId}/packing/history/qa")]
    [Authorize(PermissionKeys.CanViewQaProductPackingStyleHistory)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ProductPackingRevisionDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IResult> GetQaPackingStyleHistory(Guid productId) => GetPackingStyleHistory(productId);

    private async Task<IResult> GetPackingStyleHistory(Guid productId)
    {
        var result = await repository.GetProductPackingHistory(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific product package by its ID.
    /// </summary>
    [HttpGet("packages/{productPackageId}")]
    [AnyPermission("CanViewProductionProductPackingMaterials", "CanViewQaProductPackingMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductPackageDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductPackage(Guid productPackageId)
    {
        var result = await repository.GetProductPackage(productPackageId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of product packages.
    /// </summary>
    [HttpGet("{productId}/packages")]
    [AnyPermission("CanCreateProductionProduct", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ProductPackageDto>))]
    public async Task<IResult> GetProductPackages(Guid productId)
    {
        var result = await repository.GetProductPackages(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific product package by its ID.
    /// </summary>
    [HttpPut("packages/{productPackageId}")]
    [ProductPermission(ProductSection.PackingMaterials, ProductVerb.Edit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateProductPackage(
        [FromBody] CreateProductPackageRequest request,
        Guid productPackageId
    , [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateProductPackage(
            request,
            productPackageId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific product package by its ID.
    /// </summary>
    [HttpDelete("packages/{productPackageId}")]
    [ProductPermission(ProductSection.PackingMaterials, ProductVerb.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteProductPackage(Guid productPackageId, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteProductPackage(productPackageId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new finished product.
    /// </summary>
    [HttpPost("{productId}/finished")]
    [ProductPermission(ProductSection.Info, ProductVerb.Edit)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateFinishedProduct(
        [FromBody] List<CreateFinishedProductRequest> request,
        Guid productId
    , [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateFinishedProduct(request, productId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific Bill of Material.
    /// </summary>
    /// <param name="productId">The ID of the Product for which the bom should be archived.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPut("{productId}/bom/archive")]
    [ProductPermission(ProductSection.Bom, ProductVerb.Archive)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ArchiveBillOfMaterial(Guid productId, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ArchiveBillOfMaterial(productId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new equipment.
    /// </summary>
    [HttpPost("equipment")]
    [Authorize(PermissionKeys.CanCreateEquipment)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateEquipment([FromBody] CreateEquipmentRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateEquipment(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves specific equipment by its ID.
    /// </summary>
    [HttpGet("equipment/{equipmentId}")]
    [AnyPermission("CanViewEquipment")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EquipmentDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEquipment(Guid equipmentId)
    {
        var result = await repository.GetEquipment(equipmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of equipment.
    /// </summary>
    [HttpGet("equipment")]
    [AnyPermission("CanViewEquipment")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<EquipmentDto>>)
    )]
    public async Task<IResult> GetEquipments(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetEquipments(page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of all equipment.
    /// </summary>
    [HttpGet("equipment/all")]
    [AnyPermission("CanCreateProductionProduct", "CanViewJobOrders", "CanViewJobRequests", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EquipmentDto>))]
    public async Task<IResult> GetAllEquipments()
    {
        var result = await repository.GetEquipments();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates specific equipment by its ID.
    /// </summary>
    [HttpPut("equipment/{equipmentId}")]
    [Authorize(PermissionKeys.CanEditEquipmentDetails)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateEquipment(
        [FromBody] CreateEquipmentRequest request,
        Guid equipmentId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateEquipment(request, equipmentId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes specific equipment by its ID.
    /// </summary>
    [HttpDelete("equipment/{equipmentId}")]
    [Authorize(PermissionKeys.CanDeleteEquipment)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteEquipment(Guid equipmentId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteEquipment(equipmentId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Imports products from an Excel file.
    /// </summary>
    /// <param name="file">The uploaded Excel file containing product data.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("upload")]
    [ProductPermission(ProductSection.List, ProductVerb.Import)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UploadProducts(IFormFile file, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ImportProductsFromExcel(file);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Imports product bill of materials (BOM) from an Excel file.
    /// </summary>
    /// <param name="file">The uploaded Excel file containing BOM data.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("bom/upload")]
    [ProductPermission(ProductSection.Bom, ProductVerb.Import)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UploadProductBom(IFormFile file, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ImportProductBomFromExcel(file);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Imports product packaging information from an Excel file.
    /// </summary>
    /// <param name="file">The uploaded Excel file containing package data.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("packages/upload")]
    [ProductPermission(ProductSection.PackingMaterials, ProductVerb.Import)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UploadProductPackages(IFormFile file, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ImportProductPackagesFromExcel(file);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Imports product stock from an Excel file.
    /// </summary>
    /// <param name="file">The uploaded Excel file containing materials.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("upload/stock")]
    [Authorize(PermissionKeys.CanUploadProductStock)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UploadProductStock(IFormFile file)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ImportProductStockFromExcel(file, Guid.Parse(userId));

        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Downloads product stock to an Excel file.
    /// </summary>
    /// <returns>Returns the Excel file containing product stock.</returns>
    [HttpGet("download/stock")]
    [AnyPermission("CanUploadProductStock", "CanViewOpeningBalances", "CanUploadOpeningBalances", "CanViewFgtnReport")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(byte[]))]
    public async Task<IResult> DownloadProductStock(
        [FromQuery] Guid? departmentId,
        [FromQuery] Division? departmentDivision
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ExportProductStockToExcel(
            Guid.Parse(userId),
            departmentId,
            departmentDivision
        );
        if (!result.IsSuccess)
            return result.ToProblemDetails();

        return TypedResults.File(
            result.Value,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "ProductStock.xlsx"
        );
    }

    /// <summary>
    /// Downloads all products in a division to an Excel file.
    /// </summary>
    /// <returns>Returns the Excel file containing products.</returns>
    [HttpGet("download")]
    [ProductPermission(ProductSection.List, ProductVerb.Export)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(byte[]))]
    public async Task<IResult> DownloadProducts(
        [FromQuery] Guid? departmentId,
        [FromQuery] Division? departmentDivision
    , [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ExportProductsToExcel(
            Guid.Parse(userId),
            departmentId,
            departmentDivision
        );
        if (!result.IsSuccess)
            return result.ToProblemDetails();

        return TypedResults.File(
            result.Value,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "Products.xlsx"
        );
    }

    /// <summary>
    /// Imports equipment from an Excel file.
    /// </summary>
    /// <param name="file">The uploaded Excel file containing materials.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("upload/equipment")]
    [Authorize(PermissionKeys.CanUploadEquipment)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UploadEquipment(IFormFile file)
    {
        var result = await repository.ImportEquipmentFromExcel(file);

        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
