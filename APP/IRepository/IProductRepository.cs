using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Equipments;
using DOMAIN.Entities.Routes;
using Microsoft.AspNetCore.Http;
using SHARED;

namespace APP.IRepository;

public interface IProductRepository
{
    Task<Result<Guid>> CreateProduct(CreateProductRequest request, Guid userId);
    Task<Result<ProductDto>> GetProduct(Guid productId);
    Task<Result<Paginateable<IEnumerable<ProductListDto>>>> GetProducts(
        int page,
        int pageSize,
        string searchQuery,
        Guid? departmentId,
        Division? division,
        string category,
        bool? isVerified = null
    );

    Task<Result<List<ProductCategory>>> GetProductCategories();
    Task<Result> UpdateProduct(UpdateProductRequest request, Guid productId, Guid userId);
    Task<Result> DeleteProduct(Guid productId, Guid userId);
    Task<Result<ProductBillOfMaterialDto>> GetBillOfMaterialByProductId(Guid productId);
    Task<Result> CreateRoute(List<CreateRouteRequest> request, Guid productId, Guid userId, string permissionContext = null);
    Task<Result<List<ProcedureAtrMatchDto>>> GetProcedureAtrMatches(Guid productId, List<Guid> sourceArdIds);
    Task<Result<ProductReleaseTestsDto>> GetProductReleaseTests(Guid productId);
    Task<Result> UpdateProductReleaseTests(Guid productId, UpdateProductReleaseTestsRequest request, Guid userId);
    Task<Result> RequestProcedureAtr(RequestProcedureAtrRequest request, Guid productId, Guid userId, string permissionContext = null);
    Task<Result<RouteDto>> GetRoute(Guid routeId);
    Task<Result<IEnumerable<RouteDto>>> GetRoutes(Guid productId);
    Task<Result> DeleteRoute(Guid routeId, Guid userId);
    Task<Result<Guid>> CreateProductPackage(
        List<CreateProductPackageRequest> request,
        Guid productId,
        Guid userId, string permissionContext = null
    );
    Task<Result<ProductPackageDto>> GetProductPackage(Guid productPackageId);
    Task<Result<IEnumerable<ProductPackageDto>>> GetProductPackages(Guid productId);
    Task<Result> UpdateProductPackage(
        CreateProductPackageRequest request,
        Guid productPackageId,
        Guid userId
    );
    Task<Result> DeleteProductPackage(Guid productPackageId, Guid userId);
    Task<Result<Guid>> CreateFinishedProduct(
        List<CreateFinishedProductRequest> request,
        Guid productId,
        Guid userId
    );
    Task<Result> ArchiveBillOfMaterial(Guid productId, Guid userId);
    Task<Result> UpdateProductPackageDescription(
        UpdateProductPackageDescriptionRequest request,
        Guid productId,
        Guid userId
    );

    Task<Result<Guid>> CreateEquipment(CreateEquipmentRequest request, Guid userId);
    Task<Result<EquipmentDto>> GetEquipment(Guid equipmentId);
    Task<Result<Paginateable<IEnumerable<EquipmentDto>>>> GetEquipments(
        int page,
        int pageSize,
        string searchQuery
    );
    Task<Result<List<EquipmentDto>>> GetEquipments();
    Task<Result> UpdateEquipment(CreateEquipmentRequest request, Guid equipmentId, Guid userId);
    Task<Result> DeleteEquipment(Guid equipmentId, Guid userId);
    Task<Result> ImportProductsFromExcel(IFormFile file);
    Task<Result> ImportProductBomFromExcel(IFormFile file);
    Task<Result> ImportProductPackagesFromExcel(IFormFile file);

    Task<Result<Guid>> CreateProductPacking(
        List<CreateProductPacking> request,
        Guid productId,
        Guid userId,
        ProductContext? productContext = ProductContext.Production
    );
    Task<Result<IEnumerable<ProductPackingDto>>> GetProductPackings(Guid productId);
    Task<Result<IEnumerable<ProductPackingRevisionDto>>> GetProductPackingHistory(Guid productId);
    Task<Result> ImportProductStockFromExcel(IFormFile file, Guid userId);
    Task<Result<byte[]>> ExportProductStockToExcel(
        Guid userId,
        Guid? departmentId,
        Division? departmentDivision
    );
    Task<Result<byte[]>> ExportProductsToExcel(
        Guid userId,
        Guid? departmentId,
        Division? departmentDivision
    );
    Task<Result> ImportEquipmentFromExcel(IFormFile file);
}
