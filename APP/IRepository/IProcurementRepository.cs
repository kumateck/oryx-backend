using SHARED;
using APP.Utils;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Procurement.Distribution;
using DOMAIN.Entities.Procurement.Manufacturers;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.PurchaseOrders.Request;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Shipments.Request;
using DOMAIN.Entities.Warehouses;

namespace APP.IRepository;

public interface IProcurementRepository
{
    // Manufacturer CRUD methods
    Task<Result<Guid>> CreateManufacturer(CreateManufacturerRequest request, Guid userId);
    Task<Result<ManufacturerDto>> GetManufacturer(Guid manufacturerId);
    Task<Result<Paginateable<IEnumerable<ManufacturerDto>>>> GetManufacturers(int page, int pageSize, string searchQuery);
    Task<Result<List<ManufacturerDto>>> GetManufacturersByMaterial(Guid materialId);
    Task<Result<List<SupplierManufacturerDto>>> GetSupplierManufacturersByMaterial(Guid materialId,
        Guid supplierId);
    Task<Result<List<SupplierManufacturerDto>>> GetSupplierManufacturersBySupplier(Guid supplierId);
    Task<Result> UpdateManufacturer(CreateManufacturerRequest request, Guid manufacturerId, Guid userId);
    Task<Result> DeleteManufacturer(Guid manufacturerId, Guid userId);

    // Supplier CRUD methods
    Task<Result<Guid>> CreateSupplier(CreateSupplierRequest request, Guid userId);
    Task<Result<SupplierDto>> GetSupplier(Guid supplierId);
    Task<Result<Paginateable<IEnumerable<SupplierDto>>>> GetSuppliers(int page, int pageSize, string searchQuery);
    Task<Result<IEnumerable<SupplierDto>>> GetSupplierByMaterial(Guid materialId);
    Task<Result<IEnumerable<SupplierDto>>> GetSupplierByMaterialAndType(Guid materialId,
        SupplierType type);
    Task<Result> UpdateSupplier(CreateSupplierRequest request, Guid supplierId, Guid userId);
    Task<Result> DeleteSupplier(Guid supplierId, Guid userId);

    // ************* PurchaseOrder *************
    Task<Result<Guid>> CreatePurchaseOrder(CreatePurchaseOrderRequest request, Guid userId);
    Task<Result<PurchaseOrderDto>> GetPurchaseOrder(Guid purchaseOrderId);
    Task<Result<Paginateable<IEnumerable<PurchaseOrderDto>>>> GetPurchaseOrders(int page, int pageSize, string searchQuery, PurchaseOrderStatus? status, SupplierType? type);
    Task<Result> RevisePurchaseOrder(Guid purchaseOrderId, List<CreatePurchaseOrderRevision> revisions, Guid? userId = null);
    Task<Result> UpdatePurchaseOrderSFirstStep(UpdatePurchaseOrderFirstStep request, Guid purchaseOrderId,
        Guid userId);
    Task<Result> CancelPurchaseOrder(Guid purchaseOrderId, Guid userId);
    Task<Result> UpdatePurchaseOrder(UpdatePurchaseOrderRequest request, Guid purchaseOrderId, Guid userId);
    Task<Result<Guid>> GetRequisitionIdForPurchaseOrderAndMaterial(Guid purchaseOrderId, Guid materialId);
    Task<Result> DeletePurchaseOrder(Guid purchaseOrderId, Guid userId);
    Task<Result> CheckPurchaseOrder(Guid purchaseOrderId);

    // ************* PurchaseOrderInvoice *************
    Task<Result<Guid>> CreatePurchaseOrderInvoice(CreatePurchaseOrderInvoiceRequest request, Guid userId);
    Task<Result<PurchaseOrderInvoiceDto>> GetPurchaseOrderInvoice(Guid invoiceId);
    Task<Result<Paginateable<IEnumerable<PurchaseOrderInvoiceDto>>>> GetPurchaseOrderInvoices(int page,
        int pageSize, string searchQuery, SupplierType? type);
    Task<Result> SendPurchaseOrderToSupplier(SendPurchaseOrderRequest request, Guid purchaseOrderId, bool sendEmail = true);
    Task<Result> SendProformaInvoiceToSupplier(Guid purchaseOrderId, bool sendEmail = true);
    Task<Result> UpdatePurchaseOrderInvoice(CreatePurchaseOrderInvoiceRequest request, Guid invoiceId, Guid userId);
    Task<Result> DeletePurchaseOrderInvoice(Guid invoiceId, Guid userId);

    // ************* BillingSheet *************
    Task<Result<Guid>> CreateBillingSheet(CreateBillingSheetRequest request, Guid userId);
    Task<Result<BillingSheetDto>> GetBillingSheet(Guid billingSheetId);
    Task<Result<BillingSheetDto>> GetBillingSheetByInvoice(Guid invoiceId);
    Task<Result<Paginateable<IEnumerable<BillingSheetDto>>>> GetBillingSheets(int page, int pageSize,
        string searchQuery, BillingSheetStatus? status);
    Task<Result> UpdateBillingSheet(UpdateBillingSheetRequest request, Guid billingSheetId, Guid userId);
    Task<Result> AddChargesToBillingSheet(List<CreateBillingSheetCharge> request, Guid billingSheetId,
        Guid userId);
    Task<Result<MarkBillingSheetChargePaymentsResponse>> MarkBillingSheetChargeAsPaid(
        MarkBillingSheetChargePaymentsRequest request, Guid userId);
    Task<Result> DeleteBillingSheet(Guid billingSheetId, Guid userId);

    //************* Shipment Document ************
    Task<Result<Guid>> CreateShipmentDocument(CreateShipmentDocumentRequest request, Guid userId);
    Task<Result<Guid>> CreateWayBill(CreateShipmentDocumentRequest request, Guid userId);
    Task<Result<ShipmentDocumentDto>> GetWaybillDocument(Guid shipmentDocumentId);
    Task<Result<Paginateable<IEnumerable<ShipmentDocumentDto>>>> GetWaybillDocuments(int page, int pageSize, string searchQuery, ShipmentStatus? status);
    Task<Result> UpdateWaybillDocument(CreateShipmentDocumentRequest request, Guid shipmentDocumentId, Guid userId);
    Task<Result> DeleteWaybillDocument(Guid shipmentDocumentId, Guid userId);
    Task<Result<ShipmentDocumentDto>> GetShipmentDocument(Guid shipmentDocumentId);
    Task<Result<Paginateable<IEnumerable<ShipmentDocumentDto>>>> GetShipmentDocuments(int page,
        int pageSize, string searchQuery, bool? onlyApproved);
    Task<Result> UpdateShipmentDocument(CreateShipmentDocumentRequest request, Guid shipmentDocumentId,
        Guid userId);
    Task<Result> DeleteShipmentDocument(Guid shipmentDocumentId, Guid userId);

    Task<Result<Guid>> CreateShipmentInvoice(CreateShipmentInvoice request, Guid userId);
    Task<Result<ShipmentInvoiceDto>> GetShipmentInvoice(Guid shipmentInvoiceId);
    Task<Result<ShipmentInvoiceDto>> GetShipmentInvoiceByShipmentDocument(Guid shipmentDocumentId);
    Task<Result<Paginateable<IEnumerable<ShipmentInvoiceDto>>>> GetShipmentInvoices(int page, int pageSize,
        string searchQuery);
    Task<Result<IEnumerable<ShipmentInvoiceDto>>> GetUnattachedShipmentInvoices();
    Task<Result> UpdateShipmentInvoice(CreateShipmentInvoice request, Guid shipmentInvoiceId, Guid userId);
    Task<Result> MarkShipmentInvoiceAsPaid(Guid shipmentInvoiceId, DateTime? paidAt, Guid userId);
    Task<Result> MarkMultipleShipmentInvoicesAsPaid(List<Guid> shipmentIds, DateTime? paidAt, Guid userId);
    Task<Result> DeleteShipmentInvoice(Guid shipmentInvoiceId, Guid userId);

    Task<Result<Guid>> CreateShipmentDiscrepancy(CreateShipmentDiscrepancy request, Guid userId);
    Task<Result<Guid>> CreateShortageMakeUpInvoice(CreateShortageMakeUpInvoice request, Guid userId);
    Task<Result<ShipmentShortageBalanceDto>> GetShipmentShortageBalance(Guid discrepancyItemId);
    Task<Result<List<ShipmentDiscrepancyDto>>> GetShipmentDiscrepancies();
    Task<Result<ShipmentDiscrepancyDto>> GetShipmentDiscrepancy(Guid shipmentDiscrepancyId);
    Task<Result> UpdateShipmentDiscrepancy(CreateShipmentDiscrepancy request, Guid shipmentDiscrepancyId, Guid userId);
    Task<Result> DeleteShipmentDiscrepancy(Guid shipmentDiscrepancyId, Guid userId);

    Task<Result<List<SupplierDto>>> GetSupplierForPurchaseOrdersNotLinkedOrPartiallyUsed();

    Task<Result<List<PurchaseOrderDto>>> GetSupplierPurchaseOrdersNotLinkedOrPartiallyUsedAsync(
        Guid supplierId);
    Task<Result<List<MaterialDto>>> GetMaterialsByPurchaseOrderIdsAsync(List<Guid> purchaseOrderIds);
    Task<Result> MarkShipmentAsArrived(Guid shipmentDocumentId, Guid userId);
    Task<Result> UpdateShipmentStatus(Guid shipmentId, ShipmentStatus status, Guid userId);

    Task<Result<Paginateable<IEnumerable<ShipmentDocumentDto>>>> GetArrivedShipments(int page, int pageSize,
        string searchQuery);
    Task<Result<MaterialDistributionPageDto>> GetMaterialDistribution(Guid shipmentDocumentId);
    Task<Result> ConfirmDistribution(Guid shipmentDocumentId, Guid materialId, Guid departmentId);
    Task<Result> ConfirmDistribution(Guid shipmentDocumentId);
    Task<Result> UpdateSupplierStatus(
        Guid supplierId, SupplierStatus status, Guid userId, int requalificationIntervalDays = 365);
    Task<List<Guid>> GetDepartmentIdsFromPurchaseOrder(Guid purchaseOrderId);
    Task<Result> DistributeMaterialToWarehouse(List<DistributeMaterialRequest> request);
    Task<Result<Paginateable<IEnumerable<DistributeMaterialDto>>>> GetDistributeMaterials(int page,
         int pageSize,
         string searchQuery, DistributeMaterialStatus? status, Guid? departmentId, MaterialKind? kind);
    Task<Result<DistributeMaterialDto>> GetDistributeMaterial(Guid distributedRequisitionMaterialId);
}
