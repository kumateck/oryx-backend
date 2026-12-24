using APP.Services.Employees;
using APP.Mapper.Resolvers;
using APP.Mapper.Resolvers.MaterialBatch;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.ActivityLogs;
using DOMAIN.Entities.Alerts;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BillOfMaterials;
using DOMAIN.Entities.BillOfMaterials.Request;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.Charges;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Children;
using DOMAIN.Entities.CompanyWorkingDays;
using DOMAIN.Entities.Configurations;
using DOMAIN.Entities.Countries;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.DamagedStocks;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Departments.Request;
using DOMAIN.Entities.Designations;
using DOMAIN.Entities.EducationHistories;
using DOMAIN.Entities.EmergencyContacts;
using DOMAIN.Entities.EmployeeHistories;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Forms.Request;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.Holidays;
using DOMAIN.Entities.Instruments;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.ItemGrns;
using DOMAIN.Entities.Items;
using DOMAIN.Entities.Items.Requisitions;
using DOMAIN.Entities.ItemStockRequisitions;
using DOMAIN.Entities.ItemTransactionLogs;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.LeaveEntitlements;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.LeaveTypes;
using DOMAIN.Entities.MaterialARD;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.MaterialSampling;
using DOMAIN.Entities.MaterialSpecifications;
using DOMAIN.Entities.MaterialStandardTestProcedures;
using DOMAIN.Entities.Memos;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Performance;
using DOMAIN.Entities.Persons;
using DOMAIN.Entities.Procurement.Distribution;
using DOMAIN.Entities.Procurement.Manufacturers;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.ProductAnalyticalRawData;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.ProductionSchedules.StockTransfers;
using DOMAIN.Entities.ProductionSchedules.StockTransfers.Request;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Equipments;
using DOMAIN.Entities.QualityAudits;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.ProductsSampling;
using DOMAIN.Entities.ProductStandardTestProcedures;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.PurchaseOrders.Request;
using DOMAIN.Entities.RecoverableItemsReports;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Requisitions.Request;
using DOMAIN.Entities.RndAnalyticalMethods;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Routes;
using DOMAIN.Entities.ServiceProviders;
using DOMAIN.Entities.Services;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Shipments.Request;
using DOMAIN.Entities.Siblings;
using DOMAIN.Entities.Sites;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.StockEntries;
using DOMAIN.Entities.StpDocuments;
using DOMAIN.Entities.Thresholds;
using DOMAIN.Entities.Tickets;
using DOMAIN.Entities.UniformityOfWeights;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Users.Request;
using DOMAIN.Entities.VendorQuotations;
using DOMAIN.Entities.Vendors;
using DOMAIN.Entities.Warehouses;
using DOMAIN.Entities.Warehouses.Request;
using DOMAIN.Entities.WorkOrders;
using SHARED;

namespace APP.Mapper;

public class OryxMapper : Profile
{
    public OryxMapper()
    {
        #region ItemGrns
        CreateMap<CreateItemGrnRequest, ItemGrn>();
        CreateMap<ItemGrn, ItemGrnDto>();
        #endregion

        #region CreateItemRequest

        CreateMap<CreateItemRequest, Resource>();
        CreateMap<CreateItemRequest, ProductCategory>();
        CreateMap<CreateItemRequest, UnitOfMeasure>();
        CreateMap<CreateItemRequest, Material>();
        CreateMap<CreateItemRequest, Operation>();
        CreateMap<CreateItemRequest, WorkCenter>();
        CreateMap<CreateItemRequest, MaterialType>();
        CreateMap<CreateItemRequest, MaterialCategory>();
        CreateMap<CreateItemRequest, PackageType>();
        CreateMap<CreateItemRequest, Currency>();
        CreateMap<CreateItemRequest, ShipmentDiscrepancyType>();
        CreateMap<CreateItemRequest, PackageStyle>();
        CreateMap<CreateItemRequest, TermsOfPayment>();
        CreateMap<CreateItemRequest, DeliveryMode>();
        CreateMap<CreateItemRequest, Charge>();
        CreateMap<CreateItemRequest, ShiftCategory>();
        CreateMap<CreateItemRequest, MarketType>();
        CreateMap<CreateItemRequest, Instrument>();
        CreateMap<CreateItemRequest, ProductState>();
        CreateMap<CreateItemRequest, ItemCategory>();
        CreateMap<CreateItemRequest, WarehouseLocationName>();
        CreateMap<CreateItemRequest, QcEquipmentCategory>();
        CreateMap<CreateItemRequest, Reagent>();
        CreateMap<CreateItemRequest, Site>();

        #endregion

        #region CollectionItems

        CreateMap<ProductCategory, CollectionItemDto>();
        CreateMap<UnitOfMeasure, CollectionItemDto>();
        CreateMap<Product, CollectionItemDto>();
        CreateMap<Operation, CollectionItemDto>()
            .ForMember(dest => dest.LinkedDepartmentId, opt => opt.MapFrom(src => src.DepartmentId))
            .ForMember(dest => dest.LinkedDepartmentName, opt => opt.MapFrom(src => src.Department.Name));
        CreateMap<WorkCenter, CollectionItemDto>();
        CreateMap<Resource, CollectionItemDto>();
        CreateMap<RouteResource, CollectionItemDto>()
            .IncludeMembers(src => src.Resource)
            .ForMember(dest => dest.Id, opt => opt.MapFrom(src => src.ResourceId));
        CreateMap<MaterialType, CollectionItemDto>();
        CreateMap<MaterialCategory, CollectionItemDto>();
        CreateMap<PackageType, CollectionItemDto>();
        CreateMap<Material, CollectionItemDto>();
        CreateMap<User, CollectionItemDto>()
            .ForMember(
                dest => dest.Name,
                opt => opt.MapFrom(src => $"{src.FirstName} {src.LastName}")
            );
        CreateMap<Role, CollectionItemDto>()
            .ForMember(dest => dest.Name, opt => opt.MapFrom(src => src.DisplayName));
        CreateMap<Supplier, CollectionItemDto>();
        CreateMap<Supplier, CollectionItemDto>();
        CreateMap<Manufacturer, CollectionItemDto>();
        CreateMap<Country, CollectionItemDto>();
        CreateMap<Warehouse, CollectionItemDto>();
        CreateMap<WarehouseLocation, CollectionItemDto>();
        CreateMap<WarehouseLocationRack, CollectionItemDto>();
        CreateMap<WarehouseLocationShelf, CollectionItemDto>();
        CreateMap<MaterialBatch, CollectionItemDto>()
            .ForMember(dest => dest.Code, opt => opt.MapFrom(src => src.BatchNumber));
        CreateMap<SourceRequisition, CollectionItemDto>();
        CreateMap<Requisition, CollectionItemDto>();
        CreateMap<Currency, CollectionItemDto>();
        CreateMap<PurchaseOrder, CollectionItemDto>();
        CreateMap<RevisedPurchaseOrder, CollectionItemDto>();
        CreateMap<PurchaseOrderInvoice, CollectionItemDto>();
        CreateMap<BillingSheet, CollectionItemDto>();
        CreateMap<ShipmentDiscrepancyType, CollectionItemDto>();
        CreateMap<Form, CollectionItemDto>();
        CreateMap<FormSection, CollectionItemDto>();
        CreateMap<ProductionSchedule, CollectionItemDto>();
        CreateMap<ProductionActivity, CollectionItemDto>();
        CreateMap<ProductionSchedule, CollectionItemDto>();
        CreateMap<Department, CollectionItemDto>();
        CreateMap<Equipment, CollectionItemDto>();
        CreateMap<PackageStyle, CollectionItemDto>();
        CreateMap<TermsOfPayment, CollectionItemDto>();
        CreateMap<DeliveryMode, CollectionItemDto>();
        CreateMap<ShipmentInvoice, CollectionItemDto>();
        CreateMap<Charge, CollectionItemDto>();
        CreateMap<Question, CollectionItemDto>();
        CreateMap<ShiftCategory, CollectionItemDto>();
        CreateMap<ProductState, CollectionItemDto>();
        CreateMap<MarketType, CollectionItemDto>();
        CreateMap<Instrument, CollectionItemDto>();
        CreateMap<Instrument, InstrumentDto>();
        CreateMap<InventoryPurchaseRequisition, CollectionItemDto>();
        CreateMap<MarketRequisition, CollectionItemDto>();
        CreateMap<Vendor, CollectionItemDto>();
        CreateMap<Item, CollectionItemDto>();
        CreateMap<Customer, CollectionItemDto>();
        CreateMap<ItemCategory, CollectionItemDto>();
        CreateMap<ProductionOrder, CollectionItemDto>();
        CreateMap<BatchManufacturingRecord, CollectionItemDto>()
            .ForMember(dest => dest.Code, opt => opt.MapFrom(src => src.BatchNumber));
        CreateMap<WarehouseLocationName, CollectionItemDto>();
        CreateMap<QcEquipmentCategory, CollectionItemDto>();
        CreateMap<Reagent, CollectionItemDto>();
        CreateMap<Site, CollectionItemDto>();
        CreateMap<Memo, CollectionItemDto>();
        CreateMap<JobOrder, CollectionItemDto>();
        CreateMap<ServiceProvider, CollectionItemDto>();
        #endregion

        #region Operation

        CreateMap<Operation, OperationDto>();

        #endregion

        #region UoM

        CreateMap<CreateUnitOfMeasure, UnitOfMeasure>();

        CreateMap<UnitOfMeasure, UnitOfMeasureDto>();

        #endregion

        #region Country

        CreateMap<Country, CountryDto>();
        CreateMap<CountryDto, CountryDto>();

        #endregion

        #region Resource

        CreateMap<Resource, ResourceDto>().ReverseMap();
        #endregion

        #region UserMapper
        CreateMap<CreateUserRequest, User>();
        CreateMap<User, UserDto>()
            .ForMember(user => user.Avatar, opt => opt.MapFrom<AvatarResolver>())
            .ForMember(user => user.Signature, opt => opt.MapFrom<SignatureResolver>());

        CreateMap<User, BsonUserDto>();
        CreateMap<BsonUserDto, BsonUserDto>();

        CreateMap<User, UserWithRoleDto>()
            .ForMember(user => user.Roles, opt => opt.MapFrom<UserRoleResolver>())
            .ForMember(user => user.Avatar, opt => opt.MapFrom<AvatarResolver>())
            .ForMember(user => user.Signature, opt => opt.MapFrom<SignatureResolver>());

        #endregion

        #region RoleMapper

        CreateMap<CreateRoleRequest, Role>();
        CreateMap<Role, RoleDto>().ReverseMap();
        CreateMap<RoleDto, RolePermissionDto>();
        CreateMap<Role, RolePermissionDto>();
        // CreateMap<string, PermissionResponseDto>()
        //     .ForMember(item => item.GroupName,
        //         opt => opt.MapFrom(src => src.GetGroupName()))
        //     .ForMember(item => item.Description,
        //         opt => opt.MapFrom(src => src.FormatPermissionDescriptionFromAction()))
        //     .ForMember(item => item.Action,
        //         opt => opt.MapFrom(src => src));

        #endregion

        #region Product
        CreateMap<CreateProductRequest, Product>();
        CreateMap<Product, ProductDto>()
            .ForMember(dest => dest.CurrentBillOfMaterial, opt => opt.MapFrom<ProductBoMResolver>())
            .ForMember(
                dest => dest.OutdatedBillOfMaterials,
                opt => opt.MapFrom<OutdatedProductBoMResolver>()
            );
        CreateMap<Product, ProductListDto>();
        CreateMap<CreateProductBillOfMaterialRequest, ProductBillOfMaterial>();
        CreateMap<ProductBillOfMaterial, ProductBillOfMaterialDto>();
        CreateMap<CreateFinishedProductRequest, FinishedProduct>();
        CreateMap<FinishedProduct, FinishedProductDto>();
        CreateMap<CreateProductPackageRequest, ProductPackage>()
            .ForMember(dest => dest.Substitutes, opt => opt.Ignore())
            .AfterMap(
                (src, dest) =>
                {
                    dest.Substitutes = src.Substitutes is { Count: > 0 }
                        ? src.Substitutes.Select(item => new ProductPackageSubstitute { SubstituteMaterialId = item.MaterialId, PrescribedQuantity = item.PrescribedQuantity }).ToList()
                        : (src.SubstituteMaterialIds ?? []).Select(id => new ProductPackageSubstitute { SubstituteMaterialId = id }).ToList();
                }
            );
        CreateMap<ProductPackage, ProductPackageDto>();
        CreateMap<ProductPackageSubstitute, ProductPackageSubstituteDto>();
        CreateMap<CreateProductPacking, ProductPacking>()
            .ForMember(dest => dest.Id, opt => opt.Ignore())
            .ForMember(dest => dest.CurrentRevisionNumber, opt => opt.Ignore())
            .ForMember(dest => dest.PackingLists, opt => opt.Ignore());
        CreateMap<CreateProductPackingList, ProductPackingList>();
        CreateMap<ProductPacking, ProductPackingDto>();
        CreateMap<ProductPackingList, ProductPackingListDto>();

        CreateMap<CreateProductSpecificationRequest, ProductSpecification>();
        CreateMap<UpdateProductSpecificationRequest, ProductSpecification>();
        CreateMap<ProductSpecification, ProductSpecificationDto>()
            .ForMember(
                dest => dest.PackingStyle,
                opt => opt.MapFrom(src => src.Product.PackageStyle)
            )
            .ForMember(dest => dest.LabelClaim, opt => opt.MapFrom(src => src.Product.LabelClaim))
            .ForMember(dest => dest.ShelfLife, opt => opt.MapFrom(src => src.Product.ShelfLife));

        #endregion

        #region BoM
        CreateMap<CreateBillOfMaterialRequest, BillOfMaterial>();
        CreateMap<BillOfMaterial, BillOfMaterialDto>();
        CreateMap<CreateBoMItemsRequest, BillOfMaterialItem>()
            .ForMember(dest => dest.Substitutes, opt => opt.Ignore())
            .AfterMap(
                (src, dest) =>
                {
                    dest.Substitutes = src.Substitutes.Count != 0
                        ? src.Substitutes.Select(substitute => new BillOfMaterialItemSubstitute
                        {
                            SubstituteMaterialId = substitute.MaterialId,
                            BaseQuantity = substitute.BaseQuantity,
                            BaseUoMId = substitute.BaseUoMId,
                            PrescribedQuantity = substitute.PrescribedQuantity,
                        }).ToList()
                        : src.SubstituteMaterialIds.Select(id => new BillOfMaterialItemSubstitute
                        {
                            SubstituteMaterialId = id,
                        })
                        .ToList();
                }
            );
        CreateMap<BillOfMaterialItem, BillOfMaterialItemDto>();
        CreateMap<BillOfMaterialItemSubstitute, BillOfMaterialItemSubstituteDto>();
        #endregion

        #region WorkOrder
        CreateMap<CreateWorkOrderRequest, WorkOrder>();
        CreateMap<WorkOrder, WorkOrderDto>();
        CreateMap<CreateProductionStepRequest, ProductionStep>();
        CreateMap<ProductionStep, ProductionStepDto>();
        #endregion

        #region ProductionSchdule
        CreateMap<CreateProductionScheduleRequest, ProductionSchedule>();
        CreateMap<CreateProductionScheduleItemRequest, ProductionScheduleItem>();
        CreateMap<ProductionSchedule, ProductionScheduleDto>();
        CreateMap<ProductionScheduleItem, ProductionScheduleItemDto>();
        CreateMap<CreateMasterProductionScheduleRequest, MasterProductionSchedule>();
        CreateMap<MasterProductionSchedule, MasterProductionScheduleDto>();
        CreateMap<CreateProductionScheduleProduct, ProductionScheduleProduct>();
        CreateMap<ProductionScheduleProduct, ProductionScheduleProductDto>()
            .ForMember(
                dest => dest.HasStarted,
                opt => opt.MapFrom(src => src.ProductionActivity != null)
            )
            .ForMember(
                dest => dest.ProductionActivityId,
                opt => opt.MapFrom(src => src.ProductionActivity.Id)
            )
            .ForMember(
                dest => dest.BatchNumber,
                opt => opt.MapFrom<BatchNumberResolverProductionSchedule>()
            );

        CreateMap<CreateFinalPacking, FinalPacking>();
        CreateMap<CreateFinalPackingMaterial, FinalPackingMaterial>();

        CreateMap<FinalPacking, FinalPackingDto>();
        CreateMap<FinalPackingMaterial, FinalPackingMaterialDto>();

        CreateMap<ProductionExtraPacking, ProductionExtraPackingDto>();
        CreateMap<ProductionExtraPacking, ProductionExtraPackingWithBatchesDto>();

        #endregion

        #region Route
        CreateMap<CreateRouteRequest, Route>();
        CreateMap<Route, RouteDto>();
        CreateMap<CreateRouteResource, RouteResource>();
        CreateMap<CreateRouteResponsibleUser, RouteResponsibleUser>();
        CreateMap<CreateRouteResponsibleRole, RouteResponsibleRole>();
        CreateMap<CreateRouteWorkCenter, RouteWorkCenter>();
        CreateMap<RouteResponsibleUser, RouteResponsibleUserDto>();
        CreateMap<RouteResponsibleRole, RouteResponsibleRoleDto>();
        CreateMap<RouteWorkCenter, RouteWorkCenterDto>();
        CreateMap<RouteResource, RouteResourceDto>();
        #endregion

        #region Configuration
        CreateMap<CreateConfigurationRequest, Configuration>();
        CreateMap<Configuration, ConfigurationDto>();
        #endregion

        #region Material

        CreateMap<CreateMaterialRequest, Material>();
        CreateMap<Material, MaterialDto>()
            .ForMember(
                dest => dest.TotalStock,
                opt =>
                    opt.MapFrom(src =>
                        src.Batches.SelectMany(b => b.ShelfMaterialBatches).Sum(smb => smb.Quantity)
                    )
            )
            .ForMember(
                dest => dest.Specification,
                opt => opt.MapFrom<MaterialSpecificationResolver>()
            )
            .ForMember(
                dest => dest.ReservedStock,
                opt => opt.MapFrom<ReservedMaterialStockResolver>()
            );

        CreateMap<Material, MaterialWithWarehouseStockDto>()
            .ForMember(
                dest => dest.TotalStock,
                opt =>
                    opt.MapFrom(src =>
                        src.Batches.SelectMany(b => b.ShelfMaterialBatches).Sum(smb => smb.Quantity)
                    )
            );

        CreateMap<CreateMaterialBatchRequest, MaterialBatch>();
        CreateMap<MaterialBatch, MaterialBatchDto>()
            .ForMember(dest => dest.StockDepartments, opt => opt.Ignore())
            .ForMember(dest => dest.IsOpeningBalanceBatch, opt => opt.Ignore())
            .ForMember(
                dest => dest.SupplierName,
                opt => opt.MapFrom<MaterialBatchSupplierNameResolver>()
            )
            .ForMember(
                dest => dest.ManufacturerName,
                opt => opt.MapFrom<MaterialBatchManufacturerNameResolver>()
            )
            .ForMember(dest => dest.ArNumber, opt => opt.MapFrom<MaterialBatchArNumberResolver>())
            .ForMember(dest => dest.SampledBy, opt => opt.MapFrom<MaterialBatchSampledByResolver>())
            .ForMember(dest => dest.SampledOn, opt => opt.MapFrom<MaterialBatchSampledOnResolver>())
            .ForMember(
                dest => dest.SampleQuantity,
                opt => opt.MapFrom<MaterialBatchSampleQuantityResolver>()
            )
            .ForMember(
                dest => dest.AnalysedBy,
                opt => opt.MapFrom<MaterialBatchAnalysedByResolver>()
            )
            .ForMember(
                dest => dest.AnalysedDate,
                opt => opt.MapFrom<MaterialBatchAnalysedDateResolver>()
            )
            .ForMember(
                dest => dest.IssuedBy,
                opt => opt.MapFrom<MaterialBatchUserIssuedByResolver>()
            )
            .ForMember(dest => dest.Shelves, opt => opt.MapFrom(src => src.ShelfMaterialBatches))
            .ForMember(dest => dest.ReservedQuantities, opt => opt.MapFrom(src => src.ReservedQuantities))
            .ForMember(dest => dest.IssuedAt, opt => opt.MapFrom<MaterialBatchIssuedAtResolver>());

        CreateMap<MaterialBatch, MaterialBatchListDto>()
            .ForMember(
                dest => dest.SupplierName,
                opt => opt.MapFrom<MaterialBatchSupplierNameResolver>()
            )
            .ForMember(
                dest => dest.ManufacturerName,
                opt => opt.MapFrom<MaterialBatchManufacturerNameResolver>()
            )
            .ForMember(dest => dest.ArNumber, opt => opt.MapFrom<MaterialBatchArNumberResolver>())
            .ForMember(dest => dest.SampledBy, opt => opt.MapFrom<MaterialBatchSampledByResolver>())
            .ForMember(dest => dest.SampledOn, opt => opt.MapFrom<MaterialBatchSampledOnResolver>())
            .ForMember(
                dest => dest.SampleQuantity,
                opt => opt.MapFrom<MaterialBatchSampleQuantityResolver>()
            )
            .ForMember(
                dest => dest.AnalysedBy,
                opt => opt.MapFrom<MaterialBatchAnalysedByResolver>()
            )
            .ForMember(
                dest => dest.AnalysedDate,
                opt => opt.MapFrom<MaterialBatchAnalysedDateResolver>()
            )
            .ForMember(dest => dest.IssuedBy, opt => opt.MapFrom<MaterialBatchIssuedByResolver>())
            .ForMember(dest => dest.IssuedAt, opt => opt.MapFrom<MaterialBatchIssuedAtResolver>());

        CreateMap<MaterialBatch, MaterialBatchReducedDto>()
            .ForMember(
                dest => dest.SupplierName,
                opt => opt.MapFrom<MaterialBatchSupplierNameResolver>()
            )
            .ForMember(
                dest => dest.ManufacturerName,
                opt => opt.MapFrom<MaterialBatchManufacturerNameResolver>()
            )
            .ForMember(dest => dest.ArNumber, opt => opt.MapFrom<MaterialBatchArNumberResolver>())
            .ForMember(dest => dest.SampledBy, opt => opt.MapFrom<MaterialBatchSampledByResolver>())
            .ForMember(dest => dest.SampledOn, opt => opt.MapFrom<MaterialBatchSampledOnResolver>())
            .ForMember(
                dest => dest.SampleQuantity,
                opt => opt.MapFrom<MaterialBatchSampleQuantityResolver>()
            )
            .ForMember(
                dest => dest.AnalysedBy,
                opt => opt.MapFrom<MaterialBatchAnalysedByResolver>()
            )
            .ForMember(
                dest => dest.AnalysedDate,
                opt => opt.MapFrom<MaterialBatchAnalysedDateResolver>()
            )
            .ForMember(dest => dest.IssuedBy, opt => opt.MapFrom<MaterialBatchIssuedByResolver>())
            .ForMember(dest => dest.IssuedAt, opt => opt.MapFrom<MaterialBatchIssuedAtResolver>());
        CreateMap<MaterialReject, MaterialRejectDto>();
        CreateMap<MaterialBatch, DistributedMaterialBatchDto>();
        CreateMap<MaterialBatchEvent, MaterialBatchEventDto>();
        CreateMap<MassMaterialBatchMovement, MassMaterialBatchMovementDto>();
        CreateMap<MaterialBatchReservedQuantity, MaterialBatchReservedQuantityDto>();
        CreateMap<MaterialDepartment, MaterialDepartmentDto>();
        CreateMap<MaterialDepartment, MaterialDepartmentWithWarehouseStockDto>();
        // .ForMember(dest => dest.WarehouseStock,
        //     opt => opt.MapFrom<>());

        CreateMap<CreateSrRequest, Sr>();
        CreateMap<Sr, SrDto>();

        CreateMap<MaterialCategory, MaterialCategoryDto>();

        CreateMap<MaterialReturnNote, MaterialReturnNoteDto>();
        CreateMap<MaterialReturnNoteFullReturn, MaterialReturnNoteFullReturnDto>();
        CreateMap<MaterialReturnNotePartialReturn, MaterialReturnNotePartialReturnDto>();

        CreateMap<HoldingMaterialTransfer, HoldingMaterialTransferDto>();
        CreateMap<HoldingMaterialTransferBatch, HoldingMaterialTransferBatchDto>();

        CreateMap<CreateMaterialSpecificationRequest, MaterialSpecification>();
        CreateMap<UpdateMaterialSpecificationRequest, MaterialSpecification>();
        CreateMap<MaterialSpecification, MaterialSpecificationDto>();

        #endregion

        #region Requisition

        CreateMap<CreateRequisitionRequest, Requisition>();
        CreateMap<CreateRequisitionItemRequest, RequisitionItem>();
        CreateMap<Requisition, RequisitionDto>();
        CreateMap<RequisitionItem, RequisitionItemDto>();
        CreateMap<RequisitionItem, RequisitionItemListDto>();
        CreateMap<RequisitionApproval, RequisitionApprovalDto>();
        // CreateMap<CreateRequisitionRequest, CompletedRequisition>();
        // CreateMap<CreateRequisitionItemRequest, CompletedRequisitionItem>();
        // CreateMap<CompletedRequisition, RequisitionDto>();
        // CreateMap<CompletedRequisitionItem, RequisitionItemDto>();
        CreateMap<CreateSourceRequisitionRequest, SourceRequisition>();
        CreateMap<CreateSourceRequisitionItemRequest, SourceRequisitionItem>();
        CreateMap<SourceRequisitionItem, SourceRequisitionItemDto>();
        CreateMap<SourceRequisition, SourceRequisitionDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>())
            .AfterMap(
                (src, dest, context) =>
                {
                    // Manually handle grouping inside AfterMap
                    var groupedItems = src
                        .Items.GroupBy(i => i.Material.Id)
                        .Select(g => new SourceRequisitionItemDto
                        {
                            Id = g.First().Id, // Keep the first ID (arbitrary, can be changed)
                            SourceRequisition = context.Mapper.Map<CollectionItemDto>(
                                g.First().SourceRequisition
                            ),
                            Material = context.Mapper.Map<MaterialDto>(g.First().Material),
                            DefaultManufacturer = context.Mapper.Map<ManufacturerListDto>(
                                g.First()
                                    .SourceRequisition.Supplier.AssociatedManufacturers.FirstOrDefault(
                                        m => m.MaterialId == g.First().MaterialId && m.Default
                                    )
                                    ?.Manufacturer
                            ),
                            UoM = context.Mapper.Map<UnitOfMeasureDto>(g.First().UoM),
                            Quantity = g.Sum(i => i.Quantity), // Sum quantities
                            Source = g.First().Source,
                            CreatedAt = g.First().CreatedAt,
                        })
                        .ToList();

                    // Assign the grouped list to the DTO
                    dest.Items = groupedItems;
                }
            );
        CreateMap<SourceRequisition, SupplierQuotationRequest>()
            .AfterMap(
                (src, dest, context) =>
                {
                    // Manually handle grouping inside AfterMap
                    var groupedItems = src
                        .Items.GroupBy(i => i.Material.Id)
                        .Select(g => new SourceRequisitionItemDto
                        {
                            Id = g.First().Id, // Keep the first ID (arbitrary, can be changed)
                            SourceRequisition = context.Mapper.Map<CollectionItemDto>(
                                g.First().SourceRequisition
                            ),
                            Material = context.Mapper.Map<MaterialDto>(g.First().Material),
                            DefaultManufacturer = context.Mapper.Map<ManufacturerListDto>(
                                g.First()
                                    .SourceRequisition.Supplier.AssociatedManufacturers.FirstOrDefault(
                                        m => m.MaterialId == g.First().MaterialId && m.Default
                                    )
                                    ?.Manufacturer
                            ),
                            UoM = context.Mapper.Map<UnitOfMeasureDto>(g.First().UoM),
                            Quantity = g.Sum(i => i.Quantity), // Sum quantities
                            Source = g.First().Source,
                            CreatedAt = g.First().CreatedAt,
                        })
                        .ToList();

                    // Assign the grouped list to the DTO
                    dest.Items = groupedItems;
                }
            );
        #endregion

        #region Approvals

        CreateMap<CreateApprovalRequest, Approval>();
        CreateMap<CreateApprovalStageRequest, ApprovalStage>();
        CreateMap<Approval, ApprovalDto>();
        CreateMap<ApprovalStage, ApprovalStageDto>();

        #endregion

        #region Procurement

        //supplier
        CreateMap<CreateSupplierRequest, Supplier>();
        CreateMap<Supplier, SupplierDto>();
        CreateMap<Supplier, SupplierListDto>();
        CreateMap<CreateSupplierManufacturerRequest, SupplierManufacturer>();
        CreateMap<SupplierManufacturer, SupplierManufacturerDto>()
            .ForMember(dto => dto.PurchaseUnit, options => options.MapFrom(row => row.PurchaseUnit ?? row.UoM.Symbol))
            .ForMember(dto => dto.PendingPurchaseUnit, options => options.Ignore());
        CreateMap<CreateQuantityPerPackOption, QuantityPerPackOption>();

        //manufacturer
        CreateMap<CreateManufacturerRequest, Manufacturer>();
        CreateMap<Manufacturer, ManufacturerDto>();
        CreateMap<Manufacturer, ManufacturerListDto>();
        CreateMap<CreateManufacturerMaterialRequest, ManufacturerMaterial>();
        CreateMap<ManufacturerMaterial, ManufacturerMaterialDto>();

        //distribution

        #endregion

        #region Warehoues

        CreateMap<CreateWarehouseRequest, Warehouse>();
        CreateMap<UpdateWarehouseRequest, Warehouse>();
        CreateMap<CreateWarehouseLocationRequest, WarehouseLocation>();
        CreateMap<CreateWarehouseLocationRackRequest, WarehouseLocationRack>();
        CreateMap<CreateWarehouseLocationShelfRequest, WarehouseLocationShelf>();
        CreateMap<Warehouse, WarehouseDto>();
        CreateMap<WarehouseLocation, WarehouseLocationDto>();
        CreateMap<WarehouseLocation, WareHouseLocationDto>();
        CreateMap<WarehouseLocationRack, WarehouseLocationRackDto>();
        CreateMap<WarehouseLocationRack, WareHouseLocationRackDto>();
        CreateMap<WarehouseLocationShelf, WarehouseLocationShelfDto>();
        CreateMap<WarehouseLocationShelf, MaterialWarehouseLocationShelfDto>();
        CreateMap<WarehouseLocationShelfDto, MaterialWarehouseLocationShelfDto>();
        CreateMap<WarehouseArrivalLocation, WarehouseArrivalLocationDto>();
        CreateMap<DistributedRequisitionMaterial, DistributedRequisitionMaterialDto>()
            .ForMember(
                dest => dest.Department,
                opt => opt.MapFrom(src => src.WarehouseArrivalLocation.Warehouse.Department)
            );
        CreateMap<DistributedRequisitionMaterial, DistributedRequisitionMaterialListDto>()
            .ForMember(
                dest => dest.Department,
                opt => opt.MapFrom(src => src.WarehouseArrivalLocation.Warehouse.Department)
            );
        CreateMap<DistributedRequisitionItem, DistributedRequisitionItemDto>()
            .ForMember(
                dest => dest.QuantityDistributed,
                opt => opt.MapFrom<DistributedRequisitionItemResolverDistributedQuantity>()
            );
        CreateMap<DistributedFinishedProduct, DistributedFinishedProductDto>();
        CreateMap<CreateArrivalLocationRequest, WarehouseArrivalLocation>();
        CreateMap<UpdateArrivalLocationRequest, WarehouseArrivalLocation>();
        CreateMap<MaterialItemDistribution, MaterialItemDistributionDto>();
        CreateMap<Warehouse, WarehouseWithoutLocationDto>();
        CreateMap<DistributeMaterialRequest, DistributeMaterial>();
        CreateMap<DistributeMaterial, DistributeMaterialDto>();
        #endregion

        #region BinCardInformation

        CreateMap<BinCardInformation, BinCardInformationDto>()
            .ForMember(dest => dest.WarehouseName, opt => opt.MapFrom(src => src.Warehouse.Name))
            .ForMember(
                dest => dest.Supplier,
                opt =>
                    opt.MapFrom(src =>
                        !string.IsNullOrWhiteSpace(src.Supplier)
                            ? src.Supplier
                            : (
                                src.MaterialBatch != null && src.MaterialBatch.Checklist != null
                                    ? (
                                        src.MaterialBatch.Checklist.Supplier != null
                                            ? src.MaterialBatch.Checklist.Supplier.Name
                                            : null
                                    )
                                    : null
                            )
                    )
            )
            .ForMember(
                dest => dest.Manufacturer,
                opt =>
                    opt.MapFrom(src =>
                        !string.IsNullOrWhiteSpace(src.Manufacturer)
                            ? src.Manufacturer
                            : (
                                src.MaterialBatch != null && src.MaterialBatch.Checklist != null
                                    ? (
                                        src.MaterialBatch.Checklist.Manufacturer != null
                                            ? src.MaterialBatch.Checklist.Manufacturer.Name
                                            : null
                                    )
                                    : null
                            )
                    )
            );

        CreateMap<ProductBinCardInformation, ProductBinCardInformationDto>();

        #endregion

        #region Department

        CreateMap<CreateDepartmentRequest, Department>();
        CreateMap<UpdateDepartmentRequest, Department>();
        CreateMap<Department, DepartmentDto>();
        CreateMap<Department, DepartmentListDto>();

        #endregion

        #region Currency

        CreateMap<Currency, CurrencyDto>();
        CreateMap<ExchangeRate, ExchangeRateDto>();
        CreateMap<TermsOfPayment, TermsOfPaymentDto>();

        #endregion

        #region Supplier Quotation

        CreateMap<SupplierQuotation, SupplierQuotationDto>();
        CreateMap<SupplierQuotationItem, SupplierQuotationItemDto>()
            .ForMember(
                dest => dest.DefaultManufacturer,
                opt =>
                    opt.MapFrom(src =>
                        src.SupplierQuotation.Supplier.AssociatedManufacturers.FirstOrDefault(m =>
                            m.MaterialId == src.MaterialId && m.Default
                        ).Manufacturer
                    )
            );

        #endregion

        #region Purchase Order

        CreateMap<CreatePurchaseOrderRequest, PurchaseOrder>();
        CreateMap<UpdatePurchaseOrderRequest, PurchaseOrder>();
        CreateMap<CreatePurchaseOrderItemRequest, PurchaseOrderItem>();
        CreateMap<PurchaseOrder, PurchaseOrderDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>())
            .ForMember(
                dest => dest.AttachmentStatus,
                opt => opt.MapFrom<PurchaseOrderStatusResolver>()
            )
            .ForMember(dest => dest.Revisions, opt => opt.MapFrom<PurchaseOrderRevisionResolver>())
            .ForMember(
                dest => dest.Items,
                opt => opt.MapFrom(src => src.Items.Where(item => item.DeletedAt == null))
            );

        CreateMap<PurchaseOrderItem, PurchaseOrderItemDto>()
            .ForMember(
                dest => dest.CanReassignSupplier,
                opt => opt.MapFrom<CanReassignPurchaseOrderItemResolver>()
            );
        CreateMap<PurchaseOrderItemSnapshot, PurchaseOrderItemDto>();

        CreateMap<CreatePurchaseOrderInvoiceRequest, PurchaseOrderInvoice>();
        CreateMap<CreateBatchItemRequest, BatchItem>();
        CreateMap<CreatePurchaseOrderChargeRequest, PurchaseOrderCharge>();
        CreateMap<PurchaseOrderInvoice, PurchaseOrderInvoiceDto>();
        CreateMap<BatchItem, BatchItemDto>();
        CreateMap<PurchaseOrderCharge, PurchaseOrderChargeDto>();

        CreateMap<Charge, ChargeDto>();
        CreateMap<CreateChargeRequest, Charge>();
        CreateMap<CreateBillingSheetRequest, BillingSheet>();
        CreateMap<UpdateBillingSheetRequest, BillingSheet>();
        CreateMap<CreateBillingSheetCharge, BillingSheetCharge>();
        CreateMap<BillingSheet, BillingSheetDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        CreateMap<BillingSheetCharge, BillingSheetChargeDto>();

        CreateMap<CreatePurchaseOrderRequest, RevisedPurchaseOrder>();
        CreateMap<CreatePurchaseOrderItemRequest, RevisedPurchaseOrderItem>();
        CreateMap<RevisedPurchaseOrder, RevisedPurchaseOrderDto>();
        CreateMap<CreatePurchaseOrderRevision, RevisedPurchaseOrder>();
        CreateMap<EnrichedRevision, RevisedPurchaseOrder>();

        #endregion

        #region Shipment Document

        CreateMap<CreateShipmentDocumentRequest, ShipmentDocument>();
        CreateMap<ShipmentDocument, ShipmentDocumentDto>()
            .ForMember(dest => dest.HasBillingSheet, opt => opt.MapFrom<HasBillingSheetResolver>())
            .ForMember(dest => dest.HasApprovedBillingSheet, opt => opt.MapFrom<HasApprovedBillingSheetResolver>())
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        CreateMap<CreateShipmentInvoice, ShipmentInvoice>();
        CreateMap<CreateShipmentInvoiceItem, ShipmentInvoiceItem>();
        CreateMap<ShipmentInvoice, ShipmentInvoiceDto>()
            .ForMember(dest => dest.IsUsed, opt => opt.MapFrom<ShipmentInvoiceStatusResolver>());
        CreateMap<ShipmentInvoice, ShipmentInvoiceListDto>()
            .ForMember(
                dest => dest.IsUsed,
                opt => opt.MapFrom<ShipmentInvoiceListStatusResolver>()
            );
        // Price and PriceUoM are stored on the invoice line itself, frozen at issue.
        // They used to be resolved live via
        // src.PurchaseOrder.Items.First(i => i.MaterialId == src.MaterialId), which threw
        // whenever a read path forgot to eager-load PurchaseOrder.Items, and picked
        // arbitrarily when a purchase order had two lines for the same material.
        CreateMap<ShipmentInvoiceItem, ShipmentInvoiceItemDto>();

        CreateMap<CreateShipmentDiscrepancy, ShipmentDiscrepancy>();
        CreateMap<CreateShipmentDiscrepancyItem, ShipmentDiscrepancyItem>();
        CreateMap<ShipmentDiscrepancy, ShipmentDiscrepancyDto>();
        CreateMap<ShipmentDiscrepancyItem, ShipmentDiscrepancyItemDto>();

        #endregion

        #region Checklist

        CreateMap<Checklist, ChecklistDto>();
        CreateMap<Checklist, CheckListDto>();
        CreateMap<Checklist, MaterialBatchChecklistDto>();
        CreateMap<Checklist, DistributedChecklistDto>();
        CreateMap<Checklist, BatchChecklistDto>();
        CreateMap<CreateChecklistRequest, Checklist>()
            .ForMember(dest => dest.MaterialBatches, opt => opt.Ignore());

        #endregion

        #region Grn
        CreateMap<CreateGrnRequest, Grn>();
        CreateMap<Grn, GrnDto>()
            .ForMember(
                dest => dest.CheckLists,
                opt => opt.MapFrom(src => src.MaterialBatches.Select(c => c.Checklist))
            );
        CreateMap<Grn, GrnListDto>();
        #endregion


        #region Form

        CreateMap<CreateFormRequest, Form>();
        CreateMap<UpdateFormMetadataRequest, Form>();
        CreateMap<CreateFormSectionRequest, FormSection>();
        CreateMap<UpdateFormSectionRequest, FormSection>();
        CreateMap<CreateFormFieldRequest, FormField>();
        CreateMap<UpdateFormFieldRequest, FormField>();
        CreateMap<CreateFormAssigneeRequest, FormAssignee>();
        CreateMap<CreateFormReviewerRequest, FormReviewer>();

        CreateMap<Form, FormDto>()
            .ForMember(
                dest => dest.Responses,
                opt => opt.MapFrom<FormWithResponseAttachmentResolver>()
            );
        CreateMap<FormSection, FormSectionDto>();
        CreateMap<FormField, FormFieldDto>();
        CreateMap<Response, ResponseDto>()
            .ForMember(
                dest => dest.FormResponses,
                opt => opt.MapFrom<FormResponseAttachmentResolver>()
            );
        CreateMap<Response, ResponseDetailDto>()
            .ForMember(
                dest => dest.FormResponses,
                opt => opt.MapFrom<FormResponseAttachmentResolver>()
            );
        CreateMap<FormResponse, FormResponseDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>())
            .ForMember(
                dest => dest.ProductionActivityStepId,
                opt => opt.MapFrom(src => src.Response.ProductionActivityStepId)
            )
            .ForMember(dest => dest.CheckedBy, opt => opt.MapFrom(src => src.Response.CheckedBy))
            .ForMember(dest => dest.CheckedAt, opt => opt.MapFrom(src => src.Response.CheckedAt))
            .ForMember(
                dest => dest.SectionName,
                opt => opt.MapFrom(src => src.FormField.FormSection.Name)
            )
            .ForMember(
                dest => dest.Complies,
                opt => opt.MapFrom(src => src.Complies ?? src.FormField.FormSection.Complies)
            );
        CreateMap<CreateFormResponseRequest, FormResponse>();
        CreateMap<FormAssignee, FormAssigneeDto>();
        CreateMap<FormFieldAssignee, FormFieldAssigneeDto>();
        CreateMap<FormReviewer, FormReviewerDto>();

        CreateMap<CreateQuestionRequest, Question>();
        CreateMap<CreateQuestionOptionsRequest, QuestionOption>();
        CreateMap<Question, QuestionDto>();
        CreateMap<QuestionOption, QuestionOptionDto>();
        CreateMap<Formula, FormulaDto>();
        CreateMap<FormulaDto, Formula>();

        #endregion

        #region ShelfMaterialBatch

        CreateMap<CreateShelfMaterialBatch, ShelfMaterialBatch>();
        CreateMap<ShelfMaterialBatch, ShelfMaterialBatchDto>();

        #endregion

        #region Production

        CreateMap<CreateBatchManufacturingRecord, BatchManufacturingRecord>();
        CreateMap<UpdateBatchManufacturingRecord, BatchManufacturingRecord>();
        CreateMap<UpdateBatchManufacturingRecord, BatchPackagingRecord>();
        CreateMap<BatchManufacturingRecord, BatchManufacturingRecordDto>();

        CreateMap<CreateBatchPackagingRecord, BatchPackagingRecord>();
        CreateMap<UpdateBatchPackagingRecord, BatchPackagingRecord>();
        CreateMap<BatchPackagingRecord, BatchPackagingRecordDto>();

        CreateMap<CreateFinishedGoodsTransferNoteRequest, FinishedGoodsTransferNote>();
        CreateMap<PackageStyle, PackageStyleDto>();
        CreateMap<FinishedGoodsTransferNote, FinishedGoodsTransferNoteDto>()
            .ForMember(dest => dest.QualityReleased, opt => opt.MapFrom(src => src.BatchManufacturingRecord.Status == BatchManufacturingStatus.Approved || src.BatchManufacturingRecord.Status == BatchManufacturingStatus.Available))
            .ForMember(
                dest => dest.PendingAllocatedQuantity,
                opt => opt.MapFrom<PendingAllocatedQuantityResolver>()
            );
        CreateMap<FinishedGoodsTransferNote, FinishedGoodsListTransferNoteDto>();

        CreateMap<ProductionActivity, ProductionActivityDto>();
        CreateMap<ProductionActivity, ProductionActivityListDto>();
        CreateMap<ProductionActivityLog, ProductionActivityLogDto>();
        CreateMap<ProductionActivityStep, ProductionActivityStepDto>();
        CreateMap<ProductionActivityStepResource, ProductionActivityStepResourceDto>();
        CreateMap<ProductionActivityStepWorkCenter, ProductionActivityStepWorkCenterDto>();
        CreateMap<ProductionActivityStepUser, ProductionActivityStepUserDto>();

        CreateMap<CreateStockTransferRequest, StockTransfer>();
        CreateMap<StockTransferSourceRequest, StockTransferSource>();
        CreateMap<StockTransfer, StockTransferDto>();
        CreateMap<StockTransfer, MaterialBatchStockTransferDto>();
        CreateMap<StockTransferSource, StockTransferSourceDto>();
        CreateMap<StockTransferSource, MaterialBatchStockTransferSourceDto>();
        CreateMap<StockTransferSource, DepartmentStockTransferDto>()
            .ForMember(dest => dest.Material, opt => opt.MapFrom(src => src.StockTransfer.Material))
            .ForMember(dest => dest.UoM, opt => opt.MapFrom(src => src.StockTransfer.UoM))
            .ForMember(dest => dest.Reason, opt => opt.MapFrom(src => src.StockTransfer.Reason));

        #endregion

        #region Equipment

        CreateMap<CreateEquipmentRequest, Equipment>();
        CreateMap<Equipment, EquipmentDto>();

        CreateMap<CreateQcEquipment, QcEquipment>();
        CreateMap<QcEquipment, QcEquipmentDto>();

        CreateMap<CreateQcEquipmentCategory, QcEquipmentCategory>();
        CreateMap<QcEquipmentCategory, QcEquipmentCategoryDto>();

        #endregion

        #region Employee

        CreateMap<CreateEmployeeRequest, Employee>()
            .ForMember(dest => dest.Mother, opt => opt.MapFrom(src => src.Mother))
            .ForMember(dest => dest.Father, opt => opt.MapFrom(src => src.Father))
            .ForMember(dest => dest.Spouse, opt => opt.MapFrom(src => src.Spouse))
            .ForMember(
                dest => dest.EmergencyContact,
                opt => opt.MapFrom(src => src.EmergencyContact)
            )
            .ForMember(dest => dest.NextOfKin, opt => opt.MapFrom(src => src.NextOfKin))
            .ForMember(dest => dest.Children, opt => opt.MapFrom(src => src.Children))
            .ForMember(dest => dest.Siblings, opt => opt.MapFrom(src => src.Siblings))
            .ForMember(
                dest => dest.EducationBackground,
                opt => opt.MapFrom(src => src.EducationBackground)
            )
            .ForMember(
                dest => dest.EmploymentHistory,
                opt => opt.MapFrom(src => src.EmploymentHistory)
            );

        // EmploymentStatus.Apply sets the status fields, so the reason and dates always agree with the status.
        CreateMap<UpdateEmployeeRequest, Employee>()
            .ForMember(dest => dest.Status, opt => opt.Ignore())
            .ForMember(dest => dest.ActiveStatus, opt => opt.Ignore())
            .ForMember(dest => dest.InactiveStatus, opt => opt.Ignore())
            .ForMember(dest => dest.SuspensionStartDate, opt => opt.Ignore())
            .ForMember(dest => dest.SuspensionEndDate, opt => opt.Ignore())
            .ForMember(dest => dest.ExitDate, opt => opt.Ignore())
            .ForMember(dest => dest.StaffNumber, opt => opt.MapFrom(src => src.StaffNumber))
            .ForMember(dest => dest.Mother, opt => opt.MapFrom(src => src.Mother))
            .ForMember(dest => dest.Father, opt => opt.MapFrom(src => src.Father))
            .ForMember(dest => dest.Spouse, opt => opt.MapFrom(src => src.Spouse))
            .ForMember(
                dest => dest.EmergencyContact,
                opt => opt.MapFrom(src => src.EmergencyContact)
            )
            .ForMember(dest => dest.NextOfKin, opt => opt.MapFrom(src => src.NextOfKin))
            .ForMember(dest => dest.Children, opt => opt.MapFrom(src => src.Children))
            .ForMember(dest => dest.Siblings, opt => opt.MapFrom(src => src.Siblings))
            .ForMember(
                dest => dest.EducationBackground,
                opt => opt.MapFrom(src => src.EducationBackground)
            )
            .ForMember(
                dest => dest.EmploymentHistory,
                opt => opt.MapFrom(src => src.EmploymentHistory)
            );

        CreateMap<AssignEmployeeDto, Employee>()
            .ForMember(dest => dest.StaffNumber, opt => opt.MapFrom(src => src.StaffNumber))
            .ForMember(dest => dest.ReportingManagerId, opt => opt.Ignore())
            .ForMember(dest => dest.Department, opt => opt.Ignore())
            .ForMember(dest => dest.Designation, opt => opt.Ignore());

        CreateMap<Employee, EmployeeDto>()
            .ForMember(dest => dest.Avatar, opt => opt.MapFrom<EmployeeAvatarResolver>())
            .AfterMap((_, dest, context) =>
            {
                if (!context.IncludesPrivateDetails()) EmployeePrivacy.Hide(dest);
            });

        CreateMap<EmployeeUserDto, Employee>();

        CreateMap<Employee, User>()
            .ForMember(dest => dest.FirstName, opt => opt.MapFrom(src => src.FirstName))
            .ForMember(dest => dest.LastName, opt => opt.MapFrom(src => src.LastName))
            .ForMember(dest => dest.Email, opt => opt.MapFrom(src => src.Email))
            .ForMember(dest => dest.UserName, opt => opt.MapFrom(src => src.Email));

        CreateMap<Employee, MinimalEmployeeInfoDto>()
            .ForMember(dest => dest.EmployeeId, opt => opt.MapFrom(src => src.Id))
            .ForMember(dest => dest.Designation, opt => opt.MapFrom(src => src.Designation.Name))
            .ForMember(dest => dest.Department, opt => opt.MapFrom(src => src.Department.Name));

        #endregion

        #region Children
        CreateMap<Child, ChildDto>().ReverseMap();

        #endregion

        #region Siblings

        CreateMap<Sibling, SiblingDto>().ReverseMap();

        #endregion

        #region Persons

        CreateMap<Person, PersonDto>().ReverseMap();

        #endregion

        #region Emergency Contact

        CreateMap<EmergencyContact, EmergencyContactDto>().ReverseMap();

        #endregion

        #region Education

        CreateMap<Education, EducationDto>().ReverseMap();

        #endregion

        #region Employment

        CreateMap<EmploymentHistory, EmploymentHistoryDto>().ReverseMap();

        #endregion

        #region Leave Type

        CreateMap<LeaveType, LeaveTypeDto>();
        CreateMap<CreateLeaveTypeRequest, LeaveType>();

        #endregion

        #region Leave Requests

        CreateMap<CreateLeaveRequest, LeaveRequest>();
        CreateMap<LeaveRequestDto, LeaveRequest>();
        CreateMap<LeaveRequest, LeaveRequestDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());
        #endregion

        #region Payroll

        CreateMap<CreateCompensationAllowanceRequest, CompensationAllowance>();
        CreateMap<CompensationAllowance, CompensationAllowanceDto>();
        CreateMap<CreateEmployeeCompensationRequest, EmployeeCompensation>()
            .ForMember(dest => dest.Allowances, opt => opt.MapFrom(src => src.Allowances));
        CreateMap<EmployeeCompensation, EmployeeCompensationDto>()
            .ForMember(dest => dest.EmployeeName,
                opt => opt.MapFrom(src => src.Employee != null ? $"{src.Employee.FirstName} {src.Employee.LastName}" : null))
            .ForMember(dest => dest.StaffNumber, opt => opt.MapFrom(src => src.Employee != null ? src.Employee.StaffNumber : null))
            .ForMember(dest => dest.PayGradeName, opt => opt.MapFrom(src => src.PayGrade != null ? src.PayGrade.Name : null))
            .ForMember(dest => dest.TotalAllowances, opt => opt.MapFrom(src => src.Allowances.Sum(a => a.Amount)));

        CreateMap<CreatePayGradeRequest, PayGrade>();
        CreateMap<PayGrade, PayGradeDto>();

        CreateMap<PayrollRules, PayrollRulesDto>().ReverseMap();

        CreateMap<CreateSsnitRateRequest, SsnitRate>();
        CreateMap<SsnitRate, SsnitRateDto>();
        CreateMap<CreateOvertimeRateRequest, OvertimeRate>();
        CreateMap<OvertimeRate, OvertimeRateDto>();

        CreateMap<CreatePayrollDeductionRequest, PayrollDeduction>();
        CreateMap<PayrollDeduction, PayrollDeductionDto>()
            .ForMember(dest => dest.EmployeeName,
                opt => opt.MapFrom(src => src.Employee != null ? $"{src.Employee.FirstName} {src.Employee.LastName}" : null));

        CreateMap<CreatePayrollRunRequest, PayrollRun>();
        CreateMap<PayrollRun, PayrollRunDto>()
            .ForMember(dest => dest.EmployeeCount, opt => opt.MapFrom(src => src.Payslips.Count))
            .ForMember(dest => dest.TotalGrossPay, opt => opt.MapFrom(src => src.Payslips.Sum(p => p.GrossPay)))
            .ForMember(dest => dest.TotalNetPay, opt => opt.MapFrom(src => src.Payslips.Sum(p => p.NetPay)))
            .ForMember(dest => dest.TotalPayeTax, opt => opt.MapFrom(src => src.Payslips.Sum(p => p.PayeTax)))
            .ForMember(dest => dest.TotalSsnitEmployeeContribution, opt => opt.MapFrom(src => src.Payslips.Sum(p => p.SsnitEmployeeContribution)))
            .ForMember(dest => dest.TotalSsnitEmployerContribution, opt => opt.MapFrom(src => src.Payslips.Sum(p => p.SsnitEmployerContribution)));

        CreateMap<CreateEmployeeTaxReliefRequest, EmployeeTaxRelief>();
        CreateMap<EmployeeTaxRelief, EmployeeTaxReliefDto>()
            .ForMember(dest => dest.EmployeeName,
                opt => opt.MapFrom(src => src.Employee != null ? $"{src.Employee.FirstName} {src.Employee.LastName}" : null));

        CreateMap<CreatePayrollAdditionRequest, PayrollAddition>();
        CreateMap<PayrollAddition, PayrollAdditionDto>()
            .ForMember(dest => dest.EmployeeName,
                opt => opt.MapFrom(src => src.Employee != null ? $"{src.Employee.FirstName} {src.Employee.LastName}" : null));

        CreateMap<PayslipLineItem, PayslipLineItemDto>();
        CreateMap<Payslip, PayslipDto>()
            .ForMember(dest => dest.PeriodStart, opt => opt.MapFrom(src => src.PayrollRun.PeriodStart))
            .ForMember(dest => dest.PeriodEnd, opt => opt.MapFrom(src => src.PayrollRun.PeriodEnd))
            .ForMember(dest => dest.EmployeeName,
                opt => opt.MapFrom(src => src.Employee != null ? $"{src.Employee.FirstName} {src.Employee.LastName}" : null))
            .ForMember(dest => dest.StaffNumber, opt => opt.MapFrom(src => src.Employee != null ? src.Employee.StaffNumber : null))
            .ForMember(dest => dest.Department,
                opt => opt.MapFrom(src => src.Employee != null && src.Employee.Department != null ? src.Employee.Department.Name : null))
            .ForMember(dest => dest.Designation,
                opt => opt.MapFrom(src => src.Employee != null && src.Employee.Designation != null ? src.Employee.Designation.Name : null))
            .ForMember(dest => dest.LeftOn, opt => opt.MapFrom(src => src.Employee != null && src.Employee.Status == EmployeeStatus.Inactive ? src.Employee.ExitDate : null));

        #endregion

        #region Performance

        CreateMap<CreatePerformanceCycleRequest, PerformanceCycle>();
        CreateMap<PerformanceCycle, PerformanceCycleDto>()
            .ForMember(dest => dest.GoalCount, opt => opt.MapFrom(src => src.Goals.Count))
            .ForMember(dest => dest.ReviewCount, opt => opt.MapFrom(src => src.Reviews.Count));

        CreateMap<CreateGoalRequest, Goal>();
        CreateMap<UpdateGoalRequest, Goal>();
        CreateMap<Goal, GoalDto>()
            .ForMember(dest => dest.EmployeeName,
                opt => opt.MapFrom(src => src.Employee != null ? $"{src.Employee.FirstName} {src.Employee.LastName}" : null))
            .ForMember(dest => dest.CycleName, opt => opt.MapFrom(src => src.Cycle != null ? src.Cycle.Name : null));

        CreateMap<CreatePerformanceReviewRequest, PerformanceReview>();
        CreateMap<GoalRating, GoalRatingDto>()
            .ForMember(dest => dest.GoalTitle, opt => opt.MapFrom(src => src.Goal != null ? src.Goal.Title : null));
        CreateMap<PerformanceReview, PerformanceReviewDto>()
            .ForMember(dest => dest.SelfAssessmentRecordedByName,
                opt => opt.MapFrom(src => src.SelfAssessmentRecordedBy != null ? $"{src.SelfAssessmentRecordedBy.FirstName} {src.SelfAssessmentRecordedBy.LastName}" : null))
            .ForMember(dest => dest.EmployeeName,
                opt => opt.MapFrom(src => src.Employee != null ? $"{src.Employee.FirstName} {src.Employee.LastName}" : null))
            .ForMember(dest => dest.CycleName, opt => opt.MapFrom(src => src.Cycle != null ? src.Cycle.Name : null))
            .ForMember(dest => dest.ReviewerName,
                opt => opt.MapFrom(src => src.Reviewer != null ? $"{src.Reviewer.FirstName} {src.Reviewer.LastName}" : null));

        #endregion

        #region Shift Types

        CreateMap<CreateShiftTypeRequest, ShiftType>()
            .ForMember(dest => dest.StartTime, opt => opt.MapFrom(src => ShiftTimeHelper.Parse(src.StartTime)))
            .ForMember(dest => dest.EndTime, opt => opt.MapFrom(src => ShiftTimeHelper.Parse(src.EndTime)));
        CreateMap<ShiftTypeDto, ShiftType>()
            .ForMember(dest => dest.StartTime, opt => opt.MapFrom(src => ShiftTimeHelper.Parse(src.StartTime)))
            .ForMember(dest => dest.EndTime, opt => opt.MapFrom(src => ShiftTimeHelper.Parse(src.EndTime)));
        CreateMap<ShiftType, ShiftTypeDto>()
            .ForMember(dest => dest.StartTime, opt => opt.MapFrom(src => ShiftTimeHelper.Format(src.StartTime)))
            .ForMember(dest => dest.EndTime, opt => opt.MapFrom(src => ShiftTimeHelper.Format(src.EndTime)));

        CreateMap<CreateShiftCategoryRequest, ShiftCategory>();
        CreateMap<ShiftCategory, ShiftCategoryDto>();

        CreateMap<CreateWorkingHoursPolicyRequest, WorkingHoursPolicy>();
        CreateMap<WorkingHoursPolicy, WorkingHoursPolicyDto>();

        #endregion

        #region Company Working Days

        CreateMap<CompanyWorkingDaysRequest, CompanyWorkingDays>();
        CreateMap<CompanyWorkingDaysDto, CompanyWorkingDays>().ReverseMap();

        #endregion

        #region Holidays

        CreateMap<CreateHolidayRequest, Holiday>();
        CreateMap<HolidayDto, Holiday>().ReverseMap();

        #endregion

        #region Shift Schedules

        CreateMap<ShiftScheduleDto, ShiftSchedule>();
        CreateMap<ShiftSchedule, ShiftScheduleDto>()
            .ForMember(dest => dest.ShiftType, opts => opts.MapFrom(src => src.ShiftTypes));
        CreateMap<CreateShiftScheduleRequest, ShiftSchedule>()
            .ForMember(dest => dest.ShiftTypes, opts => opts.Ignore());

        #endregion

        #region Shift Assignments

        CreateMap<ShiftAssignment, ShiftAssignmentDto>();

        CreateMap<ShiftAssignmentDto, ShiftAssignment>()
            .ForMember(dest => dest.ShiftTypeId, opt => opt.Ignore());

        #endregion

        #region ActivityLog

        CreateMap<CreateActivityLog, ActivityLog>();
        CreateMap<ActivityLog, ActivityLogDto>();

        #endregion

        #region Overtime Requests

        CreateMap<CreateOvertimeRequest, OvertimeRequest>()
            .ForMember(dest => dest.Employees, opt => opt.Ignore());
        CreateMap<OvertimeRequest, OvertimeRequestDto>();
        CreateMap<OvertimeRequestDto, OvertimeRequest>()
            .ForMember(dest => dest.Employees, opt => opt.MapFrom(src => src.Employees));

        #endregion

        #region Designations

        CreateMap<CreateDesignationRequest, Designation>();
        CreateMap<Designation, DesignationDto>();
        #endregion

        #region Leave Entitlements

        CreateMap<LeaveEntitlementDto, LeaveEntitlement>();
        CreateMap<CreateLeaveEntitlementRequest, LeaveEntitlement>();

        #endregion

        #region Material Standard Test Procedures

        CreateMap<MaterialStandardTestProcedureDto, MaterialStandardTestProcedure>();
        CreateMap<MaterialStandardTestProcedure, MaterialStandardTestProcedureDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        #endregion

        #region Material Analytical Raw Data

        CreateMap<CommercialCoaItemRequest, CommercialCoaItem>();
        CreateMap<CommercialCoaItem, CommercialCoaItemRequest>();
        CreateMap<CreateMaterialAnalyticalRawDataRequest, MaterialAnalyticalRawData>()
            .ForMember(dest => dest.CoaItems, opt => opt.Ignore());
        CreateMap<MaterialAnalyticalRawDataDto, MaterialAnalyticalRawData>()
            .ForMember(dest => dest.MaterialStandardTestProcedure, opt => opt.Ignore())
            .ForMember(dest => dest.CoaItems, opt => opt.Ignore());

        CreateMap<MaterialAnalyticalRawData, MaterialAnalyticalRawDataDto>()
            .ForMember(dest => dest.SpecNumber, opt => opt.MapFrom(src => src.MaterialSpecificationId == null
                ? src.LegacySpecNumber : src.MaterialSpecification.SpecificationNumber))
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        #endregion

        #region Product Analytical Raw Data
        CreateMap<CreateProductAnalyticalRawDataRequest, ProductAnalyticalRawData>()
            .ForMember(dest => dest.CoaItems, opt => opt.Ignore());
        CreateMap<ProductAnalyticalRawDataDto, ProductAnalyticalRawData>()
            .ForMember(dest => dest.ProductStandardTestProcedure, opt => opt.Ignore())
            .ForMember(dest => dest.CoaItems, opt => opt.Ignore());

        CreateMap<ProductAnalyticalRawData, ProductAnalyticalRawDataDto>()
            .ForMember(dest => dest.SpecNumber, opt => opt.MapFrom(src => src.ProductSpecificationId == null
                ? src.LegacySpecNumber : src.ProductSpecification.SpecificationNumber))
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        #endregion

        #region Product Standard Test Procedures

        CreateMap<CreateProductStandardTestProcedureRequest, ProductStandardTestProcedure>();
        CreateMap<ProductStandardTestProcedureDto, ProductStandardTestProcedure>();
        CreateMap<ProductStandardTestProcedure, ProductStandardTestProcedureDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        #endregion

        #region Staff Requisitions

        CreateMap<CreateStaffRequisitionRequest, StaffRequisition>();
        CreateMap<StaffRequisitionDto, StaffRequisition>().ReverseMap();

        #endregion

        #region AnalyticalTestRequests

        CreateMap<CreateAnalyticalTestRequest, AnalyticalTestRequest>();
        CreateMap<AnalyticalTestRequest, AnalyticalTestRequestDto>()
            .ForMember(dest => dest.Assignees, opt => opt.Ignore())
            .ForMember(dest => dest.WorksheetFormulaDefinitions, opt => opt.Ignore());

        CreateMap<DOMAIN.Entities.OosInvestigations.InitiateOosInvestigationRequest, DOMAIN.Entities.OosInvestigations.OosInvestigation>();
        CreateMap<DOMAIN.Entities.OosInvestigations.OosInvestigation, DOMAIN.Entities.OosInvestigations.OosInvestigationDto>();

        #endregion

        #region Quality Audits

        CreateMap<CreateQualityAuditRequest, QualityAudit>();
        CreateMap<QualityAudit, QualityAuditDto>()
            .ForMember(dest => dest.TeamMembers, opt => opt.Ignore())
            .ForMember(dest => dest.Attachments, opt => opt.Ignore());

        CreateMap<RecordChecklistResponseRequest, AuditChecklistResponse>();
        CreateMap<AuditChecklistResponse, AuditChecklistResponseDto>()
            .ForMember(
                dest => dest.SectionName,
                opt => opt.MapFrom(src => src.TemplateItem != null ? src.TemplateItem.SectionName : null)
            )
            .ForMember(
                dest => dest.QuestionText,
                opt => opt.MapFrom(src => src.TemplateItem != null ? src.TemplateItem.QuestionText : null)
            )
            .ForMember(dest => dest.Attachments, opt => opt.Ignore());

        CreateMap<RaiseFindingRequest, AuditFinding>();
        CreateMap<AuditFinding, AuditFindingDto>()
            .ForMember(dest => dest.Attachments, opt => opt.Ignore());

        CreateMap<RaiseCorrectiveActionRequest, AuditCorrectiveAction>();
        CreateMap<AuditCorrectiveAction, AuditCorrectiveActionDto>();

        CreateMap<AuditChecklistTemplate, AuditChecklistTemplateDto>();
        CreateMap<AuditChecklistTemplateItem, AuditChecklistTemplateItemDto>();

        #endregion

        #region Research & Development

        CreateMap<CreateRndProjectRequest, RndProject>();
        CreateMap<UpdateRndProjectRequest, RndProject>();
        CreateMap<RndProject, RndProjectDto>()
            .ForMember(dest => dest.Baseline, opt => opt.MapFrom(src => APP.Services.Rnd.RndJson.Read<RndProjectBaseline>(src.BaselineJson)));

        CreateMap<RndFormulation, RndFormulationDto>()
            .ForMember(dest => dest.Items, opt => opt.Ignore());

        CreateMap<CreateRndTrialBatchRequest, RndTrialBatch>();
        CreateMap<RndTrialBatch, RndTrialBatchDto>();

        CreateMap<RndAnalyticalMethod, RndAnalyticalMethodDto>()
            .ForMember(dest => dest.Requirements, opt => opt.MapFrom(src => src.Requirements.OrderBy(item => item.Number)));
        CreateMap<RndMethodRequirement, RndMethodRequirementDto>()
            .ForMember(dest => dest.Results, opt => opt.MapFrom(src => src.Results.OrderBy(item => item.EntryNumber)));
        CreateMap<RndMethodResult, RndMethodResultDto>();

        CreateMap<DOMAIN.Entities.RndStabilityStudies.RndStabilityChamber, DOMAIN.Entities.RndStabilityStudies.RndStabilityChamberDto>();

        #endregion

        #region Alerts

        CreateMap<CreateAlertRequest, Alert>();
        CreateMap<Alert, AlertDto>()
            .ForMember(
                dest => dest.Roles,
                opt => opt.MapFrom(src => src.Roles.Select(r => r.Role).ToList())
            )
            .ForMember(
                dest => dest.Users,
                opt => opt.MapFrom(src => src.Users.Select(r => r.User).ToList())
            );
        #endregion

        #region Product Sampling

        CreateMap<CreateProductSamplingRequest, ProductSampling>();
        CreateMap<ProductSampling, ProductSamplingDto>()
            .ForMember(
                dest => dest.AnalyticalTestRequest,
                opt => opt.MapFrom(src => src.AnalyticalTestRequest)
            );

        #endregion

        #region Material Sampling

        CreateMap<CreateMaterialSamplingRequest, MaterialSampling>();
        CreateMap<MaterialSampling, MaterialSamplingDto>()
            .ForMember(dest => dest.GrnDto, opt => opt.MapFrom(src => src.Grn));

        CreateMap<CreatePreSampleChecklistRequest, PreSampleChecklist>();
        CreateMap<PreSampleChecklist, PreSampleChecklistDto>()
            .ForMember(dest => dest.GrnGraNumber, opt => opt.MapFrom(src => src.Grn.GrnNumber));

        #endregion

        #region Customers

        CreateMap<CreateCustomerRequest, Customer>();
        CreateMap<Customer, CustomerDto>();

        #endregion

        #region Production Orders
        CreateMap<CreateProductionOrderRequest, ProductionOrder>();
        CreateMap<CreateProductionOrderProduct, ProductionOrderProducts>();
        CreateMap<ProductionOrder, ProductionOrderDto>()
            .ForMember(
                dest => dest.TotalValue,
                opt => opt.MapFrom(src => src.Products.Sum(p => p.TotalValue))
            );
        CreateMap<ProductionOrder, ProductionOrderListDto>()
            .ForMember(
                dest => dest.TotalValue,
                opt => opt.MapFrom(src => src.Products.Sum(p => p.TotalValue))
            );
        CreateMap<ProductionOrder, ProductionOrderDetailDto>()
            .ForMember(
                dest => dest.TotalValue,
                opt => opt.MapFrom(src => src.Products.Sum(p => p.TotalValue))
            );
        CreateMap<ProductionOrderProducts, ProductionOrderProductsDto>();
        CreateMap<ProductionOrderProductQuantity, ProductionOrderProductQuantityDto>();

        CreateMap<AllocateProductionOrderRequest, AllocateProductionOrder>();
        CreateMap<AllocateProductionOrderProductRequest, AllocateProductionOrderProduct>();
        CreateMap<AllocateProductQuantityRequest, AllocateProductQuantity>();

        CreateMap<AllocateProductionOrder, AllocateProductionOrderDto>()
            .AfterMap((source, destination) =>
            {
                foreach (var line in destination.Products)
                {
                    var saved = source.ProductionOrder?.Products.FirstOrDefault(item => item.ProductId == line.Product?.Id
                        && item.ProductPackingId == line.ProductPacking?.Id);
                    line.UnitPrice = saved?.UnitPrice * (1 - (saved?.DiscountPercent ?? 0) / 100m);
                    line.PriceCurrencyId = saved?.PriceCurrencyId;
                    line.PriceListRevisionId = saved?.PriceListRevisionId;
                }
                destination.TotalPacks = source.Products.SelectMany(product => product.FulfilledQuantities).Sum(line => line.Quantity);
            })
            .ForMember(
                dest => dest.HasInvoice,
                opt => opt.MapFrom<AllocateProductionOrderHasInvoice>()
            )
            .ForMember(
                dest => dest.HasWayBill,
                opt => opt.MapFrom<AllocateProductionOrderHasWayBill>()
            )
            .ForMember(
                dest => dest.InvoiceCode,
                opt => opt.MapFrom<AllocateProductionOrderInvoiceCode>()
            );
        CreateMap<AllocateProductionOrderProduct, AllocateProductionOrderProductDto>();
        CreateMap<AllocateProductQuantity, AllocateProductQuantityDto>()
            .ForMember(
                dest => dest.BatchPackagingRecord,
                opt => opt.MapFrom<AllocateProductQuantityBpr>()
            );

        CreateMap<ProductionOrderWaybill, ProductionOrderWaybillDto>();

        #endregion

        #region Uniformity Of Weight

        CreateMap<CreateUniformityOfWeight, UniformityOfWeight>();
        CreateMap<UniformityOfWeight, UniformityOfWeightDto>();

        CreateMap<CreateUniformityOfWeightResponse, UniformityOfWeightResponse>();
        CreateMap<UniformityOfWeightResponse, UniformityOfWeightResponseDto>();

        #endregion

        #region Services

        CreateMap<CreateServiceRequest, Service>();
        CreateMap<Service, ServiceDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        #endregion

        #region Service Providers

        CreateMap<CreateServiceProviderRequest, ServiceProvider>();
        CreateMap<ServiceProvider, ServiceProviderDto>();
        CreateMap<ServiceProvider, ServiceProviderReducedDto>();

        #endregion

        #region Vendors

        CreateMap<CreateVendorRequest, Vendor>();
        CreateMap<Vendor, VendorDto>();

        CreateMap<VendorItem, VendorItemDto>();

        #endregion

        #region Items
        CreateMap<ItemCategory, ItemCategoryDto>();
        CreateMap<CreateItemsRequest, Item>();
        CreateMap<Item, ItemDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        #endregion

        #region ProformaInvoice

        CreateMap<CreateProformaInvoice, ProformaInvoice>();
        CreateMap<CreateProformaInvoiceProduct, ProformaInvoiceProduct>();
        CreateMap<ProformaInvoice, ProformaInvoiceDto>();
        CreateMap<ProformaInvoiceProduct, ProformaInvoiceProductDto>();

        #endregion

        #region Invoice

        CreateMap<CreateInvoice, Invoice>();
        CreateMap<CreateInvoiceAmount, InvoiceAmount>();
        CreateMap<Invoice, InvoiceDto>();
        CreateMap<InvoiceAmount, InvoiceAmountDto>();

        #endregion

        #region Item Stock Requisitions

        CreateMap<ItemStockRequisition, ItemStockRequisitionDto>()
            .ForMember(
                dest => dest.RequisitionItems,
                opt => opt.MapFrom(src => src.RequisitionItems.Select(ri => ri.Item))
            );
        CreateMap<CreateItemStockRequisitionRequest, ItemStockRequisition>()
            .ForMember(dest => dest.RequisitionItems, opt => opt.Ignore());

        CreateMap<StockItems, ItemStockRequisitionItem>()
            .ForMember(dest => dest.ItemStockRequisitionId, opt => opt.Ignore())
            .ForMember(dest => dest.ItemId, opt => opt.MapFrom(src => src.ItemId))
            .ForMember(
                dest => dest.QuantityRequested,
                opt => opt.MapFrom(src => src.QuantityRequested)
            );

        CreateMap<IssueItemStockRequisition, IssueItemStockRequisitionDto>();
        CreateMap<ItemStockRequisitionItem, ItemStockRequisitionItemDto>();

        #endregion

        #region Inventory Procurement

        CreateMap<CreateInventoryPurchaseRequisition, InventoryPurchaseRequisition>();
        CreateMap<CreateInventoryPurchaseRequisitionItem, InventoryPurchaseRequisitionItem>();

        CreateMap<InventoryPurchaseRequisition, InventoryPurchaseRequisitionDto>();
        CreateMap<InventoryPurchaseRequisitionItem, InventoryPurchaseRequisitionItemDto>();

        CreateMap<CreateMarketRequisition, MarketRequisition>();
        CreateMap<MarketRequisition, MarketRequisitionDto>();

        CreateMap<SourceInventoryRequisition, SourceInventoryRequisitionDto>();
        CreateMap<CreateSourceInventoryRequisitionItem, SourceInventoryRequisitionItemDto>();
        CreateMap<SourceInventoryRequisitionItem, SourceInventoryRequisitionItemDto>();
        CreateMap<SourceInventoryRequisition, VendorQuotationRequest>()
            .ForMember(dest => dest.Items, opt => opt.MapFrom(src => src.Items));

        CreateMap<CreateMarketRequisitionVendor, MarketRequisitionVendor>();
        CreateMap<CreateMarketRequisitionVendorDetails, MarketRequisitionVendor>();
        CreateMap<VendorQuotation, VendorQuotationDto>();
        CreateMap<VendorQuotationItem, VendorQuotationItemDto>();

        CreateMap<MarketRequisitionVendor, MarketRequisitionVendorDto>();

        #endregion

        #region Damaged Stocks

        CreateMap<CreateDamagedStockRequest, DamagedStock>();
        CreateMap<DamagedStock, DamagedStockDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());

        #endregion

        #region Recoverable Item Damage Report

        CreateMap<CreateRecoverableItemReportRequest, RecoverableItemReport>();
        CreateMap<RecoverableItemReport, RecoverableItemReportDto>();

        #endregion

        #region Stock Entries
        CreateMap<StockEntry, StockEntryDto>();

        #endregion

        #region Job Requests

        CreateMap<CreateJobRequest, JobRequest>();
        CreateMap<UpdateJobRequestRequest, JobRequest>()
            .ForAllMembers(opts => opts.Condition((_, dest, srcMember) => srcMember != null));
        CreateMap<JobRequest, JobRequestDto>();
        CreateMap<JobRequest, JobRequestReducedDto>();

        #region IT Support Tickets

        CreateMap<CreateTicketRequest, Ticket>();
        CreateMap<Ticket, TicketDto>()
            .ForMember(dest => dest.Attachments, opt => opt.MapFrom<AttachmentsResolver>());
        CreateMap<TicketActivity, TicketActivityDto>();

        #endregion

        // Job Execution
        CreateMap<JobExecution, JobExecutionDto>();

        // Job Activity
        CreateMap<JobActivity, JobActivityDto>();

        // Consumed Items
        CreateMap<ConsumedItem, ConsumedItemDto>();

        // Job Order
        CreateMap<CreateJobOrderRequest, JobOrder>();
        CreateMap<JobOrder, JobOrderDto>();
        CreateMap<JobOrder, JobOrderReducedDto>();
        CreateMap<JobOrderServiceProvider, JobOrderServiceProviderDto>();

        // Job Order Execution
        CreateMap<JobOrderExecution, JobOrderExecutionDto>();

        // Service Quotation
        CreateMap<CreateServiceQuotationRequest, ServiceQuotation>();
        CreateMap<UpdateServiceQuotationRequest, ServiceQuotation>()
            .ForAllMembers(opts => opts.Condition((src, dest, srcMember) => srcMember != null));
        CreateMap<ServiceQuotation, ServiceQuotationDto>()
            .ForMember(dest => dest.Service, opt => opt.MapFrom(src => src.JobOrder.Service))
            .ForMember(dest => dest.JobOrderStatus, opt => opt.MapFrom(src => src.JobOrder.Status));
        CreateMap<ServiceQuotation, ServiceQuotationReducedDto>()
            .ForMember(dest => dest.Service, opt => opt.MapFrom(src => src.JobOrder.Service));
        CreateMap<CreateServiceCharge, ServiceCharge>();
        CreateMap<ServiceCharge, ServiceChargeDto>();

        // Quotation Item
        CreateMap<CreateQuotationItemRequest, QuotationItem>();
        CreateMap<QuotationItem, QuotationItemDto>();

        // Service Proforma Invoice
        CreateMap<ServiceProformaInvoice, ServiceProformaInvoiceDto>();
        CreateMap<ServiceProformaInvoiceItem, ServiceProformaInvoiceItemDto>();

        // Service Memo
        CreateMap<CreateServiceMemoRequest, ServiceMemo>();
        CreateMap<UpdateServiceMemoRequest, ServiceMemo>()
            .ForAllMembers(opts => opts.Condition((src, dest, srcMember) => srcMember != null));
        CreateMap<ServiceMemo, ServiceMemoDto>();

        #endregion

        #region Memo

        CreateMap<Memo, MemoDto>();
        CreateMap<MemoItem, MemoItemDto>()
            .ConvertUsing(
                (src, dest, ctx) =>
                {
                    var dto = new MemoItemDto
                    {
                        Id = src.Id,
                        Memo =
                            src.Memo != null
                                ? new CollectionItemDto { Id = src.Memo.Id, Code = src.Memo.Code }
                                : null,
                        Vendor =
                            src.VendorQuotationItem?.VendorQuotation?.Vendor != null
                                ? new CollectionItemDto
                                {
                                    Id = src.VendorQuotationItem.VendorQuotation.Vendor.Id,
                                    Name = src.VendorQuotationItem.VendorQuotation.Vendor.Name,
                                }
                                : (
                                    src.MarketRequisitionVendorId.HasValue
                                        ? new CollectionItemDto
                                        {
                                            Name = src.MarketRequisitionVendor?.VendorName,
                                        }
                                        : null
                                ),
                        Item =
                            src.Item != null
                                ? new CollectionItemDto
                                {
                                    Id = src.Item.Id,
                                    Code = src.Item.Code,
                                    Name = src.Item.Name,
                                }
                                : null,
                        UoM =
                            src.UoM != null
                                ? new UnitOfMeasureDto
                                {
                                    Id = src.UoM.Id,
                                    Name = src.UoM.Name,
                                    Symbol = src.UoM.Symbol,
                                    Description = src.UoM.Description,
                                    IsScalable = src.UoM.IsScalable,
                                    IsRawMaterial = src.UoM.IsRawMaterial,
                                    Type = src.UoM.Type,
                                    Category = src.UoM.Category,
                                    CreatedAt = src.UoM.CreatedAt,
                                }
                                : null,
                        Quantity = src.Quantity,
                        PricePerUnit = src.PricePerUnit,
                        TermsOfPayment =
                            src.MarketRequisitionVendor?.TermsOfPayment != null
                                ? new CollectionItemDto
                                {
                                    Id = src.MarketRequisitionVendor.TermsOfPayment.Id,
                                    Name = src.MarketRequisitionVendor.TermsOfPayment.Name,
                                }
                                : null,
                        DeliveryMode = src.MarketRequisitionVendor?.DeliveryMode,
                        EstimatedDeliveryDate =
                            src.MarketRequisitionVendor?.EstimatedDeliveryDate ?? default,
                        CreatedAt = src.CreatedAt,
                        PurchasedAt = src.PurchasedAt,
                        VendorQuotationItemId = src.VendorQuotationItemId,
                        MarketRequisitionVendorId = src.MarketRequisitionVendorId,
                    };
                    return dto;
                }
            );

        #endregion

        #region Item Transaction Reports

        CreateMap<ItemTransactionLog, ItemTransactionLogDto>();

        #endregion

        #region Swap Request

        CreateMap<CreateSwapRequest, SwapRequest>();
        CreateMap<CreateSwapShelfMaterialBatch, SwapShelfMaterialBatchDto>();
        CreateMap<SwapRequest, SwapRequestDto>();
        CreateMap<SwapShelfMaterialBatch, SwapShelfMaterialBatchDto>();

        #endregion

        #region Threshold

        CreateMap<Threshold, ThresholdDto>();

        #endregion

        #region Site

        CreateMap<Site, SiteDto>();

        #endregion

        #region STP Document

        CreateMap<StpDocument, StpDocumentDto>()
            .ForMember(dest => dest.Versions, opt => opt.Ignore())
            .ForMember(
                dest => dest.LockedByName,
                opt => opt.MapFrom(src => src.LockedBy != null ? $"{src.LockedBy.FirstName} {src.LockedBy.LastName}" : null)
            );

        CreateMap<StpDocumentVersion, StpDocumentVersionDto>()
            .ForMember(dest => dest.IsSuperseded, opt => opt.Ignore())
            .ForMember(dest => dest.IsEffective, opt => opt.Ignore())
            .ForMember(
                dest => dest.CreatedByName,
                opt => opt.MapFrom(src => src.CreatedBy != null ? $"{src.CreatedBy.FirstName} {src.CreatedBy.LastName}" : null)
            );

        CreateMap<StpDocumentSignature, StpDocumentSignatureDto>()
            .ForMember(
                dest => dest.CreatedByName,
                opt => opt.MapFrom(src => src.CreatedBy != null ? $"{src.CreatedBy.FirstName} {src.CreatedBy.LastName}" : null)
            );

        #endregion
    }
}
