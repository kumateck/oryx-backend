using System.Reflection;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using DOMAIN.Entities.Alerts;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Attachments;
using DOMAIN.Entities.StpDocuments;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Auth;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BillOfMaterials;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.Charges;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Children;
using DOMAIN.Entities.CompanyWorkingDays;
using DOMAIN.Entities.Countries;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.DamagedStocks;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Designations;
using DOMAIN.Entities.EmployeeHistories;
using DOMAIN.Entities.ErrorLogs;
using DOMAIN.Entities.EmployeeDetailChanges;
using DOMAIN.Entities.MedicalChecks;
using DOMAIN.Entities.StaffLoans;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Formulas;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.Holidays;
using DOMAIN.Entities.Instruments;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.InventoryLedgers;
using DOMAIN.Entities.ItemGrns;
using DOMAIN.Entities.ItemInventoryTransactions;
using DOMAIN.Entities.Items;
using DOMAIN.Entities.Items.Requisitions;
using DOMAIN.Entities.ItemShipments;
using DOMAIN.Entities.ItemStockRequisitions;
using DOMAIN.Entities.ItemTransactionLogs;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.LeaveBalances;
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
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Organizations;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Performance;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Procurement.Manufacturers;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.ProductAnalyticalRawData;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.ProductionSchedules.StockTransfers;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Equipments;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.ProductsSampling;
using DOMAIN.Entities.ProductStandardTestProcedures;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.RecoverableItemsReports;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Routes;
using DOMAIN.Entities.Services;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftCrews;
using DOMAIN.Entities.ShiftHandovers;
using DOMAIN.Entities.EmploymentContracts;
using DOMAIN.Entities.Leavers;
using DOMAIN.Entities.Recruitment;
using DOMAIN.Entities.StaffCases;
using DOMAIN.Entities.ShiftPatterns;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftSwaps;
using DOMAIN.Entities.ShiftTypes;
using DOMAIN.Entities.StaffingNeeds;
using DOMAIN.Entities.StaffTraining;
using DOMAIN.Entities.StepSigning;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Sites;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.StockAdjustments;
using DOMAIN.Entities.StockEntries;
using DOMAIN.Entities.Thresholds;
using DOMAIN.Entities.Tickets;
using DOMAIN.Entities.UniformityOfWeights;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.VendorQuotations;
using DOMAIN.Entities.Vendors;
using DOMAIN.Entities.Warehouses;
using DOMAIN.Entities.WorkOrders;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Configuration = DOMAIN.Entities.Configurations.Configuration;
using ServiceProvider = DOMAIN.Entities.ServiceProviders.ServiceProvider;

namespace INFRASTRUCTURE.Context;

public partial class ApplicationDbContext(
    DbContextOptions<ApplicationDbContext> options,
    ICurrentUserService currentUserService
) : IdentityDbContext<User, Role, Guid>(options), IDataProtectionKeyContext
{
    public Guid? CurrentActorId => currentUserService.UserId;

    // Build brief 11: persists the Data Protection key ring to the database (see
    // AddDataProtection().PersistKeysToDbContext<ApplicationDbContext>() in Program.cs) rather
    // than the framework's default local-filesystem key ring, which would make a key encrypted
    // on one instance undecryptable after a restart or on any other instance behind a load
    // balancer. Required by Microsoft.AspNetCore.DataProtection.EntityFrameworkCore's
    // IDataProtectionKeyContext contract.
    public DbSet<Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey> DataProtectionKeys { get; set; }


    #region Auth
    public DbSet<PasswordReset> PasswordResets { get; set; }
    public DbSet<RefreshToken> RefreshTokens { get; set; }

    #endregion

    #region Organization

    public DbSet<Organization> Organizations { get; set; }
    public DbSet<Site> Sites { get; set; }

    #endregion

    #region Resources

    public DbSet<Resource> Resources { get; set; }

    #endregion

    #region Material

    public DbSet<Material> Materials { get; set; }
    public DbSet<MaterialType> MaterialTypes { get; set; }
    public DbSet<MaterialCategory> MaterialCategories { get; set; }

    public DbSet<Sr> Srs { get; set; }

    public DbSet<MaterialBatch> MaterialBatches { get; set; }
    public DbSet<MigrationRetestDateChange> MigrationRetestDateChanges { get; set; }
    public DbSet<IssuedBmrChange> IssuedBmrChanges { get; set; }
    public DbSet<IssuedBmrRevision> IssuedBmrRevisions { get; set; }
    public DbSet<MaterialRetestRequest> MaterialRetestRequests { get; set; }
    public DbSet<MaterialRetestEvent> MaterialRetestEvents { get; set; }
    public DbSet<ResponseReworkTask> ResponseReworkTasks { get; set; }
    public DbSet<MaterialBatchEvent> MaterialBatchEvents { get; set; }
    public DbSet<MassMaterialBatchMovement> MassMaterialBatchMovements { get; set; }
    public DbSet<DistributedRequisitionMaterial> DistributedRequisitionMaterials { get; set; }
    public DbSet<DistributedFinishedProduct> DistributedFinishedProducts { get; set; }
    public DbSet<MaterialItemDistribution> MaterialItemDistributions { get; set; }
    public DbSet<MaterialBatchReservedQuantity> MaterialBatchReservedQuantities { get; set; }
    public DbSet<MaterialReturnNote> MaterialReturnNotes { get; set; }
    public DbSet<MaterialReturnNoteFullReturn> MaterialReturnNoteFullReturns { get; set; }
    public DbSet<MaterialReturnNotePartialReturn> MaterialReturnNotePartialReturns { get; set; }
    public DbSet<MaterialDepartment> MaterialDepartments { get; set; }
    public DbSet<HoldingMaterialTransfer> HoldingMaterialTransfers { get; set; }
    public DbSet<HoldingMaterialTransferBatch> HoldingMaterialTransferBatches { get; set; }

    public DbSet<MaterialSpecification> MaterialSpecifications { get; set; }
    public DbSet<SpecificationMicrobialLimit> SpecificationMicrobialLimits { get; set; }
    public DbSet<SpecificationCoaReporting> SpecificationCoaReportings { get; set; }
    public DbSet<SpecificationCoaOutput> SpecificationCoaOutputs { get; set; }

    public DbSet<MaterialReject> MaterialRejects { get; set; }
    public DbSet<DistributeMaterial> DistributeMaterials { get; set; }

    #endregion

    #region UnitOfMeasure

    public DbSet<UnitOfMeasure> UnitOfMeasures { get; set; }

    #endregion

    #region PackageStyle

    public DbSet<PackageStyle> PackageStyles { get; set; }

    #endregion

    #region TermsOfPayment

    public DbSet<TermsOfPayment> TermsOfPayments { get; set; }

    #endregion

    #region DeliveryMode

    public DbSet<DeliveryMode> DeliveryModes { get; set; }

    #endregion

    #region Products

    public DbSet<Product> Products { get; set; }
    public DbSet<ProductCategory> ProductCategories { get; set; }
    public DbSet<ProductBillOfMaterial> ProductBillOfMaterials { get; set; }
    public DbSet<FinishedProduct> FinishedProducts { get; set; }

    public DbSet<ProductPackage> ProductPackages { get; set; }
    public DbSet<ProductPackageSubstitute> ProductPackageSubstitutes { get; set; }
    public DbSet<PackageType> PackageTypes { get; set; }

    public DbSet<ProductSpecification> ProductSpecifications { get; set; }
    public DbSet<ProductPacking> ProductPackings { get; set; }
    public DbSet<ProductPackingRevision> ProductPackingRevisions { get; set; }
    public DbSet<ProductReleaseTestRevision> ProductReleaseTestRevisions { get; set; }

    #endregion

    #region BoM

    public DbSet<BillOfMaterial> BillOfMaterials { get; set; }
    public DbSet<BillOfMaterialItem> BillOfMaterialItems { get; set; }
    public DbSet<BillOfMaterialItemSubstitute> BillOfMaterialItemSubstitutes { get; set; }

    #endregion

    #region WorkOrder

    public DbSet<WorkOrder> WorkOrders { get; set; }
    public DbSet<ProductionStep> ProductionSteps { get; set; }

    #endregion

    #region ProductionSchedule

    public DbSet<ProductionSchedule> ProductionSchedules { get; set; }
    public DbSet<ProductionScheduleItem> ProductionScheduleItems { get; set; }
    public DbSet<ProductionScheduleProduct> ProductionScheduleProducts { get; set; }
    public DbSet<StockTransfer> StockTransfers { get; set; }
    public DbSet<StockTransferSource> StockTransferSources { get; set; }

    public DbSet<PackingDeviation> PackingDeviations { get; set; }
    public DbSet<RawMaterialReconciliation> RawMaterialReconciliations { get; set; }
    public DbSet<FinalPacking> FinalPackings { get; set; }
    public DbSet<FinalPackingMaterial> FinalPackingMaterials { get; set; }
    public DbSet<ProductionExtraPacking> ProductionExtraPackings { get; set; }
    public DbSet<ProductionExtraPackingApproval> ProductionExtraPackingApprovals { get; set; }

    public DbSet<MarketType> MarketTypes { get; set; }

    #endregion

    #region FinishedGoodsTransferNote

    public DbSet<FinishedGoodsTransferNote> FinishedGoodsTransferNotes { get; set; }
    public DbSet<FinishedGoodsTransferNoteApproval> FinishedGoodsTransferNoteApprovals { get; set; }
    public DbSet<FinishedProductBatchMovement> FinishedProductBatchMovements { get; set; }
    public DbSet<FinishedProductBatchEvent> FinishedProductBatchEvents { get; set; }

    #endregion

    #region WorkCenter

    public DbSet<WorkCenter> WorkCenters { get; set; }

    #endregion

    #region Operation

    public DbSet<Operation> Operations { get; set; }

    #endregion

    #region Route

    public DbSet<Route> Routes { get; set; }
    public DbSet<RouteResource> RouteResources { get; set; }
    public DbSet<RouteResponsibleUser> RouteResponsibleUsers { get; set; }
    public DbSet<RouteResponsibleRole> RouteResponsibleRoles { get; set; }
    public DbSet<RouteWorkCenter> RouteWorkCenters { get; set; }

    #endregion

    #region Configuration
    public DbSet<Configuration> Configurations { get; set; }
    #endregion

    #region Requisition

    public DbSet<Requisition> Requisitions { get; set; }
    public DbSet<RequisitionItem> RequisitionItems { get; set; }
    public DbSet<RequisitionApproval> RequisitionApprovals { get; set; }

    public DbSet<SourceRequisition> SourceRequisitions { get; set; }
    public DbSet<SourceRequisitionItem> SourceRequisitionItems { get; set; }
    public DbSet<SupplierQuotation> SupplierQuotations { get; set; }
    public DbSet<SupplierQuotationItem> SupplierQuotationItems { get; set; }

    #endregion

    #region Approvals

    public DbSet<Approval> Approvals { get; set; }
    public DbSet<ApprovalStage> ApprovalStages { get; set; }
    public DbSet<ApprovalActionLog> ApprovalActionLogs { get; set; }
    public DbSet<ApprovalDelegation> ApprovalDelegations { get; set; }

    #endregion

    #region Warehouse

    public DbSet<Warehouse> Warehouses { get; set; }
    public DbSet<WarehouseLocation> WarehouseLocations { get; set; }
    public DbSet<WarehouseLocationRack> WarehouseLocationRacks { get; set; }
    public DbSet<WarehouseLocationShelf> WarehouseLocationShelves { get; set; }
    public DbSet<ShelfMaterialBatch> ShelfMaterialBatches { get; set; }
    public DbSet<WarehouseArrivalLocation> WarehouseArrivalLocations { get; set; }
    public DbSet<SwapRequest> SwapRequests { get; set; }
    public DbSet<WarehouseLocationName> WarehouseLocationNames => Set<WarehouseLocationName>();

    #endregion

    #region BinCardInformation

    public DbSet<BinCardInformation> BinCardInformation { get; set; }
    public DbSet<ProductBinCardInformation> ProductBinCardInformation { get; set; }

    #endregion

    #region StockMigrations

    public DbSet<DOMAIN.Entities.Materials.StockMigrations.StockMigration> StockMigrations { get; set; }
    public DbSet<DOMAIN.Entities.Materials.StockMigrations.StockMigrationBalance> StockMigrationBalances { get; set; }
    public DbSet<DOMAIN.Entities.Materials.StockMigrations.StockMigrationLine> StockMigrationLines { get; set; }
    public DbSet<DOMAIN.Entities.Materials.StockMigrations.StockMigrationWriteOff> StockMigrationWriteOffs { get; set; }

    #endregion

    #region Procurement

    public DbSet<Supplier> Suppliers { get; set; }
    public DbSet<SupplierManufacturer> SupplierManufacturers { get; set; }
    public DbSet<SupplierCertification> SupplierCertifications { get; set; }
    public DbSet<SupplierContact> SupplierContacts { get; set; }
    public DbSet<SupplierBankDetail> SupplierBankDetails { get; set; }
    public DbSet<SupplierPricingAgreement> SupplierPricingAgreements { get; set; }
    public DbSet<SupplierPricingAgreementApproval> SupplierPricingAgreementApprovals { get; set; }
    public DbSet<SupplierPerformanceRecord> SupplierPerformanceRecords { get; set; }
    public DbSet<Manufacturer> Manufacturers { get; set; }
    public DbSet<ManufacturerMaterial> ManufacturerMaterials { get; set; }

    #endregion

    #region Country

    public DbSet<Country> Countries { get; set; }

    #endregion

    #region Department

    public DbSet<Department> Departments { get; set; }
    public DbSet<RoleDepartment> RoleDepartments { get; set; }

    #endregion

    #region Attachment

    public DbSet<Attachment> Attachments { get; set; }

    #endregion

    #region StpDocument

    public DbSet<StpDocument> StpDocuments { get; set; }

    public DbSet<StpDocumentVersion> StpDocumentVersions { get; set; }

    public DbSet<StpDocumentSignature> StpDocumentSignatures { get; set; }

    #endregion

    #region Currency

    public DbSet<Currency> Currencies { get; set; }
    public DbSet<ExchangeRate> ExchangeRates { get; set; }

    #endregion

    #region Payments

    public DbSet<Payment> Payments { get; set; }
    public DbSet<PaymentApproval> PaymentApprovals { get; set; }

    #endregion

    #region Purchase Order

    public DbSet<PurchaseOrder> PurchaseOrders { get; set; }
    public DbSet<PurchaseOrderApproval> PurchaseOrderApprovals { get; set; }
    public DbSet<PurchaseOrderItem> PurchaseOrderItems { get; set; }
    public DbSet<PurchaseOrderInvoice> PurchaseOrderInvoices { get; set; }
    public DbSet<BillingSheet> BillingSheets { get; set; }
    public DbSet<BillingSheetCharge> BillingSheetCharges { get; set; }
    public DbSet<BillingSheetApproval> BillingSheetApprovals { get; set; }
    public DbSet<DOMAIN.Entities.Approvals.DocumentApproval> DocumentApprovals { get; set; }

    #endregion

    #region Shipment Document

    public DbSet<ShipmentDocument> ShipmentDocuments { get; set; }
    public DbSet<ShipmentDocumentApproval> ShipmentDocumentApprovals { get; set; }
    public DbSet<ShipmentDiscrepancyApproval> ShipmentDiscrepancyApprovals { get; set; }
    public DbSet<ShipmentInvoice> ShipmentInvoices { get; set; }
    public DbSet<ShipmentDiscrepancy> ShipmentDiscrepancies { get; set; }
    public DbSet<ShipmentDiscrepancyType> ShipmentDiscrepancyTypes { get; set; }
    public DbSet<ShipmentInvoiceItem> ShipmentInvoiceItems { get; set; }
    public DbSet<ShipmentShortageReceipt> ShipmentShortageReceipts { get; set; }

    #endregion

    #region Form

    public DbSet<Form> Forms { get; set; }
    public DbSet<FormSection> FormSections { get; set; }
    public DbSet<FormSectionLimitRevision> FormSectionLimitRevisions { get; set; }
    public DbSet<SpecificationLimitRevision> SpecificationLimitRevisions { get; set; }
    public DbSet<FormField> FormFields { get; set; }
    public DbSet<Question> Questions { get; set; }
    public DbSet<QuestionOption> QuestionOptions { get; set; }
    public DbSet<Response> Responses { get; set; }
    public DbSet<FormResponse> FormResponses { get; set; }
    public DbSet<FormReviewer> FormReviewers { get; set; }
    public DbSet<FormAssignee> FormAssignees => Set<FormAssignee>();
    public DbSet<FormFieldAssignee> FormFieldAssignees => Set<FormFieldAssignee>();
    public DbSet<ResponseApproval> ResponseApprovals { get; set; }

    public DbSet<FormulaDefinition> FormulaDefinitions { get; set; }
    public DbSet<QuestionFormulaDefinition> QuestionFormulaDefinitions { get; set; }
    public DbSet<FormulaRevision> FormulaRevisions { get; set; }
    public DbSet<FormulaRevisionAudit> FormulaRevisionAudits { get; set; }
    public DbSet<LegacyFormulaArtifact> LegacyFormulaArtifacts { get; set; }
    public DbSet<LegacyKeyMapping> LegacyKeyMappings { get; set; }
    public DbSet<FormRevision> FormRevisions { get; set; }
    public DbSet<FormRevisionAudit> FormRevisionAudits { get; set; }
    public DbSet<FormFieldRevision> FormFieldRevisions { get; set; }
    public DbSet<FormFieldFormulaConfiguration> FormFieldFormulaConfigurations { get; set; }
    public DbSet<ResponseFormulaSnapshot> ResponseFormulaSnapshots { get; set; }
    public DbSet<FormulaExecution> FormulaExecutions { get; set; }
    public DbSet<ResponseFormulaSubmissionSet> ResponseFormulaSubmissionSets { get; set; }
    public DbSet<ResponseFormulaSubmissionExecution> ResponseFormulaSubmissionExecutions { get; set; }
    public DbSet<FormulaMigrationRun> FormulaMigrationRuns { get; set; }
    public DbSet<FormulaMigrationItem> FormulaMigrationItems { get; set; }
    public DbSet<FormulaReconciliationResult> FormulaReconciliationResults { get; set; }

    #endregion

    #region Production

    public DbSet<BatchManufacturingRecord> BatchManufacturingRecords { get; set; }
    public DbSet<BatchPackagingRecord> BatchPackagingRecords { get; set; }
    public DbSet<ProductionActivity> ProductionActivities { get; set; }
    public DbSet<ProductionActivityStep> ProductionActivitySteps { get; set; }
    public DbSet<ProductionActivityStepUser> ProductionActivityStepUsers { get; set; }
    public DbSet<ProductionActivityStepResource> ProductionActivityStepResources { get; set; }
    public DbSet<ProductionActivityStepWorkCenter> ProductionActivityStepWorkCenters { get; set; }
    public DbSet<ProductionActivityLog> ProductionActivityLogs { get; set; }
    public DbSet<ErrorLog> ErrorLogs { get; set; }

    public DbSet<ProductionOrder> ProductionOrders { get; set; }
    public DbSet<DepartmentProductionOrder> DepartmentProductionOrders => Set<DepartmentProductionOrder>();
    public DbSet<DepartmentProductionOrderDemand> DepartmentProductionOrderDemands => Set<DepartmentProductionOrderDemand>();
    public DbSet<ProductionOrderApprovals> ProductionOrderApprovals { get; set; }
    public DbSet<AllocateProductionOrder> AllocateProductionOrders { get; set; }
    public DbSet<AllocateProductionOrderApprovals> AllocateProductionOrderApprovals { get; set; }
    public DbSet<ProductionOrderWaybill> ProductionOrderWaybills => Set<ProductionOrderWaybill>();

    #endregion

    #region Checklist

    public DbSet<Checklist> Checklists { get; set; }

    #endregion

    #region GRN

    public DbSet<Grn> Grns { get; set; }

    #endregion

    #region Equipment

    public DbSet<Equipment> Equipments { get; set; }

    public DbSet<QcEquipment> QcEquipments { get; set; }
    public DbSet<QcEquipmentCategory> QcEquipmentCategories { get; set; }

    public DbSet<MicrobialRequirement> MicrobialRequirements => Set<MicrobialRequirement>();
    public DbSet<CommercialCoaItem> CommercialCoaItems => Set<CommercialCoaItem>();
    public DbSet<CommercialCertificate> CommercialCertificates => Set<CommercialCertificate>();
    public DbSet<RoutineArd> RoutineArds => Set<RoutineArd>();
    public DbSet<RoutineCoaItem> RoutineCoaItems => Set<RoutineCoaItem>();
    public DbSet<RoutineDefinition> RoutineDefinitions => Set<RoutineDefinition>();
    public DbSet<RoutineExecution> RoutineExecutions => Set<RoutineExecution>();
    public DbSet<RoutineSample> RoutineSamples => Set<RoutineSample>();
    public DbSet<RoutineTrack> RoutineTracks => Set<RoutineTrack>();
    public DbSet<RoutineAuditEvent> RoutineAuditEvents => Set<RoutineAuditEvent>();
    public DbSet<RoutineCertificate> RoutineCertificates => Set<RoutineCertificate>();
    public DbSet<WaterQualityPeriod> WaterQualityPeriods => Set<WaterQualityPeriod>();
    public DbSet<WaterUseRecord> WaterUseRecords => Set<WaterUseRecord>();

    #endregion

    #region Charge

    public DbSet<Charge> Charges { get; set; }

    #endregion

    #region Employee

    public DbSet<Employee> Employees { get; set; }
    public DbSet<EmployeeDetailChange> EmployeeDetailChanges { get; set; }
    public DbSet<StaffLoan> StaffLoans { get; set; }
    public DbSet<StaffLoanRepayment> StaffLoanRepayments { get; set; }
    public DbSet<StaffLoanRules> StaffLoanRules { get; set; }
    public DbSet<MedicalCheckType> MedicalCheckTypes { get; set; }
    public DbSet<MedicalCheck> MedicalChecks { get; set; }

    #endregion

    #region Children

    public DbSet<Child> Children { get; set; }

    #endregion

    #region Permission

    public DbSet<PermissionType> PermissionTypes { get; set; }

    #endregion

    #region Employement History

    public DbSet<EmploymentHistory> EmploymentHistories { get; set; }

    #endregion

    #region Designation

    public DbSet<Designation> Designations { get; set; }

    #endregion

    #region Leave
    public DbSet<LeaveType> LeaveTypes { get; set; }
    public DbSet<LeaveEntitlement> LeaveEntitlements { get; set; }
    public DbSet<LeaveRules> LeaveRules { get; set; }
    public DbSet<LeaveGradeRule> LeaveGradeRules { get; set; }
    public DbSet<LeaveEntry> LeaveEntries { get; set; }
    public DbSet<LeaveRequest> LeaveRequests { get; set; }
    public DbSet<LeaveRequestApproval> LeaveRequestApprovals { get; set; }

    #endregion

    #region Overtime Request

    public DbSet<OvertimeRequest> OvertimeRequests { get; set; }
    public DbSet<OvertimeRequestApproval> OvertimeRequestApprovals { get; set; }

    #endregion

    #region Payroll

    public DbSet<DesignationPay> DesignationPayDefaults { get; set; }
    public DbSet<EmployeeCompensation> EmployeeCompensations { get; set; }
    public DbSet<CompensationAllowance> CompensationAllowances { get; set; }
    public DbSet<PayGrade> PayGrades { get; set; }
    public DbSet<PayeTaxBand> PayeTaxBands { get; set; }
    public DbSet<SsnitRate> SsnitRates { get; set; }
    public DbSet<OvertimeRate> OvertimeRates { get; set; }
    public DbSet<PayrollRules> PayrollRules { get; set; }
    public DbSet<PayrollDeduction> PayrollDeductions { get; set; }
    public DbSet<PayrollAddition> PayrollAdditions { get; set; }
    public DbSet<EmployeeTaxRelief> EmployeeTaxReliefs { get; set; }
    public DbSet<PayrollRun> PayrollRuns { get; set; }
    public DbSet<PayrollRunApproval> PayrollRunApprovals { get; set; }
    public DbSet<Payslip> Payslips { get; set; }
    public DbSet<PayslipLineItem> PayslipLineItems { get; set; }

    #endregion

    #region Performance

    public DbSet<PerformanceCycle> PerformanceCycles { get; set; }
    public DbSet<Goal> Goals { get; set; }
    public DbSet<PerformanceReview> PerformanceReviews { get; set; }
    public DbSet<GoalRating> GoalRatings { get; set; }
    public DbSet<PerformanceReviewApproval> PerformanceReviewApprovals { get; set; }

    #endregion

    #region Shifts

    public DbSet<ShiftType> ShiftTypes { get; set; }

    #endregion

    #region Shift Schedule
    public DbSet<ShiftSchedule> ShiftSchedules { get; set; }

    public DbSet<ShiftAssignment> ShiftAssignments { get; set; }

    #endregion

    #region Shift Category

    public DbSet<ShiftCategory> ShiftCategories { get; set; }
    public DbSet<WorkingHoursPolicy> WorkingHoursPolicies { get; set; }
    public DbSet<ShiftPattern> ShiftPatterns { get; set; }
    public DbSet<ShiftPatternDay> ShiftPatternDays { get; set; }
    public DbSet<ShiftCrew> ShiftCrews { get; set; }
    public DbSet<ShiftCrewMember> ShiftCrewMembers { get; set; }
    public DbSet<ShiftRosterRules> ShiftRosterRules { get; set; }
    public DbSet<ShiftRosterEvent> ShiftRosterEvents { get; set; }
    public DbSet<ShiftRosterChange> ShiftRosterChanges { get; set; }
    public DbSet<ShiftSwapRequest> ShiftSwapRequests { get; set; }
    public DbSet<Skill> Skills { get; set; }
    public DbSet<TrainingRecord> TrainingRecords { get; set; }
    public DbSet<StaffingNeed> StaffingNeeds { get; set; }
    public DbSet<StepSigningRules> StepSigningRules { get; set; }
    public DbSet<StepException> StepExceptions { get; set; }
    public DbSet<ShiftHandover> ShiftHandovers { get; set; }
    public DbSet<ShiftHandoverBatch> ShiftHandoverBatches { get; set; }
    public DbSet<EmploymentContract> EmploymentContracts { get; set; }
    public DbSet<EmploymentRules> EmploymentRules { get; set; }
    public DbSet<JobHistoryEntry> JobHistory { get; set; }
    public DbSet<LeaverCase> LeaverCases { get; set; }
    public DbSet<LeaverItem> LeaverItems { get; set; }
    public DbSet<LeaverChecklistItem> LeaverChecklist { get; set; }
    public DbSet<Vacancy> Vacancies { get; set; }
    public DbSet<Candidate> Candidates { get; set; }
    public DbSet<InterviewNote> InterviewNotes { get; set; }
    public DbSet<StaffCase> StaffCases { get; set; }
    public DbSet<StaffCaseNote> StaffCaseNotes { get; set; }

    #endregion

    #region Company Working Days

    public DbSet<CompanyWorkingDays> CompanyWorkingDays { get; set; }

    #endregion

    #region Holidays

    public DbSet<Holiday> Holidays { get; set; }

    #endregion

    #region Standard Test Procedures

    public DbSet<MaterialStandardTestProcedure> MaterialStandardTestProcedures { get; set; }

    public DbSet<ProductStandardTestProcedure> ProductStandardTestProcedures { get; set; }

    #endregion

    #region Analytical Raw Data

    public DbSet<MaterialAnalyticalRawData> MaterialAnalyticalRawData { get; set; }

    public DbSet<ProductAnalyticalRawData> ProductAnalyticalRawData { get; set; }

    #endregion

    #region Staff Requisitions

    public DbSet<StaffRequisition> StaffRequisitions { get; set; }

    public DbSet<StaffRequisitionApproval> StaffRequisitionApprovals { get; set; }

    #endregion

    #region Attendance Records
    public DbSet<AttendanceRecords> AttendanceRecords { get; set; }
    public DbSet<AttendanceCorrection> AttendanceCorrections { get; set; }
    public DbSet<AttendanceSettings> AttendanceSettings { get; set; }

    #endregion

    #region Alerts

    public DbSet<Alert> Alerts { get; set; }
    public DbSet<AlertRole> AlertRoles { get; set; }
    public DbSet<AlertUser> AlertUsers { get; set; }

    #endregion

    #region AnalyticalTestRequests

    public DbSet<AnalyticalTestRequest> AnalyticalTestRequests { get; set; }
    public DbSet<AnalyticalTestRequestAssignee> AnalyticalTestRequestAssignees { get; set; }
    public DbSet<ProductState> ProductStates { get; set; }
    public DbSet<DOMAIN.Entities.OosInvestigations.OosInvestigation> OosInvestigations { get; set; }

    #endregion

    #region Quality Audits

    public DbSet<DOMAIN.Entities.QualityAudits.QualityAudit> QualityAudits { get; set; }
    public DbSet<DOMAIN.Entities.QualityAudits.QualityAuditTeamMember> QualityAuditTeamMembers { get; set; }
    public DbSet<DOMAIN.Entities.QualityAudits.AuditChecklistTemplate> AuditChecklistTemplates { get; set; }
    public DbSet<DOMAIN.Entities.QualityAudits.AuditChecklistTemplateItem> AuditChecklistTemplateItems { get; set; }
    public DbSet<DOMAIN.Entities.QualityAudits.AuditChecklistResponse> AuditChecklistResponses { get; set; }
    public DbSet<DOMAIN.Entities.QualityAudits.AuditFinding> AuditFindings { get; set; }
    public DbSet<DOMAIN.Entities.QualityAudits.AuditCorrectiveAction> AuditCorrectiveActions { get; set; }

    #endregion

    #region Research & Development

    public DbSet<DOMAIN.Entities.RndProjects.RndProject> RndProjects { get; set; }
    public DbSet<DOMAIN.Entities.RndProjects.RndProjectApprovals> RndProjectApprovals { get; set; }
    public DbSet<DOMAIN.Entities.RndFormulations.RndFormulation> RndFormulations { get; set; }
    public DbSet<DOMAIN.Entities.RndFormulations.RndFormulationApprovals> RndFormulationApprovals { get; set; }
    public DbSet<DOMAIN.Entities.RndFormulations.RndFormulationItem> RndFormulationItems { get; set; }
    public DbSet<DOMAIN.Entities.RndFormulations.RndFormulationItemSubstitute> RndFormulationItemSubstitutes { get; set; }
    public DbSet<DOMAIN.Entities.RndTrialBatches.RndTrialBatch> RndTrialBatches { get; set; }
    public DbSet<DOMAIN.Entities.RndTrialBatches.RndTrialStage> RndTrialStages { get; set; }
    public DbSet<DOMAIN.Entities.RndTrialBatches.RndTrialFormulaLine> RndTrialFormulaLines { get; set; }
    public DbSet<DOMAIN.Entities.RndTrialBatches.RndEvent> RndEvents { get; set; }
    public DbSet<DOMAIN.Entities.RndTrialBatches.RndSignature> RndSignatures { get; set; }
    public DbSet<DOMAIN.Entities.RndTestRequests.RndTestRequest> RndTestRequests { get; set; }
    public DbSet<DOMAIN.Entities.RndTestRequests.RndTestRequestTest> RndTestRequestTests { get; set; }
    public DbSet<DOMAIN.Entities.RndTestRequests.RndTestResult> RndTestResults { get; set; }
    public DbSet<DOMAIN.Entities.RndAnalyticalMethods.RndAnalyticalMethod> RndAnalyticalMethods { get; set; }
    public DbSet<DOMAIN.Entities.RndStabilityStudies.RndStabilityChamber> RndStabilityChambers { get; set; }
    public DbSet<DOMAIN.Entities.RndStabilityStudies.RndStabilityStudy> RndStabilityStudies { get; set; }
    public DbSet<DOMAIN.Entities.RndStabilityStudies.RndStabilityPullPoint> RndStabilityPullPoints { get; set; }
    public DbSet<DOMAIN.Entities.RndTechnologyTransfers.RndTechnologyTransfer> RndTechnologyTransfers { get; set; }
    public DbSet<DOMAIN.Entities.RndTechnologyTransfers.RndProductionDraft> RndProductionDrafts { get; set; }
    public DbSet<DOMAIN.Entities.RndDocuments.RndDocument> RndDocuments { get; set; }
    public DbSet<DOMAIN.Entities.RndDeviations.RndDeviation> RndDeviations { get; set; }
    public DbSet<DOMAIN.Entities.RndMaterials.RndMaterialLot> RndMaterialLots { get; set; }
    public DbSet<DOMAIN.Entities.RndMaterials.RndWeighing> RndWeighings { get; set; }
    public DbSet<DOMAIN.Entities.RndMaterials.RndWeighingCheck> RndWeighingChecks { get; set; }
    public DbSet<DOMAIN.Entities.RndTrialBatches.RndStageEntry> RndStageEntries { get; set; }
    public DbSet<DOMAIN.Entities.RndAnalyticalMethods.RndMethodRequirement> RndMethodRequirements { get; set; }
    public DbSet<DOMAIN.Entities.RndAnalyticalMethods.RndMethodResult> RndMethodResults { get; set; }

    #endregion

    #region Sample Products

    public DbSet<ProductSampling> ProductSamplings { get; set; }

    #endregion

    #region Sample Materials

    public DbSet<MaterialSampling> MaterialSamplings { get; set; }
    public DbSet<PreSampleChecklist> PreSampleChecklists { get; set; }
    #endregion

    #region Notification

    public DbSet<Notification> Notifications { get; set; }
    public DbSet<NotificationRead> NotificationReads { get; set; }

    #endregion

    #region Customers

    public DbSet<Customer> Customers { get; set; }
    public DbSet<CustomerContact> CustomerContacts { get; set; }
    public DbSet<CustomerPricingAgreement> CustomerPricingAgreements { get; set; }
    public DbSet<CustomerQuotation> CustomerQuotations { get; set; }
    public DbSet<CustomerQuotationItem> CustomerQuotationItems { get; set; }
    public DbSet<CustomerQuotationApproval> CustomerQuotationApprovals { get; set; }

    #endregion

    #region Instrument

    public DbSet<Instrument> Instruments { get; set; }

    #endregion

    #region Uniformity Of Weight

    public DbSet<UniformityOfWeight> UniformityOfWeights { get; set; }
    public DbSet<UniformityOfWeightResponse> UniformityOfWeightResponses { get; set; }

    #endregion

    #region Services

    public DbSet<Service> Services { get; set; }
    public DbSet<ServiceProvider> ServiceProviders { get; set; }

    #endregion

    #region Items

    public DbSet<Item> Items { get; set; }
    public DbSet<ItemGrn> ItemGrns { get; set; }
    public DbSet<ItemCategory> ItemCategories { get; set; }
    public DbSet<ItemShipmentInvoice> ItemShipmentInvoices { get; set; }
    public DbSet<ItemShipmentInvoiceItem> ItemShipmentInvoiceItems { get; set; }
    public DbSet<ItemShipmentDocument> ItemShipmentDocuments { get; set; }
    public DbSet<ItemBillingSheet> ItemBillingSheets { get; set; }
    public DbSet<ItemBillingSheetCharge> ItemBillingSheetCharges { get; set; }

    #endregion

    #region Vendors
    public DbSet<Vendor> Vendors { get; set; }
    public DbSet<VendorItem> VendorItems { get; set; }

    #endregion

    #region Proforma Invoice

    public DbSet<ProformaInvoice> ProformaInvoices { get; set; }

    // public DbSet<InventoryProformaInvoice> InventoryProformaInvoices { get; set; }
    public DbSet<ProformaInvoiceProduct> ProformaInvoiceProducts { get; set; }
    public DbSet<ProformaInvoiceApproval> ProformaInvoiceApprovals { get; set; }

    #endregion

    #region Invoice

    public DbSet<Invoice> Invoices { get; set; }
    public DbSet<InvoiceAmount> InvoiceAmounts { get; set; }

    #endregion

    #region Item Stock Requisitions

    public DbSet<ItemInventoryTransaction> ItemInventoryTransactions { get; set; }
    public DbSet<ItemStockRequisition> ItemStockRequisitions { get; set; }
    public DbSet<ItemStockRequisitionItem> ItemStockRequisitionItems { get; set; }
    public DbSet<IssueItemStockRequisition> IssueItemStockRequisitions { get; set; }

    #endregion

    #region Inventory Procurement

    public DbSet<InventoryPurchaseRequisition> InventoryPurchaseRequisitions { get; set; }
    public DbSet<InventoryPurchaseRequisitionItem> InventoryPurchaseRequisitionItems { get; set; }

    public DbSet<SourceInventoryRequisition> SourceInventoryRequisitions { get; set; }

    public DbSet<MarketRequisition> MarketRequisitions { get; set; }

    public DbSet<VendorQuotation> VendorQuotations { get; set; }

    public DbSet<VendorQuotationItem> VendorQuotationItems { get; set; }

    public DbSet<MarketRequisitionVendor> MarketRequisitionVendors { get; set; }

    public DbSet<Memo> Memos { get; set; }

    public DbSet<MemoItem> MemoItems { get; set; }

    #endregion

    #region Damaged Stocks
    public DbSet<DamagedStock> DamagedStocks { get; set; }

    #endregion

    #region Recoverable Items Report

    public DbSet<RecoverableItemReport> RecoverableItemReports { get; set; }

    #endregion

    #region Stock Entries

    public DbSet<StockEntry> StockEntries { get; set; }
    public DbSet<StockAdjustment> StockAdjustments { get; set; }
    public DbSet<MaterialDisposal> MaterialDisposals { get; set; }
    public DbSet<StockAdjustmentLine> StockAdjustmentLines { get; set; }
    public DbSet<StockAdjustmentApproval> StockAdjustmentApprovals { get; set; }
    public DbSet<StockDiscrepancy> StockDiscrepancies { get; set; }
    public DbSet<StockRequisitionIssue> StockRequisitionIssues { get; set; }
    public DbSet<StockRequisitionIssueApproval> StockRequisitionIssueApprovals { get; set; }
    public DbSet<StockRequisitionMaterialChoice> StockRequisitionMaterialChoices { get; set; }
    public DbSet<StockDiscrepancyApproval> StockDiscrepancyApprovals { get; set; }
    public DbSet<InventoryLedger> InventoryLedgers { get; set; }
    #endregion

    #region Job Requests

    public DbSet<JobRequest> JobRequests { get; set; }
    public DbSet<JobRequestApproval> JobRequestApprovals { get; set; }
    public DbSet<JobExecution> JobExecutions { get; set; }
    public DbSet<JobActivity> JobActivities { get; set; }
    public DbSet<ConsumedItem> ConsumedItems { get; set; }
    public DbSet<JobOrder> JobOrders { get; set; }
    public DbSet<JobOrderServiceProvider> JobOrderServiceProviders { get; set; }
    public DbSet<JobOrderExecution> JobOrderExecutions { get; set; }
    public DbSet<ServiceQuotation> ServiceQuotations { get; set; }
    public DbSet<QuotationItem> QuotationItems { get; set; }
    public DbSet<ServiceProformaInvoice> ServiceProformaInvoices { get; set; }
    public DbSet<ServiceProformaInvoiceItem> ServiceProformaInvoiceItems { get; set; }
    public DbSet<ServiceMemo> ServiceMemos { get; set; }
    public DbSet<ServiceMemoApproval> ServiceMemoApprovals { get; set; }

    #endregion

    #region IT Support Tickets

    public DbSet<Ticket> Tickets { get; set; }
    public DbSet<TicketActivity> TicketActivities { get; set; }

    #endregion

    #region Item Transaction Logs

    public DbSet<ItemTransactionLog> ItemTransactionLogs { get; set; }

    #endregion

    #region Reagent

    public DbSet<Reagent> Reagents => Set<Reagent>();

    #endregion

    #region Threshold

    public DbSet<Threshold> Threshold => Set<Threshold>();

    #endregion

    #region QcWorksheets

    // Rebuilt QC module (additive). Coexists with, and does not touch, the live
    // Material/Product/Packaging QC tables. Mapped by
    // INFRASTRUCTURE/EntityConfigurations/QcWorksheets/.
    public DbSet<DOMAIN.Entities.QcWorksheets.QcApproval> QcApprovals { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.StandardTestProcedure> QcStandardTestProcedures { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.StpStep> QcStpSteps { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.WorksheetTemplate> QcWorksheetTemplates { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.WorksheetSection> QcWorksheetSections { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.WorksheetField> QcWorksheetFields { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.WorksheetFieldRevision> QcWorksheetFieldRevisions { get; set; }

    // Milestone 2. QcSamplingPointGroups is shared master data: Milestone 6's
    // MonitoringProgram references this same table rather than duplicating the concept.
    public DbSet<DOMAIN.Entities.QcWorksheets.SamplingPointGroup> QcSamplingPointGroups { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.Specification> QcSpecifications { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.SpecificationWorksheetLink> QcSpecificationWorksheetLinks { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.SpecificationCharacteristic> QcSpecificationCharacteristics { get; set; }

    /// <summary>Build brief 08 — import proposals awaiting review into a Draft Specification.</summary>
    public DbSet<DOMAIN.Entities.QcWorksheets.SpecificationProposalSet> QcSpecificationProposalSets { get; set; }

    // Milestone 3 — the execution layer. A round (TestRequest) covers many Subjects, each
    // carrying one WorksheetInstance per worksheet link on the round's pinned Specification.
    public DbSet<DOMAIN.Entities.QcWorksheets.TestRequest> QcTestRequests { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.TestRequestSubject> QcTestRequestSubjects { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.WorksheetInstance> QcWorksheetInstances { get; set; }
    public DbSet<DOMAIN.Entities.QcWorksheets.WorksheetFieldValue> QcWorksheetFieldValues { get; set; }

    /// <summary>
    /// A plain audit log, deliberately not an approval table: reassigning a worksheet is an
    /// administrative action rather than an electronic signature.
    /// </summary>
    public DbSet<DOMAIN.Entities.QcWorksheets.WorksheetInstanceReassignment> QcWorksheetInstanceReassignments { get; set; }

    /// <summary>
    /// Every correction cycle a worksheet went through. A log rather than a summary, for the
    /// same reason reassignments are: keeping only the latest return would discard the earlier
    /// ones, and the history is the record.
    /// </summary>
    public DbSet<DOMAIN.Entities.QcWorksheets.WorksheetInstanceCorrectionReturn> QcWorksheetInstanceCorrectionReturns { get; set; }

    /// <summary>
    /// Milestone 4 — the formal OOS/OOT workflow, one case per failing FieldKey.
    /// <para>
    /// Coexists with, and does not modify, the live <c>OosInvestigations</c> table. The one
    /// place the rebuilt QC module writes to a pre-existing live entity is this workflow's
    /// disposition, which updates <c>MaterialBatch.Status</c> and
    /// <c>BatchManufacturingRecord.Status</c> — an application-level status update through the
    /// existing columns, with no schema change to either table.
    /// </para>
    /// </summary>
    public DbSet<DOMAIN.Entities.QcWorksheets.OosCase> QcOosCases { get; set; }

    /// <summary>
    /// Milestone 5 — certificates. Two new tables, <c>QcCoas</c> and <c>QcCoaRows</c>.
    /// <para>
    /// Entirely additive and entirely separate from the live certificate path: nothing here reads
    /// or writes <c>CommercialCertificates</c>, <c>CommercialCoaItems</c> or
    /// <c>RoutineCertificates</c>, which keep running unchanged. The name <c>Coa</c> is the
    /// rebuilt module's own entity and is not a rename of any of them.
    /// </para>
    /// <para>
    /// Every value a certificate prints is stored on these two tables, snapshotted at generation
    /// time. Nothing joins forward to the Specification or the WorksheetInstances to render an
    /// issued document.
    /// </para>
    /// </summary>
    public DbSet<DOMAIN.Entities.QcWorksheets.Coa> Coas { get; set; }

    public DbSet<DOMAIN.Entities.QcWorksheets.CoaRow> CoaRows { get; set; }

    /// <summary>
    /// Milestone 6 — scheduled routine testing. <c>QcSamplingPoints</c> turns what the old system
    /// only ever held as a loose string into master data, and <c>QcMonitoringPrograms</c> is the
    /// per-point schedule the daily due-date scan reads.
    /// <para>
    /// Entirely additive. Nothing here reads or writes <c>RoutineDefinitions</c>,
    /// <c>RoutineExecutions</c>, <c>RoutineSamples</c> or <c>RoutineTracks</c> — the shelved
    /// routine implementation's tables stay untouched, exactly like every other do-not-touch
    /// boundary in this module.
    /// </para>
    /// </summary>
    public DbSet<DOMAIN.Entities.QcWorksheets.SamplingPoint> QcSamplingPoints { get; set; }

    public DbSet<DOMAIN.Entities.QcWorksheets.MonitoringProgram> QcMonitoringPrograms { get; set; }

    /// <summary>
    /// Milestone 6 — water validity windows and the uses booked against them.
    /// <para>
    /// New tables, and deliberately not a reuse of any existing water-adjacent table: nothing here
    /// touches the live water stock path this module coexists with.
    /// </para>
    /// </summary>
    public DbSet<DOMAIN.Entities.QcWorksheets.WaterQualityPeriod> QcWaterQualityPeriods { get; set; }

    public DbSet<DOMAIN.Entities.QcWorksheets.WaterUseRecord> QcWaterUseRecords { get; set; }

    /// <summary>
    /// Build brief 11 — provider selection and key management for the AI fallback extractor
    /// (build brief 10). Two rows max in <see cref="AiExtractionSettings"/> (one per
    /// <see cref="DOMAIN.Entities.QcWorksheets.AiExtractionProvider"/> value) plus a singleton
    /// active-provider row; additive only.
    /// </summary>
    public DbSet<DOMAIN.Entities.QcWorksheets.AiExtractionSettings> QcAiExtractionSettings { get; set; }

    public DbSet<DOMAIN.Entities.QcWorksheets.AiExtractionActiveProvider> QcAiExtractionActiveProvider { get; set; }

    #endregion

    // #region TenantFilter
    // private void ApplyTenantQueryFilter<TEntity>(ModelBuilder modelBuilder) where TEntity : class, IBaseEntity, IOrganizationType
    // {
    //     modelBuilder.Entity<TEntity>().HasQueryFilter(entity => entity.OrganizationName == tenantProvider.Tenant && !entity.DeletedAt.HasValue);
    // }
    // #endregion

    #region SoftDeleteFilter
    private static void ApplyDeletedAtFilter<TEntity>(ModelBuilder modelBuilder)
        where TEntity : class, IBaseEntity
    {
        modelBuilder.Entity<TEntity>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
    }
    #endregion


    /// <summary>
    /// When true, <see cref="SaveChanges()"/> refuses to persist a price without the
    /// unit it was quoted in. Set once at startup from the
    /// <c>Procurement:EnforcePriceUoM</c> setting, which defaults to on; it exists only as an
    /// emergency switch if a legacy path trips it in production.
    /// </summary>
    public static bool EnforcePriceUoM { get; set; } = true;

    public override int SaveChanges()
    {
        if (ReportAsOfUtc.HasValue) throw new InvalidOperationException("Historical reporting is read-only.");
        FormulaChangeGuard.Validate(ChangeTracker);
        ValidateFormulaRepairHistory();
        ValidateTemplateRepairHistory();
        ValidateTestCorrectionHistory();
        ValidateIssuedMaterialRepairAudit();
        ValidateProductionUnstartAudit();
        ValidateMaterialDensityMeasurements();
        ValidateUnstartLeftoversAudit();
        ValidateUnstartReservationRepairAudit();
        ValidateReservationRepairAudit();
        ValidateWhitePlaceboStock();
        SaveEntity();
        RecordProductionStepPeople();
        NormaliseDatesToUtc();
        ValidatePriceUoM();
        return SaveWithFinanceDailyFacts();
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        if (ReportAsOfUtc.HasValue) throw new InvalidOperationException("Historical reporting is read-only.");
        FormulaChangeGuard.Validate(ChangeTracker);
        ValidateFormulaRepairHistory();
        ValidateTemplateRepairHistory();
        ValidateTestCorrectionHistory();
        ValidateIssuedMaterialRepairAudit();
        ValidateProductionUnstartAudit();
        ValidateMaterialDensityMeasurements();
        ValidateUnstartLeftoversAudit();
        ValidateUnstartReservationRepairAudit();
        ValidateReservationRepairAudit();
        ValidateWhitePlaceboStock();
        SaveEntity();
        RecordProductionStepPeople();
        NormaliseDatesToUtc();
        ValidatePriceUoM();
        return await SaveWithFinanceDailyFactsAsync(cancellationToken);
    }

    /// <summary>
    /// A stored price is uninterpretable without its PriceUoM: a quantity in grams
    /// against a price per kilogram is wrong by a factor of 1000. Enforcing it here,
    /// over a change tracker that is already being walked, makes the bad state
    /// unreachable from any repository, mapper, or future feature rather than relying
    /// on each write path to remember.
    /// </summary>
    private void ValidatePriceUoM()
    {
        if (!EnforcePriceUoM)
            return;

        foreach (
            var entry in ChangeTracker
                .Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified)
        )
        {
            string entityName;
            decimal price;
            string priceUoM;

            switch (entry.Entity)
            {
                case PurchaseOrderItem item:
                    (entityName, price, priceUoM) = (
                        nameof(PurchaseOrderItem),
                        item.Price,
                        item.PriceUoM
                    );
                    break;
                case ShipmentInvoiceItem item:
                    (entityName, price, priceUoM) = (
                        nameof(ShipmentInvoiceItem),
                        item.Price,
                        item.PriceUoM
                    );
                    break;
                case SupplierQuotationItem item:
                    (entityName, price, priceUoM) = (
                        nameof(SupplierQuotationItem),
                        item.QuotedPrice ?? 0m,
                        item.PriceUoM
                    );
                    break;
                default:
                    continue;
            }

            // Only a write of the price or its unit is judged. A status change on a legacy line
            // saved before units were required must not fail an unrelated action (an award marks
            // every competing quote as not used).
            var pricePropertyName = entry.Entity is SupplierQuotationItem
                ? nameof(SupplierQuotationItem.QuotedPrice)
                : nameof(PurchaseOrderItem.Price);
            var writesPrice = entry.State == EntityState.Added
                || entry.Property(pricePropertyName).IsModified
                || entry.Property(nameof(PurchaseOrderItem.PriceUoM)).IsModified;

            if (writesPrice && price > 0 && string.IsNullOrWhiteSpace(priceUoM))
            {
                throw new InvalidOperationException(
                    $"{entityName} was saved with a price of {price} but no PriceUoM. "
                        + "A price must always carry the unit it was quoted in."
                );
            }
        }
    }

    private void SaveEntity()
    {
        var entries = ChangeTracker
            .Entries()
            .Where(e =>
                e
                    is {
                        Entity: BaseEntity,
                        State: EntityState.Added or EntityState.Modified or EntityState.Deleted
                    }
            );

        foreach (var entry in entries)
        {
            var entity = (BaseEntity)entry.Entity;

            switch (entry.State)
            {
                case EntityState.Added:
                    entity.CreatedAt = DateTime.UtcNow;
                    entity.CreatedById = entity is EmployeeCompensation { DefaultsSetBy: Guid setter }
                        ? setter : currentUserService.UserId;
                    if (entity is DOMAIN.Entities.Forms.Response correction)
                    {
                        var returned = TestCorrectionReturns.Local.SingleOrDefault(h => h.CorrectionResponseId == correction.Id);
                        var original = returned == null ? null : Responses.Local.SingleOrDefault(a => a.Id == returned.SourceResponseId);
                        if (original != null) correction.CreatedById = original.CreatedById;
                    }
                    if (entity is DOMAIN.Entities.Forms.FormResponse copied)
                    {
                        var returned = TestCorrectionReturns.Local.SingleOrDefault(h => h.CorrectionResponseId == copied.ResponseId);
                        var original = returned == null ? null : FormResponses.Local.Where(a =>
                            a.ResponseId == returned.SourceResponseId && a.FormFieldId == copied.FormFieldId).OrderByDescending(a => a.CreatedAt).FirstOrDefault();
                        if (original != null) { copied.CreatedById = original.CreatedById; copied.CreatedAt = original.CreatedAt; }
                    }
                    break;

                case EntityState.Modified:
                    entity.UpdatedAt = DateTime.UtcNow;
                    entity.LastUpdatedById = currentUserService.UserId;
                    break;

                case EntityState.Deleted:
                    entry.State = EntityState.Modified;
                    entity.DeletedAt = DateTime.UtcNow;
                    entity.LastDeletedById = currentUserService.UserId;
                    break;
            }
        }
    }

    private bool productsOfAllDepartments;

    /// <summary>
    /// Customer pricing agreements, quotations and the production orders made from them, and finished goods
    /// receipts, cover every product, whatever the department of the person handling them. Inside the returned scope a production user's
    /// queries are not limited to their own department's products. Dispose it to restore the limit.
    /// </summary>
    public IDisposable SeeProductsOfAllDepartments()
    {
        var previous = productsOfAllDepartments;
        productsOfAllDepartments = true;
        return new ProductScope(() => productsOfAllDepartments = previous);
    }

    private sealed class ProductScope(Action restore) : IDisposable
    {
        private Action restore = restore;
        public void Dispose()
        {
            restore?.Invoke();
            restore = null;
        }
    }

    /// <summary>The signed-in user's department, for views limited to it.</summary>
    public Guid? CurrentDepartmentId => currentUserService.DepartmentId;

    public bool ShouldNotFilterProducts =>
        productsOfAllDepartments
        || currentUserService.DepartmentType == nameof(DepartmentType.NonProduction)
        || currentUserService.DepartmentType == nameof(DepartmentType.RnD);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Apply configurations from the assembly
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Call base method
        base.OnModelCreating(modelBuilder);

        var swaps = modelBuilder.Entity<SwapRequest>();
        swaps.OwnsMany(swap => swap.FirstSwapShelfMaterialBatches)
            .HasOne(line => line.WarehouseLocationShelf).WithMany()
            .HasForeignKey(line => line.WarehouseLocationShelfId).OnDelete(DeleteBehavior.SetNull);
        swaps.OwnsMany(swap => swap.SecondSwapShelfMaterialBatches)
            .HasOne(line => line.WarehouseLocationShelf).WithMany()
            .HasForeignKey(line => line.WarehouseLocationShelfId).OnDelete(DeleteBehavior.SetNull);

        ConfigureInventoryConcurrency(modelBuilder);
        modelBuilder.Entity<MaterialDisposal>(disposal =>
        {
            disposal.HasIndex(row => new { row.Kind, row.DepartmentId, row.Status });
            disposal.HasIndex(row => row.ShelfMaterialBatchId).IsUnique().HasFilter("\"Status\" IN (0, 1)");
            disposal.HasOne(row => row.ShelfMaterialBatch).WithMany().HasForeignKey(row => row.ShelfMaterialBatchId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        ConfigureWhitePlacebo(modelBuilder);
        ConfigureApprovedVendorLists(modelBuilder);
        modelBuilder.Entity<StockAdjustment>().HasOne(adjustment => adjustment.Department).WithMany()
            .HasForeignKey(adjustment => adjustment.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        ConfigureStpRevisions(modelBuilder);
        ConfigureCostingPriceLists(modelBuilder);
        ConfigureLandedCosts(modelBuilder);
        ConfigureCreditNotes(modelBuilder);
        ConfigureFinanceLedger(modelBuilder);
        ConfigureFinanceDaily(modelBuilder);
        ConfigureFinanceTax(modelBuilder);
        ConfigureEhs(modelBuilder);
        ConfigureFinishedGoodsExceptions(modelBuilder);
        ConfigureCommercialTransactions(modelBuilder);
        ConfigureShipping(modelBuilder);
        ConfigureFinishedGoodsControls(modelBuilder);
        ConfigureDocumentReviews(modelBuilder);
        modelBuilder.Entity<DOMAIN.Entities.Forms.PendingCertificateChange>(change =>
        {
            change.ToTable("PendingCertificateChanges");
            change.HasIndex(item => new { item.ResponseId, item.Version }).IsUnique();
            change.HasOne<Response>().WithMany().HasForeignKey(item => item.ResponseId).OnDelete(DeleteBehavior.Restrict);
        });
        ConfigureIssuedMaterialRepair(modelBuilder);
        modelBuilder.Entity<IssuedBmrChange>().HasOne(change => change.BatchManufacturingRecord).WithMany()
            .HasForeignKey(change => change.BatchManufacturingRecordId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<IssuedBmrChange>().HasIndex(change => new { change.BatchManufacturingRecordId, change.OccurredAt });
        modelBuilder.Entity<IssuedBmrRevision>().HasOne(revision => revision.BatchManufacturingRecord).WithMany()
            .HasForeignKey(revision => revision.BatchManufacturingRecordId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<IssuedBmrRevision>().HasIndex(revision => new { revision.BatchManufacturingRecordId, revision.Status });
        modelBuilder.Entity<MigrationRetestDateChange>().HasOne(change => change.MaterialBatch)
            .WithMany().HasForeignKey(change => change.MaterialBatchId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MigrationRetestDateChange>().HasIndex(change => new { change.MaterialBatchId, change.OccurredAt });
        ConfigureEmployeeOnboarding(modelBuilder);

        ConfigureTableMappings(modelBuilder);
        ConfigureAutoIncludes(modelBuilder);
        ConfigureQueryFilters(modelBuilder);
        ConfigureProductionUnstart(modelBuilder);
        ConfigureMaterialDensity(modelBuilder);
        ConfigureUnstartLeftovers(modelBuilder);
        ConfigureUnstartReservationRepair(modelBuilder);
        ConfigureReservationRepair(modelBuilder);
        modelBuilder.Entity<ProductionActivity>().HasQueryFilter(item => item.DeletedAt == null);
        modelBuilder.Entity<ProductionActivityStep>().HasQueryFilter(item => item.DeletedAt == null && item.ProductionActivity.DeletedAt == null && item.Operation.DeletedAt == null);
        ConfigureProductionMaterials(modelBuilder);
        ConfigureBatchRelease(modelBuilder);
        ConfigureRelationships(modelBuilder);
        ConfigureConstraints(modelBuilder);
    }

    private void ConfigureTableMappings(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().ToTable("users");
        modelBuilder.Entity<Role>().ToTable("roles");
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("userroles");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("userclaims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("userlogins");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("roleclaims");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("usertokens");
    }

    private void ConfigureAutoIncludes(ModelBuilder modelBuilder)
    {
        #region User Entities
        modelBuilder.Entity<User>().Navigation(p => p.Department).AutoInclude();
        #endregion

        #region Department Entities
        modelBuilder.Entity<Department>().Navigation(p => p.Warehouses).AutoInclude();
        // modelBuilder.Entity<DepartmentWarehouse>().Navigation(p => p.Warehouse).AutoInclude();
        #endregion

        #region Warehouse Entities
        modelBuilder.Entity<Warehouse>().Navigation(p => p.Locations).AutoInclude();
        modelBuilder.Entity<WarehouseLocation>().Navigation(p => p.Racks).AutoInclude();
        modelBuilder.Entity<WarehouseLocationRack>().Navigation(p => p.Shelves).AutoInclude();
        modelBuilder
            .Entity<MaterialItemDistribution>()
            .Navigation(p => p.ShipmentInvoiceItem)
            .AutoInclude();

        #endregion

        #region Material Entities
        modelBuilder.Entity<Material>().Navigation(p => p.Batches).AutoInclude();
        modelBuilder.Entity<MaterialBatch>().Navigation(p => p.Events).AutoInclude();
        modelBuilder.Entity<MaterialBatchEvent>().HasOne(row => row.MaterialBatchReservedQuantity).WithMany()
            .HasForeignKey(row => row.MaterialBatchReservedQuantityId).OnDelete(DeleteBehavior.ClientNoAction);
        modelBuilder.Entity<MaterialBatchEvent>().HasOne(row => row.ProductionScheduleProduct).WithMany()
            .HasForeignKey(row => row.ProductionScheduleProductId).OnDelete(DeleteBehavior.ClientNoAction);
        modelBuilder.Entity<MaterialBatch>().Navigation(p => p.ReservedQuantities).AutoInclude();
        modelBuilder.Entity<ManufacturerMaterial>().Navigation(p => p.Material).AutoInclude();
        #endregion

        #region Product Entities
        modelBuilder.Entity<Product>().Navigation(p => p.Category).AutoInclude();
        modelBuilder.Entity<Product>().Navigation(p => p.BaseUoM).AutoInclude();
        modelBuilder.Entity<Product>().Navigation(p => p.Equipment).AutoInclude();
        modelBuilder.Entity<Product>().Navigation(p => p.Department).AutoInclude();
        modelBuilder.Entity<Product>().Navigation(p => p.Prices).AutoInclude();
        modelBuilder.Entity<Product>().OwnsMany(p => p.Prices, price =>
            price.HasOne<Currency>().WithMany().HasForeignKey(item => item.CurrencyId)
                .OnDelete(DeleteBehavior.Restrict));
        modelBuilder.Entity<FinishedProduct>().Navigation(fp => fp.UoM).AutoInclude();
        modelBuilder.Entity<ProductPackage>().Navigation(pp => pp.Material).AutoInclude();
        modelBuilder.Entity<ProductPackage>().Navigation(pp => pp.Substitutes).AutoInclude();
        modelBuilder.Entity<ProductPackageSubstitute>().Navigation(pps => pps.SubstituteMaterial).AutoInclude();
        modelBuilder
            .Entity<ProductBillOfMaterial>()
            .Navigation(pbm => pbm.BillOfMaterial)
            .AutoInclude();
        #endregion

        #region Bill of Material Entities
        modelBuilder.Entity<BillOfMaterial>().Navigation(bom => bom.Items).AutoInclude();
        modelBuilder.Entity<BillOfMaterial>().Navigation(bom => bom.Product).AutoInclude();
        modelBuilder.Entity<BillOfMaterialItem>().Navigation(bomi => bomi.Material).AutoInclude();
        modelBuilder.Entity<BillOfMaterialItem>().Property(bomi => bomi.UseDensityConversion).HasDefaultValue(false);
        modelBuilder.Entity<BillOfMaterialItem>().Navigation(bomi => bomi.Substitutes).AutoInclude();
        modelBuilder.Entity<BillOfMaterialItemSubstitute>().Navigation(bomis => bomis.SubstituteMaterial).AutoInclude();
        modelBuilder.Entity<BillOfMaterialItemSubstitute>().Navigation(bomis => bomis.BaseUoM).AutoInclude();
        modelBuilder
            .Entity<BillOfMaterialItem>()
            .Navigation(bomi => bomi.MaterialType)
            .AutoInclude();
        modelBuilder.Entity<BillOfMaterialItem>().Navigation(bomi => bomi.BaseUoM).AutoInclude();
        #endregion

        #region Route Entities
        modelBuilder.Entity<Route>().Navigation(r => r.Operation).AutoInclude();
        modelBuilder.Entity<RouteResponsibleUser>().Navigation(r => r.User).AutoInclude();
        modelBuilder.Entity<RouteResponsibleRole>().Navigation(r => r.Role).AutoInclude();
        modelBuilder.Entity<RouteWorkCenter>().Navigation(r => r.WorkCenter).AutoInclude();
        modelBuilder.Entity<RouteResource>().Navigation(rr => rr.Resource).AutoInclude();
        #endregion

        #region Approval Entities
        modelBuilder.Entity<Approval>().Navigation(r => r.ApprovalStages).AutoInclude();
        modelBuilder.Entity<ApprovalStage>().Navigation(r => r.User).AutoInclude();
        modelBuilder.Entity<ApprovalStage>().Navigation(r => r.Role).AutoInclude();
        #endregion

        #region Requsition Entities
        modelBuilder.Entity<Requisition>().Navigation(r => r.CreatedBy).AutoInclude();
        modelBuilder.Entity<SourceRequisition>().Navigation(r => r.CreatedBy).AutoInclude();
        modelBuilder.Entity<RequisitionItem>().Navigation(r => r.UoM).AutoInclude();
        modelBuilder.Entity<SourceRequisitionItem>().Navigation(r => r.UoM).AutoInclude();
        #endregion

        #region Purchase Order Entites

        modelBuilder.Entity<PurchaseOrder>().Navigation(p => p.Supplier).AutoInclude();
        modelBuilder.Entity<PurchaseOrder>().Navigation(p => p.Items).AutoInclude();
        modelBuilder.Entity<PurchaseOrder>().Navigation(p => p.RevisedPurchaseOrders).AutoInclude();
        modelBuilder.Entity<PurchaseOrderItem>().Navigation(p => p.Material).AutoInclude();
        modelBuilder.Entity<PurchaseOrderItem>().Navigation(p => p.UoM).AutoInclude();
        modelBuilder.Entity<PurchaseOrderItem>().Navigation(p => p.Currency).AutoInclude();

        modelBuilder.Entity<RevisedPurchaseOrder>().Navigation(p => p.Material).AutoInclude();
        modelBuilder.Entity<RevisedPurchaseOrder>().Navigation(p => p.UoM).AutoInclude();
        modelBuilder.Entity<RevisedPurchaseOrder>().Navigation(p => p.Currency).AutoInclude();
        modelBuilder.Entity<RevisedPurchaseOrder>().Navigation(p => p.MaterialBefore).AutoInclude();
        modelBuilder.Entity<RevisedPurchaseOrder>().Navigation(p => p.UomBefore).AutoInclude();
        modelBuilder.Entity<RevisedPurchaseOrder>().Navigation(p => p.CurrencyBefore).AutoInclude();

        modelBuilder.Entity<RevisedPurchaseOrderItem>().Navigation(p => p.Material).AutoInclude();
        modelBuilder.Entity<RevisedPurchaseOrderItem>().Navigation(p => p.UoM).AutoInclude();
        modelBuilder.Entity<RevisedPurchaseOrderItem>().Navigation(p => p.Currency).AutoInclude();

        modelBuilder.Entity<PurchaseOrderInvoice>().Navigation(p => p.BatchItems).AutoInclude();
        modelBuilder.Entity<PurchaseOrderInvoice>().Navigation(p => p.Charges).AutoInclude();
        modelBuilder.Entity<BatchItem>().Navigation(b => b.Manufacturer).AutoInclude();
        modelBuilder.Entity<PurchaseOrderCharge>().Navigation(b => b.Currency).AutoInclude();

        modelBuilder.Entity<BillingSheet>().Navigation(b => b.Supplier).AutoInclude();
        modelBuilder.Entity<ShipmentInvoice>().Navigation(b => b.Supplier).AutoInclude();

        #endregion

        #region Material Entities

        modelBuilder.Entity<MaterialBatch>().Navigation(p => p.UoM).AutoInclude();
        modelBuilder.Entity<MaterialBatch>().Navigation(p => p.ShelfMaterialBatches).AutoInclude();
        modelBuilder.Entity<MaterialRetestRequest>()
            .HasIndex(item => item.SourceKey).IsUnique();
        modelBuilder.Entity<MaterialRetestRequest>()
            .HasOne(item => item.MaterialBatch).WithMany()
            .HasForeignKey(item => item.MaterialBatchId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MaterialRetestRequest>()
            .HasIndex(item => item.TestRequestId).IsUnique();
        modelBuilder.Entity<MaterialRetestRequest>()
            .HasIndex(item => item.CoaId).IsUnique();
        modelBuilder.Entity<MaterialRetestRequest>()
            .HasOne(item => item.TestRequest).WithMany()
            .HasForeignKey(item => item.TestRequestId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MaterialRetestRequest>()
            .HasOne(item => item.Coa).WithMany()
            .HasForeignKey(item => item.CoaId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder
            .Entity<DistributedRequisitionMaterial>()
            .Navigation(p => p.DistributedRequisitionItems)
            .AutoInclude();
        modelBuilder.Entity<DistributedRequisitionItem>().Navigation(p => p.UoM).AutoInclude();
        modelBuilder
            .Entity<DistributedRequisitionItem>()
            .Navigation(p => p.RequisitionItem)
            .AutoInclude();
        modelBuilder
            .Entity<DistributedRequisitionItem>()
            .Navigation(p => p.Warehouse)
            .AutoInclude();

        #endregion

        #region Supplier Entities

        modelBuilder.Entity<Supplier>().Navigation(p => p.Country).AutoInclude();
        modelBuilder.Entity<Supplier>().Navigation(p => p.Currency).AutoInclude();
        modelBuilder.Entity<SupplierManufacturer>().Navigation(p => p.UoM).AutoInclude();

        #endregion

        #region Form Entities

        //modelBuilder.Entity<Form>().Navigation(p => p.Sections).AutoInclude();
        //modelBuilder.Entity<FormSection>().Navigation(p => p.Fields).AutoInclude();
        //modelBuilder.Entity<FormField>().Navigation(p => p.Question).AutoInclude();

        modelBuilder.Entity<Question>().Navigation(p => p.Options).AutoInclude();
        modelBuilder.Entity<ResponseReworkTask>()
            .HasIndex(item => item.SourceResponseId).IsUnique();
        modelBuilder.Entity<ResponseReworkTask>()
            .HasIndex(item => item.NewResponseId).IsUnique();
        modelBuilder.Entity<ResponseReworkTask>()
            .HasOne(item => item.SourceResponse).WithMany()
            .HasForeignKey(item => item.SourceResponseId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ResponseReworkTask>()
            .HasOne(item => item.RootResponse).WithMany()
            .HasForeignKey(item => item.RootResponseId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ResponseReworkTask>()
            .HasOne(item => item.NewResponse).WithMany()
            .HasForeignKey(item => item.NewResponseId).OnDelete(DeleteBehavior.Restrict);

        #endregion

        #region Production Schedule Entities

        modelBuilder
            .Entity<ProductionScheduleProduct>()
            .Navigation(p => p.MarketType)
            .AutoInclude();

        #endregion

        #region Production Activity

        modelBuilder
            .Entity<ProductionActivityStepResource>()
            .Navigation(p => p.Resource)
            .AutoInclude();
        modelBuilder.Entity<ProductionActivityStepUser>().Navigation(p => p.User).AutoInclude();
        modelBuilder
            .Entity<ProductionActivityStepWorkCenter>()
            .Navigation(p => p.WorkCenter)
            .AutoInclude();
        modelBuilder.Entity<ProductionActivityLog>().Navigation(p => p.User).AutoInclude();

        #endregion

        #region Equipment

        modelBuilder.Entity<Equipment>().Navigation(p => p.Department).AutoInclude();
        modelBuilder.Entity<Equipment>().Navigation(p => p.UoM).AutoInclude();

        #endregion

        #region ShipmentInvoice

        modelBuilder.Entity<ShipmentInvoiceItem>().Navigation(p => p.Manufacturer).AutoInclude();
        modelBuilder.Entity<ShipmentInvoiceItem>().Navigation(p => p.Material).AutoInclude();
        modelBuilder.Entity<ShipmentInvoiceItem>().Navigation(p => p.UoM).AutoInclude();

        #endregion

        #region Designation

        modelBuilder.Entity<Designation>().Navigation(p => p.Departments).AutoInclude();

        #endregion

        #region Item Grns

        modelBuilder.Entity<ItemGrn>().Navigation(p => p.Item).AutoInclude();
        modelBuilder.Entity<ItemGrn>().Navigation(p => p.Supplier).AutoInclude();

        #endregion
    }

    private void ConfigureQueryFilters(ModelBuilder modelBuilder)
    {
        #region Auth Filters

        modelBuilder.Entity<User>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<PasswordReset>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.User.DeletedAt.HasValue
            );

        #endregion

        #region Alert Filters

        modelBuilder.Entity<Alert>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Product Filters

        modelBuilder
            .Entity<Product>()
            .HasQueryFilter(entity =>
                ShouldNotFilterProducts
                || (
                    !entity.DeletedAt.HasValue
                    && entity.DepartmentId == currentUserService.DepartmentId
                )
            );
        modelBuilder
            .Entity<ProductPackage>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && entity.Product != null
                && !entity.Product.DeletedAt.HasValue
            );
        modelBuilder.Entity<ProductCategory>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<FinishedProduct>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && entity.Product != null
                && !entity.Product.DeletedAt.HasValue
            );
        modelBuilder
            .Entity<ProductSpecification>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductPacking>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && entity.Product != null
                && !entity.Product.DeletedAt.HasValue
            );
        modelBuilder.Entity<ProductPacking>().Property(style => style.CurrentRevisionNumber)
            .HasDefaultValue(1).IsConcurrencyToken();
        modelBuilder.Entity<ProductPackingRevision>(revision =>
        {
            revision.HasIndex(item => new { item.ProductPackingId, item.RevisionNumber }).IsUnique();
            revision.HasIndex(item => item.ProductId);
            revision.Property(item => item.UnitRows).HasColumnType("jsonb").IsRequired();
            revision.Property(item => item.Reason).HasMaxLength(1000).IsRequired();
        });

        #endregion

        #region Material Filters

        modelBuilder.Entity<Material>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<MaterialBatch>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.Material.DeletedAt.HasValue
            ); // && entity.Status == BatchStatus.Available);
        modelBuilder
            .Entity<Sr>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.MaterialBatch.DeletedAt.HasValue
            ); // && entity.Status == BatchStatus.Available);
        modelBuilder
            .Entity<ShelfMaterialBatch>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.MaterialBatch.DeletedAt.HasValue
            ); // && entity.Status == BatchStatus.Available);
        modelBuilder
            .Entity<MaterialBatchEvent>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && !entity.Batch.DeletedAt.HasValue
                && !entity.User.DeletedAt.HasValue
            ); // && !entity.Batch.IsFrozen);
        modelBuilder
            .Entity<MassMaterialBatchMovement>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.Batch.DeletedAt.HasValue
            ); //  && !entity.Batch.IsFrozen);
        modelBuilder
            .Entity<MaterialCategory>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<MaterialType>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<MaterialBatchReservedQuantity>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && entity.ReleasedAt == null && !entity.MaterialBatch.DeletedAt.HasValue
            );
        // modelBuilder.Entity<FinishedProductBatchMovement>().HasQueryFilter(entity => !entity.Batch.DeletedAt.HasValue);
        // modelBuilder.Entity<FinishedProductBatchEvent>().HasQueryFilter(entity => !entity.Batch.DeletedAt.HasValue);
        // modelBuilder.Entity<MaterialReturnNote>().HasQueryFilter(entity => !entity.Product.DeletedAt.HasValue);
        // modelBuilder.Entity<MaterialReturnNoteFullReturn>()
        //     .HasQueryFilter(entity => !entity.DestinationWarehouse.DeletedAt.HasValue);
        modelBuilder
            .Entity<MaterialReturnNotePartialReturn>()
            .HasQueryFilter(entity => !entity.DestinationWarehouse.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductionExtraPacking>()
            .HasQueryFilter(entity => !entity.Material.DeletedAt.HasValue);
        modelBuilder
            .Entity<MaterialSpecification>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Requisition Filters

        modelBuilder
            .Entity<RequisitionApproval>()
            .HasQueryFilter(entity => entity.Requisition != null
                && entity.ContentRevision == entity.Requisition.ContentRevision);

        #endregion

        #region WorkOrder Filters

        modelBuilder.Entity<WorkOrder>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductionStep>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.WorkOrder.DeletedAt.HasValue
            );

        #endregion

        #region BoM Filters

        modelBuilder
            .Entity<BillOfMaterial>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && entity.Product != null
                && !entity.Product.DeletedAt.HasValue
            );
        modelBuilder
            .Entity<ProductBillOfMaterial>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.BillOfMaterial.DeletedAt.HasValue
            );
        modelBuilder
            .Entity<ProductBillOfMaterial>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && entity.Product != null
                && !entity.Product.DeletedAt.HasValue
            );
        modelBuilder.Entity<BillOfMaterialItem>().HasQueryFilter(entity => entity.Material != null);

        #endregion

        #region Route Filters

        modelBuilder.Entity<Route>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<RouteResponsibleUser>()
            .HasQueryFilter(entity =>
                !entity.Route.DeletedAt.HasValue && !entity.User.DeletedAt.HasValue
            );
        modelBuilder
            .Entity<RouteResponsibleRole>()
            .HasQueryFilter(entity =>
                !entity.Route.DeletedAt.HasValue && !entity.Role.DeletedAt.HasValue
            );
        modelBuilder
            .Entity<RouteWorkCenter>()
            .HasQueryFilter(entity =>
                !entity.Route.DeletedAt.HasValue && !entity.WorkCenter.DeletedAt.HasValue
            );
        modelBuilder
            .Entity<RouteResource>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.Resource.DeletedAt.HasValue
            );

        #endregion

        #region Configuration Filters

        modelBuilder.Entity<Configuration>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Miscellaneous Filters

        modelBuilder.Entity<Resource>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<UnitOfMeasure>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<Operation>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region MasterProductionSchedule Filters

        modelBuilder
            .Entity<MasterProductionSchedule>()
            .HasQueryFilter(mps => mps.Product != null && !mps.Product.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductionScheduleProduct>()
            .HasQueryFilter(mps => mps.Product != null && !mps.Product.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductionSchedule>()
            .HasQueryFilter(mps => !mps.DeletedAt.HasValue && mps.Products.Count != 0);
        modelBuilder
            .Entity<ProductionScheduleItem>()
            .HasQueryFilter(mps => !mps.ProductionSchedule.DeletedAt.HasValue);
        modelBuilder.Entity<PackingDeviation>(entity =>
        {
            entity.HasIndex(row => new { row.BatchId, row.RequestedAt });
            entity.HasOne(row => row.Batch).WithMany().HasForeignKey(row => row.BatchId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(row => row.Step).WithMany().HasForeignKey(row => row.StepId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<RawMaterialReconciliation>(entity =>
        {
            entity.Ignore(row => row.ChecksPassed);
            // Sent-back records are kept, so only one that still stands is allowed for a material on a step.
            entity.Property(row => row.Quantity).HasColumnType("numeric");
            entity.HasOne(row => row.Material).WithMany().HasForeignKey(row => row.MaterialId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(row => new { row.ProductionActivityStepId, row.MaterialId }).IsUnique().HasFilter("\"Status\" <> 2");
            entity.HasOne(row => row.ProductionActivityStep).WithMany().HasForeignKey(row => row.ProductionActivityStepId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(row => row.ReceivedBy).WithMany().HasForeignKey(row => row.ReceivedById).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(row => row.Supervisor).WithMany().HasForeignKey(row => row.SupervisorId).OnDelete(DeleteBehavior.Restrict);
        });

        // modelBuilder.Entity<FinalPacking>()
        //     .HasQueryFilter(mps => mps.Product != null && !mps.ProductionSchedule.DeletedAt.HasValue);
        modelBuilder
            .Entity<FinalPackingMaterial>()
            .HasQueryFilter(mps => mps.FinalPacking != null && !mps.Material.DeletedAt.HasValue);

        #endregion

        #region Requisition Filters

        modelBuilder.Entity<Requisition>().HasQueryFilter(r => !r.DeletedAt.HasValue);
        modelBuilder.Entity<SourceRequisition>().HasQueryFilter(r => !r.DeletedAt.HasValue);
        modelBuilder.Entity<RequisitionItem>().HasQueryFilter(r => r.DeletedAt == null && !r.Material.DeletedAt.HasValue);
        modelBuilder
            .Entity<SourceRequisitionItem>()
            .HasQueryFilter(r => !r.SourceRequisition.DeletedAt.HasValue);

        #endregion

        #region Approval Filters

        modelBuilder.Entity<Approval>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<ApprovalStage>().HasQueryFilter(a => !a.Approval.DeletedAt.HasValue);
        modelBuilder
            .Entity<LeaveRequestApproval>()
            .HasQueryFilter(a => !a.Approval.DeletedAt.HasValue);
        modelBuilder
            .Entity<OvertimeRequestApproval>()
            .HasQueryFilter(a => !a.Approval.DeletedAt.HasValue);

        #endregion

        #region Procurement Filters

        modelBuilder.Entity<Supplier>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<SupplierManufacturer>()
            .HasQueryFilter(a => !a.DeletedAt.HasValue && !a.Supplier.DeletedAt.HasValue);
        modelBuilder.Entity<SupplierCertification>()
            .HasQueryFilter(a => !a.DeletedAt.HasValue && !a.Supplier.DeletedAt.HasValue);
        modelBuilder.Entity<SupplierContact>()
            .HasQueryFilter(a => !a.DeletedAt.HasValue && !a.Supplier.DeletedAt.HasValue);
        modelBuilder.Entity<SupplierBankDetail>()
            .HasQueryFilter(a => !a.DeletedAt.HasValue && !a.Supplier.DeletedAt.HasValue);
        modelBuilder.Entity<SupplierPricingAgreement>()
            .HasQueryFilter(a => !a.DeletedAt.HasValue && !a.Supplier.DeletedAt.HasValue);
        modelBuilder.Entity<SupplierPerformanceRecord>()
            .HasQueryFilter(a => !a.DeletedAt.HasValue && !a.Supplier.DeletedAt.HasValue);
        modelBuilder.Entity<Manufacturer>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<ManufacturerMaterial>().HasQueryFilter(a => !a.DeletedAt.HasValue);

        #endregion

        #region Department Filters

        modelBuilder.Entity<Department>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<MaterialDepartment>()
            .HasQueryFilter(a => !a.Department.DeletedAt.HasValue);

        #endregion

        #region Warehouse Filters

        modelBuilder
            .Entity<Warehouse>()
            .HasQueryFilter(a =>
                ShouldNotFilterProducts
                || (a.DepartmentId == currentUserService.DepartmentId && !a.DeletedAt.HasValue)
            );

        modelBuilder
            .Entity<WarehouseLocation>()
            .HasQueryFilter(a =>
                ShouldNotFilterProducts
                || (
                    a.Warehouse != null
                    && a.Warehouse.DepartmentId == currentUserService.DepartmentId
                    && !a.DeletedAt.HasValue
                )
            );

        modelBuilder
            .Entity<WarehouseLocationRack>()
            .HasQueryFilter(a =>
                ShouldNotFilterProducts
                || (
                    a.WarehouseLocation != null
                    && a.WarehouseLocation.Warehouse != null
                    && a.WarehouseLocation.Warehouse.DepartmentId == currentUserService.DepartmentId
                    && !a.DeletedAt.HasValue
                )
            );

        modelBuilder
            .Entity<WarehouseLocationShelf>()
            .HasQueryFilter(a =>
                ShouldNotFilterProducts
                || (
                    a.WarehouseLocationRack != null
                    && a.WarehouseLocationRack.WarehouseLocation != null
                    && a.WarehouseLocationRack.WarehouseLocation.Warehouse != null
                    && a.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId
                        == currentUserService.DepartmentId
                    && !a.DeletedAt.HasValue
                )
            );

        modelBuilder
            .Entity<WarehouseArrivalLocation>()
            .HasQueryFilter(a =>
                ShouldNotFilterProducts
                || (
                    a.Warehouse != null
                    && a.Warehouse.DepartmentId == currentUserService.DepartmentId
                    && !a.DeletedAt.HasValue
                )
            );

        modelBuilder
            .Entity<MaterialItemDistribution>()
            .HasQueryFilter(a => a.ShipmentInvoiceItem != null);

        #endregion

        #region DistributedRequisitionMaterial Filters

        modelBuilder
            .Entity<DistributedRequisitionMaterial>()
            .HasQueryFilter(a =>
                ShouldNotFilterProducts
                || (
                    a.WarehouseArrivalLocation.Warehouse.DepartmentId
                        == currentUserService.DepartmentId
                    && !a.DeletedAt.HasValue
                )
            );

        modelBuilder
            .Entity<Checklist>()
            .HasQueryFilter(a => a.DistributedRequisitionMaterial != null);

        #endregion

        #region Attachment Filter

        modelBuilder.Entity<Attachment>().HasQueryFilter(a => !a.DeletedAt.HasValue);

        #endregion

        #region StpDocument

        modelBuilder.Entity<StpDocument>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<StpDocumentVersion>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<StpDocumentSignature>().HasQueryFilter(a => !a.DeletedAt.HasValue);

        modelBuilder
            .Entity<StpDocument>()
            .HasMany(d => d.Versions)
            .WithOne(v => v.StpDocument)
            .HasForeignKey(v => v.StpDocumentId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder
            .Entity<StpDocument>()
            .HasOne(d => d.CurrentDraftVersion)
            .WithMany()
            .HasForeignKey(d => d.CurrentDraftVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder
            .Entity<StpDocument>()
            .HasOne(d => d.EffectiveVersion)
            .WithMany()
            .HasForeignKey(d => d.EffectiveVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder
            .Entity<StpDocumentVersion>()
            .HasMany(v => v.Signatures)
            .WithOne(s => s.StpDocumentVersion)
            .HasForeignKey(s => s.StpDocumentVersionId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<StpDocument>().HasIndex(d => new { d.OwnerType, d.OwnerId }).IsUnique();
        modelBuilder.Entity<StpDocument>().Property(d => d.OwnerType).IsRequired().HasMaxLength(64);
        modelBuilder
            .Entity<StpDocumentVersion>()
            .HasIndex(version => new { version.StpDocumentId, version.VersionNumber })
            .IsUnique();
        modelBuilder.Entity<StpDocumentVersion>().Property(v => v.StorageKey).IsRequired().HasMaxLength(512);
        modelBuilder.Entity<StpDocumentVersion>().Property(v => v.FileName).IsRequired().HasMaxLength(255);
        modelBuilder.Entity<StpDocumentVersion>().Property(v => v.Sha256).IsRequired().HasMaxLength(64);
        modelBuilder.Entity<StpDocumentSignature>().Property(s => s.Meaning).IsRequired().HasMaxLength(500);
        modelBuilder.Entity<StpDocument>().ToTable(table =>
        {
            table.HasCheckConstraint(
                "CK_StpDocuments_OwnerType",
                "\"OwnerType\" IN ('MaterialStandardTestProcedure', 'ProductStandardTestProcedure')"
            );
            table.HasCheckConstraint("CK_StpDocuments_Status", "\"Status\" IN (0, 1, 2, 3)");
        });
        modelBuilder.Entity<StpDocumentVersion>().ToTable(table =>
        {
            table.HasCheckConstraint("CK_StpDocumentVersions_Source", "\"Source\" IN (0, 1, 2, 3)");
            table.HasCheckConstraint("CK_StpDocumentVersions_VersionNumber", "\"VersionNumber\" > 0");
            table.HasCheckConstraint("CK_StpDocumentVersions_Size", "\"Size\" > 0");
        });
        modelBuilder.Entity<StpDocumentSignature>().ToTable(table =>
            table.HasCheckConstraint("CK_StpDocumentSignatures_Action", "\"Action\" IN (0, 1, 2)"));

        #endregion

        #region Currency

        modelBuilder.Entity<Currency>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<ExchangeRate>().HasQueryFilter(a => !a.DeletedAt.HasValue);

        #endregion

        #region Payments

        modelBuilder.Entity<Payment>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<PaymentApproval>()
            .HasQueryFilter(a => !a.Payment.DeletedAt.HasValue);

        #endregion

        #region Purchase Order

        modelBuilder.Entity<PurchaseOrder>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<PurchaseOrderApproval>()
            .HasQueryFilter(a => !a.PurchaseOrder.DeletedAt.HasValue);
        modelBuilder
            .Entity<PurchaseOrderItem>()
            .HasQueryFilter(a => !a.PurchaseOrder.DeletedAt.HasValue);
        modelBuilder.Entity<PurchaseOrderInvoice>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<PurchaseOrderInvoice>()
            .HasQueryFilter(a => !a.PurchaseOrder.DeletedAt.HasValue);
        modelBuilder
            .Entity<BatchItem>()
            .HasQueryFilter(a => !a.PurchaseOrderInvoice.DeletedAt.HasValue);
        modelBuilder
            .Entity<PurchaseOrderCharge>()
            .HasQueryFilter(a => !a.PurchaseOrderInvoice.DeletedAt.HasValue);
        modelBuilder.Entity<BillingSheet>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<BillingSheetApproval>()
            .HasQueryFilter(a => !a.BillingSheet.DeletedAt.HasValue);
        modelBuilder
            .Entity<RevisedPurchaseOrderItem>()
            .HasQueryFilter(a => !a.Material.DeletedAt.HasValue);

        #endregion

        #region SupplierQuotation

        modelBuilder
            .Entity<SupplierQuotation>()
            .HasQueryFilter(a => !a.Supplier.DeletedAt.HasValue);
        modelBuilder
            .Entity<SupplierQuotationItem>()
            .HasQueryFilter(a => !a.Material.DeletedAt.HasValue);

        #endregion

        #region Shipment Document

        modelBuilder.Entity<ShipmentDocument>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<ShipmentDiscrepancy>()
            .HasQueryFilter(a => !a.DeletedAt.HasValue && !a.ShipmentDocument.DeletedAt.HasValue);
        modelBuilder.Entity<ShipmentInvoice>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<ShipmentInvoice>()
            .HasIndex(a => a.FulfillmentRequestKey).IsUnique();
        modelBuilder
            .Entity<ShipmentDiscrepancyItem>()
            .HasQueryFilter(a => !a.ShipmentDiscrepancy.DeletedAt.HasValue);
        // Multiple discrepancy records may reference one invoice line; keep the deployed nonunique index.
        modelBuilder.Entity<ShipmentDiscrepancyItem>()
            .HasIndex(a => a.ShipmentInvoiceItemId).IsUnique(false);
        modelBuilder.Entity<ShipmentDiscrepancyItem>()
            .HasOne(a => a.ShipmentInvoiceItem).WithMany()
            .HasForeignKey(a => a.ShipmentInvoiceItemId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder
            .Entity<ShipmentInvoiceItem>()
            .HasQueryFilter(a => !a.ShipmentInvoice.DeletedAt.HasValue);
        modelBuilder.Entity<ShipmentInvoiceItem>()
            .HasOne(a => a.FulfillsDiscrepancyItem).WithMany()
            .HasForeignKey(a => a.FulfillsDiscrepancyItemId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShipmentShortageReceipt>()
            .HasIndex(a => new { a.ShipmentInvoiceItemId, a.ChecklistId }).IsUnique();
        modelBuilder.Entity<ShipmentShortageReceipt>()
            .HasOne(a => a.ShipmentInvoiceItem).WithMany()
            .HasForeignKey(a => a.ShipmentInvoiceItemId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShipmentShortageReceipt>()
            .HasOne(a => a.Checklist).WithMany()
            .HasForeignKey(a => a.ChecklistId)
            .OnDelete(DeleteBehavior.Restrict);

        #endregion

        #region Form Filter

        modelBuilder.Entity<Form>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<FormSection>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<FormField>()
            .HasQueryFilter(a => !a.FormSection.DeletedAt.HasValue && !a.DeletedAt.HasValue);
        modelBuilder
            .Entity<FormReviewer>()
            .HasQueryFilter(a => !a.User.DeletedAt.HasValue && !a.Form.DeletedAt.HasValue);
        modelBuilder
            .Entity<FormResponse>()
            // A removed answer (a formula repair starts its field afresh) is never read as the field's answer.
            .HasQueryFilter(a => !a.DeletedAt.HasValue && a.FormField != null && !a.FormField.DeletedAt.HasValue);
        modelBuilder.Entity<Response>().HasQueryFilter(a => !a.Form.DeletedAt.HasValue);
        modelBuilder.Entity<Response>()
            .HasIndex(a => a.BatchManufacturingRecordId);
        modelBuilder.Entity<Response>()
            .HasIndex(a => new { a.BatchManufacturingRecordId, a.ProductionActivityStepId, a.ReworkSequence })
            .IsUnique()
            .HasFilter(
                "\"BatchManufacturingRecordId\" IS NOT NULL AND \"ProductionActivityStepId\" IS NOT NULL"
            );

        modelBuilder.Entity<Question>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<QuestionOption>().HasQueryFilter(a => !a.DeletedAt.HasValue);

        #endregion

        #region Production

        modelBuilder.Entity<BatchManufacturingRecord>().HasQueryFilter(a => !a.DeletedAt.HasValue);
        modelBuilder.Entity<BatchPackagingRecord>().HasQueryFilter(a => !a.DeletedAt.HasValue);

        // modelBuilder.Entity<ProductionActivity>()
        //     .HasQueryFilter(a => !a.ProductionScheduleProduct.Cancelled == false);
        modelBuilder
            .Entity<ProductionActivityStep>()
            .HasQueryFilter(a => !a.Operation.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductionActivityStepResource>()
            .HasQueryFilter(a => !a.Resource.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductionActivityStepWorkCenter>()
            .HasQueryFilter(a => !a.WorkCenter.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductionActivityStepUser>()
            .HasQueryFilter(a => !a.DeletedAt.HasValue && !a.User.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductionActivityLog>()
            .HasQueryFilter(a => a.ProductionActivity != null);

        #endregion

        #region Stock Transfer

        modelBuilder
            .Entity<StockTransfer>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.Material.DeletedAt.HasValue
            ); // && entity.Status == BatchStatus.Available);
        modelBuilder
            .Entity<StockTransferSource>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && !entity.FromDepartment.DeletedAt.HasValue
                && !entity.ToDepartment.DeletedAt.HasValue
            ); // && entity.Status == BatchStatus.Available);
        modelBuilder.Entity<HoldingMaterialTransfer>()
            .HasOne(row => row.StockTransferSource).WithOne()
            .HasForeignKey<HoldingMaterialTransfer>(row => row.StockTransferSourceId)
            .OnDelete(DeleteBehavior.Restrict);
        #endregion

        #region Equipment

        modelBuilder
            .Entity<Equipment>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.Department.DeletedAt.HasValue
            );

        modelBuilder.Entity<QcEquipment>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<QcEquipment>().HasOne(item => item.CalibrationCertificateAttachment)
            .WithMany().HasForeignKey(item => item.CalibrationCertificateAttachmentId)
            .OnDelete(DeleteBehavior.Restrict);

        #endregion

        #region Finished Goods

        modelBuilder
            .Entity<FinishedGoodsTransferNote>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<FinishedGoodsTransferNote>().HasOne(note => note.Customer).WithMany()
            .HasForeignKey(note => note.CustomerId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<FinishedGoodsTransferNote>().Navigation(note => note.Customer).AutoInclude();

        #endregion

        #region Employee

        modelBuilder.Entity<Employee>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<EmployeeDetailChange>(entity =>
        {
            entity.HasQueryFilter(change => !change.DeletedAt.HasValue && !change.Employee.DeletedAt.HasValue);
            entity.HasIndex(change => new { change.Status, change.CreatedAt });
            // One request of a kind waits at a time, so nobody decides between two versions of the same detail.
            entity.HasIndex(change => new { change.EmployeeId, change.Kind }).IsUnique().HasFilter("\"Status\" = 0 AND \"DeletedAt\" IS NULL");
        });
        modelBuilder.Entity<EmployeeDetailChangeLine>(entity =>
        {
            entity.HasQueryFilter(line => !line.EmployeeDetailChange.DeletedAt.HasValue && !line.EmployeeDetailChange.Employee.DeletedAt.HasValue);
            entity.HasIndex(line => new { line.EmployeeDetailChangeId, line.Field }).IsUnique();
        });

        #endregion

        #region Staff loans and medical checks

        modelBuilder.Entity<StaffLoan>(entity =>
        {
            entity.HasQueryFilter(loan => !loan.DeletedAt.HasValue && !loan.Employee.DeletedAt.HasValue);
            entity.HasOne(loan => loan.Employee).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(loan => new { loan.Status, loan.CreatedAt });
            entity.Property(loan => loan.Status).IsConcurrencyToken();
        });
        modelBuilder.Entity<StaffLoanRepayment>().HasQueryFilter(item => !item.DeletedAt.HasValue && !item.StaffLoan.DeletedAt.HasValue && !item.StaffLoan.Employee.DeletedAt.HasValue);
        modelBuilder.Entity<StaffLoanRules>().HasQueryFilter(item => !item.DeletedAt.HasValue);
        modelBuilder.Entity<PayrollDeduction>().HasOne(item => item.StaffLoan).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MedicalCheckType>(entity =>
        {
            entity.HasQueryFilter(type => !type.DeletedAt.HasValue);
            entity.HasIndex(type => type.Name).IsUnique().HasFilter("\"DeletedAt\" IS NULL");
        });
        modelBuilder.Entity<MedicalCheckTypeDepartment>(entity =>
        {
            entity.HasKey(item => new { item.MedicalCheckTypeId, item.DepartmentId });
            entity.HasQueryFilter(item => !item.MedicalCheckType.DeletedAt.HasValue && !item.Department.DeletedAt.HasValue);
        });
        modelBuilder.Entity<MedicalCheck>(entity =>
        {
            entity.HasQueryFilter(check => !check.DeletedAt.HasValue && !check.Employee.DeletedAt.HasValue);
            entity.HasOne(check => check.Employee).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(check => check.MedicalCheckType).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(check => new { check.EmployeeId, check.MedicalCheckTypeId, check.CheckedOn });
        });

        #endregion

        #region Holiday

        modelBuilder.Entity<Holiday>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Shift Type

        modelBuilder.Entity<ShiftType>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Working Hours Policy

        modelBuilder.Entity<WorkingHoursPolicy>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Shift patterns and crews

        modelBuilder.Entity<ShiftPattern>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<ShiftPatternDay>().HasQueryFilter(entity => !entity.ShiftPattern.DeletedAt.HasValue);
        modelBuilder.Entity<ShiftPatternDay>().HasOne(entity => entity.ShiftType).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShiftCrew>().HasQueryFilter(entity => !entity.DeletedAt.HasValue && !entity.Department.DeletedAt.HasValue);
        modelBuilder.Entity<ShiftCrewMember>().HasQueryFilter(entity => !entity.ShiftCrew.DeletedAt.HasValue && !entity.Employee.DeletedAt.HasValue);
        // A person is in one crew at a time.
        modelBuilder.Entity<ShiftCrewMember>().HasIndex(entity => entity.EmployeeId).IsUnique();

        #endregion

        #region Roster approval and swaps

        modelBuilder.Entity<ShiftRosterRules>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<ShiftRosterEvent>().HasQueryFilter(entity => !entity.DeletedAt.HasValue && !entity.ShiftSchedule.DeletedAt.HasValue);
        modelBuilder.Entity<ShiftRosterChange>().HasQueryFilter(entity => !entity.ShiftRosterEvent.DeletedAt.HasValue && !entity.ShiftRosterEvent.ShiftSchedule.DeletedAt.HasValue);
        modelBuilder.Entity<ShiftRosterChange>().HasOne(entity => entity.Employee).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShiftRosterChange>().HasOne(entity => entity.ShiftType).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShiftSwapRequest>().HasQueryFilter(entity => !entity.DeletedAt.HasValue && !entity.ShiftSchedule.DeletedAt.HasValue);
        modelBuilder.Entity<ShiftSwapRequest>().HasOne(entity => entity.Requester).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShiftSwapRequest>().HasOne(entity => entity.Colleague).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShiftSwapRequest>().HasOne(entity => entity.ShiftType).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShiftSwapRequest>().HasOne(entity => entity.ReturnShiftType).WithMany().OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ShiftSwapRequest>().HasIndex(entity => entity.ShiftAssignmentId);
        modelBuilder.Entity<ShiftSwapRequest>().HasIndex(entity => entity.Status);

        #endregion

        #region Training, staffing needs, step signing and handover

        modelBuilder.Entity<Skill>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<SkillOperation>(entity =>
        {
            entity.HasKey(link => new { link.SkillId, link.OperationId });
            entity.HasQueryFilter(link => !link.Skill.DeletedAt.HasValue && !link.Operation.DeletedAt.HasValue);
        });
        modelBuilder.Entity<TrainingRecord>(entity =>
        {
            entity.HasQueryFilter(record => !record.DeletedAt.HasValue && !record.Employee.DeletedAt.HasValue && !record.Skill.DeletedAt.HasValue);
            entity.HasOne(record => record.Employee).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(record => record.Skill).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(record => new { record.EmployeeId, record.SkillId });
            entity.HasIndex(record => record.ExpiresOn);
        });
        modelBuilder.Entity<StaffingNeed>(entity =>
        {
            entity.HasQueryFilter(need => !need.DeletedAt.HasValue && !need.Department.DeletedAt.HasValue && !need.ShiftCategory.DeletedAt.HasValue);
            entity.HasOne(need => need.ShiftCategory).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(need => need.ShiftType).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(need => new { need.DepartmentId, need.ShiftCategoryId, need.ShiftTypeId }).IsUnique().AreNullsDistinct(false).HasFilter("\"DeletedAt\" IS NULL");
        });
        modelBuilder.Entity<StaffingNeedSkill>(entity =>
        {
            entity.HasKey(need => new { need.StaffingNeedId, need.SkillId });
            entity.HasQueryFilter(need => !need.StaffingNeed.DeletedAt.HasValue && !need.StaffingNeed.Department.DeletedAt.HasValue
                && !need.StaffingNeed.ShiftCategory.DeletedAt.HasValue && !need.Skill.DeletedAt.HasValue);
            entity.HasOne(need => need.Skill).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<StepSigningRules>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<StepException>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue);
            entity.HasOne(item => item.ProductionActivityStep).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.User).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.DecidedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
            // Two people cannot decide the same request, and an approval cannot be used twice.
            entity.Property(item => item.Status).IsConcurrencyToken();
            entity.HasIndex(item => new { item.ProductionActivityStepId, item.UserId });
            entity.HasIndex(item => item.Status);
        });
        modelBuilder.Entity<ShiftHandover>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue);
            entity.HasOne(item => item.Department).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.ShiftCategory).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.OutgoingShiftType).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.IncomingShiftType).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.HandedOverBy).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.ReceivedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.Property(item => item.Status).IsConcurrencyToken();
            entity.HasIndex(item => new { item.DepartmentId, item.ShiftCategoryId, item.Date, item.OutgoingShiftTypeId }).IsUnique().HasFilter("\"DeletedAt\" IS NULL");
        });
        modelBuilder.Entity<ShiftHandoverBatch>(entity =>
        {
            entity.HasQueryFilter(item => !item.ShiftHandover.DeletedAt.HasValue);
            entity.HasOne(item => item.ProductionActivity).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        #endregion

        #region Contracts, leavers, recruitment and staff cases

        modelBuilder.Entity<EmploymentRules>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<EmploymentContract>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Employee.DeletedAt.HasValue);
            entity.HasOne(item => item.Employee).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.ConfirmedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.Property(item => item.ClosedOn).IsConcurrencyToken();
            // One current contract per person.
            entity.HasIndex(item => item.EmployeeId).IsUnique().HasFilter("\"ClosedOn\" IS NULL AND \"DeletedAt\" IS NULL");
            entity.HasIndex(item => new { item.EmployeeId, item.StartDate });
        });
        modelBuilder.Entity<JobHistoryEntry>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Employee.DeletedAt.HasValue);
            entity.HasOne(item => item.Employee).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => new { item.EmployeeId, item.Date });
        });
        modelBuilder.Entity<LeaverCase>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Employee.DeletedAt.HasValue);
            entity.HasOne(item => item.Employee).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.ClosedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.Property(item => item.Status).IsConcurrencyToken();
            entity.HasIndex(item => item.EmployeeId).IsUnique().HasFilter("\"Status\" = 0 AND \"DeletedAt\" IS NULL");
        });
        modelBuilder.Entity<LeaverItem>(entity =>
        {
            entity.HasQueryFilter(item => !item.LeaverCase.DeletedAt.HasValue && !item.LeaverCase.Employee.DeletedAt.HasValue);
            entity.HasOne(item => item.Department).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.ClearedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LeaverChecklistItem>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue);
            entity.HasOne(item => item.Department).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Vacancy>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue);
            entity.HasOne(item => item.StaffRequisition).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Department).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Designation).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.Property(item => item.Status).IsConcurrencyToken();
            entity.HasIndex(item => item.StaffRequisitionId).IsUnique().HasFilter("\"DeletedAt\" IS NULL");
        });
        modelBuilder.Entity<Candidate>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Vacancy.DeletedAt.HasValue);
            entity.Property(item => item.OfferSalary).HasPrecision(18, 2);
            entity.Property(item => item.Stage).IsConcurrencyToken();
        });
        modelBuilder.Entity<InterviewNote>().HasQueryFilter(item => !item.DeletedAt.HasValue && !item.Candidate.DeletedAt.HasValue && !item.Candidate.Vacancy.DeletedAt.HasValue);
        modelBuilder.Entity<StaffCase>(entity =>
        {
            entity.HasQueryFilter(item => !item.DeletedAt.HasValue);
            entity.HasOne(item => item.Employee).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.DecidedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.AppealDecidedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.Property(item => item.Status).IsConcurrencyToken();
            entity.HasIndex(item => new { item.EmployeeId, item.OutcomeUntil });
        });
        modelBuilder.Entity<StaffCaseNote>().HasQueryFilter(item => !item.DeletedAt.HasValue && !item.StaffCase.DeletedAt.HasValue);

        #endregion

        #region Shift Schedule

        modelBuilder
            .Entity<ShiftSchedule>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue && !entity.Department.DeletedAt.HasValue
            );

        #endregion

        #region Shift Assignments

        modelBuilder
            .Entity<ShiftAssignment>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && !entity.ShiftCategory.DeletedAt.HasValue
                && !entity.Employee.DeletedAt.HasValue
                && !entity.ShiftSchedules.DeletedAt.HasValue
                && !entity.ShiftType.DeletedAt.HasValue
            );

        #endregion

        #region Leave Requests

        modelBuilder
            .Entity<LeaveRequest>()
            .HasQueryFilter(entity =>
                !entity.DeletedAt.HasValue
                && !entity.Employee.DeletedAt.HasValue
                && !entity.LeaveType.DeletedAt.HasValue
            );

        #endregion

        #region Leave Type

        modelBuilder.Entity<LeaveType>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        modelBuilder.Entity<LeaveRules>(entity =>
        {
            entity.HasQueryFilter(rules => !rules.DeletedAt.HasValue);
            entity.HasMany(rules => rules.Grades).WithOne().HasForeignKey(grade => grade.LeaveRulesId);
        });
        modelBuilder.Entity<LeaveGradeRule>(entity =>
        {
            entity.Property(grade => grade.Id).ValueGeneratedNever();
            entity.HasIndex(grade => new { grade.LeaveRulesId, grade.Level }).IsUnique();
        });
        modelBuilder.Entity<LeaveEntry>(entity =>
        {
            entity.HasQueryFilter(line => !line.DeletedAt.HasValue && !line.Employee.DeletedAt.HasValue);
            entity.Property(line => line.Days).HasPrecision(9, 2);
            entity.HasIndex(line => new { line.EmployeeId, line.Year });
            entity.HasIndex(line => new { line.EmployeeId, line.Key }).IsUnique().HasFilter("\"Key\" IS NOT NULL");
            entity.HasOne(line => line.Employee).WithMany().HasForeignKey(line => line.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(line => line.LeaveRequest).WithMany().HasForeignKey(line => line.LeaveRequestId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Employee>().Property(employee => employee.AnnualLeaveDays).HasPrecision(9, 2);

        #endregion

        #region Designation

        modelBuilder.Entity<Designation>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Department

        modelBuilder.Entity<Department>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Analytical Test Requests

        modelBuilder
            .Entity<AnalyticalTestRequest>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Material Analytical Raw Data

        modelBuilder
            .Entity<MaterialAnalyticalRawData>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<MaterialAnalyticalRawData>()
            .HasOne(entity => entity.MaterialSpecification)
            .WithMany()
            .HasForeignKey(entity => entity.MaterialSpecificationId)
            .OnDelete(DeleteBehavior.SetNull);

        #endregion

        #region Product Analytical Raw Data

        modelBuilder
            .Entity<ProductAnalyticalRawData>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<ProductAnalyticalRawData>()
            .HasOne(entity => entity.ProductSpecification)
            .WithMany()
            .HasForeignKey(entity => entity.ProductSpecificationId)
            .OnDelete(DeleteBehavior.SetNull);

        #endregion

        #region Material Standard Test Procedure

        modelBuilder
            .Entity<MaterialStandardTestProcedure>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Product Standard Test Procedure

        modelBuilder
            .Entity<ProductStandardTestProcedure>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Material Sampling

        modelBuilder
            .Entity<MaterialSampling>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Product Sampling

        modelBuilder.Entity<ProductSampling>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region GRN

        modelBuilder
            .Entity<Grn>()
            .HasQueryFilter(entity =>
                ShouldNotFilterProducts
                || (
                    !entity.DeletedAt.HasValue
                    && entity.CreatedBy.DepartmentId == currentUserService.DepartmentId
                )
            );
        #endregion

        #region Overtime Request

        modelBuilder.Entity<OvertimeRequest>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Payroll

        // Without these, a deleted deduction, tax band or payslip would still count in pay.
        modelBuilder.Entity<EmployeeCompensation>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<CompensationAllowance>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<PayGrade>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<PayeTaxBand>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<SsnitRate>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<OvertimeRate>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<PayrollRules>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<PayslipLineItem>().HasIndex(line => line.PayrollAdditionId);
        modelBuilder.Entity<PayslipLineItem>().HasIndex(line => line.PayrollDeductionId);
        modelBuilder.Entity<PayrollDeduction>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<PayrollAddition>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<EmployeeTaxRelief>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<PayrollRun>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<Payslip>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<PayslipLineItem>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Staff Requisitions

        modelBuilder
            .Entity<StaffRequisition>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Customers

        modelBuilder.Entity<Customer>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<CustomerContact>().HasQueryFilter(entity =>
            !entity.DeletedAt.HasValue && !entity.Customer.DeletedAt.HasValue);
        modelBuilder.Entity<CustomerPricingAgreement>().HasQueryFilter(entity =>
            !entity.DeletedAt.HasValue && !entity.Customer.DeletedAt.HasValue);
        modelBuilder.Entity<CustomerQuotation>().HasQueryFilter(entity =>
            !entity.DeletedAt.HasValue && !entity.Customer.DeletedAt.HasValue);
        modelBuilder.Entity<CustomerQuotationItem>().HasQueryFilter(entity =>
            !entity.DeletedAt.HasValue && !entity.CustomerQuotation.DeletedAt.HasValue);
        modelBuilder.Entity<Invoice>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder
            .Entity<InvoiceAmount>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue && !entity.Invoice.DeletedAt.HasValue);

        #endregion

        #region Production Orders

        modelBuilder.Entity<ProductionOrder>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<DepartmentProductionOrder>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<DepartmentProductionOrder>().HasIndex(item => item.GenerationId);
        modelBuilder.Entity<DepartmentProductionOrder>().HasIndex(item => item.DepartmentId);
        modelBuilder.Entity<DepartmentProductionOrder>().HasOne(item => item.Department).WithMany()
            .HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DepartmentProductionOrderDemand>().HasOne(item => item.DepartmentProductionOrder).WithMany(item => item.Demands)
            .HasForeignKey(item => item.DepartmentProductionOrderId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<DepartmentProductionOrderDemand>().HasOne(item => item.ProductionOrder).WithMany()
            .HasForeignKey(item => item.ProductionOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DepartmentProductionOrderDemand>().HasOne(item => item.Product).WithMany()
            .HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DepartmentProductionOrderDemand>().HasOne(item => item.ProductPacking).WithMany()
            .HasForeignKey(item => item.ProductPackingId).OnDelete(DeleteBehavior.Restrict);
        // A customer's demand for a product in one packing style goes to one department order only.
        modelBuilder.Entity<DepartmentProductionOrderDemand>().HasIndex(item => new { item.ProductionOrderId, item.ProductId, item.ProductPackingId })
            .IsUnique().AreNullsDistinct(false);

        #endregion

        #region Instruments

        modelBuilder.Entity<Instrument>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<Instrument>().HasOne(item => item.CalibrationCertificateAttachment)
            .WithMany().HasForeignKey(item => item.CalibrationCertificateAttachmentId)
            .OnDelete(DeleteBehavior.Restrict);

        #endregion

        #region Work Center

        modelBuilder.Entity<WorkCenter>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Services

        modelBuilder.Entity<Service>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<ServiceProvider>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Items

        modelBuilder.Entity<Item>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<ItemGrn>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region  Vendors

        modelBuilder.Entity<Vendor>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Item Stock Requisitions

        modelBuilder
            .Entity<ItemStockRequisition>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Inventory Procurement

        modelBuilder
            .Entity<InventoryPurchaseRequisition>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Damaged Stocks

        modelBuilder.Entity<DamagedStock>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Job Requests

        modelBuilder.Entity<JobRequest>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region IT Support Tickets

        modelBuilder.Entity<Ticket>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion

        #region Attendance Record Filter

        modelBuilder
            .Entity<AttendanceRecords>()
            .HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<AttendanceSettings>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);
        modelBuilder.Entity<AttendanceCorrection>(entity =>
        {
            entity.HasQueryFilter(correction => !correction.DeletedAt.HasValue && !correction.Employee.DeletedAt.HasValue);
            entity.HasIndex(correction => correction.TimeStamp);
            // One correction of a kind for a minute while it counts, whoever enters it.
            entity.HasIndex(correction => new { correction.EmployeeId, correction.TimeStamp, correction.WorkState }).IsUnique()
                .HasFilter("\"WithdrawnAt\" IS NULL AND \"DeletedAt\" IS NULL");
        });

        #endregion

        #region Role Filter

        modelBuilder.Entity<Role>().HasQueryFilter(entity => !entity.DeletedAt.HasValue);

        #endregion
    }

    private void ConfigureConstraints(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DOMAIN.Entities.QualityAudits.QualityAudit>().HasOne(item => item.ProductionOrder)
            .WithMany().HasForeignKey(item => item.ProductionOrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.QualityAudits.QualityAudit>().HasOne(item => item.Material)
            .WithMany().HasForeignKey(item => item.MaterialId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.QualityAudits.QualityAudit>().HasOne(item => item.Product)
            .WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.QualityAudits.QualityAudit>().HasOne(item => item.Supplier)
            .WithMany().HasForeignKey(item => item.SupplierId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.QualityAudits.QualityAudit>().HasOne(item => item.LeadAuditor)
            .WithMany().HasForeignKey(item => item.LeadAuditorId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.QualityAudits.QualityAuditTeamMember>().HasOne(item => item.User)
            .WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.QualityAudits.AuditCorrectiveAction>().HasOne(item => item.ResponsiblePerson)
            .WithMany().HasForeignKey(item => item.ResponsiblePersonId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DOMAIN.Entities.RndProjects.RndProject>().HasOne(item => item.Department)
            .WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndProjects.RndProject>().HasOne(item => item.RequestedBy)
            .WithMany().HasForeignKey(item => item.RequestedById).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndProjects.RndProject>().HasOne(item => item.Product)
            .WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
        // Restrict: a test's limit history outlives an edit of its template.
        modelBuilder.Entity<FormSectionLimitRevision>().HasOne<FormSection>()
            .WithMany().HasForeignKey(item => item.FormSectionId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<FormSectionLimitRevision>().HasOne<User>()
            .WithMany().HasForeignKey(item => item.SavedById).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<FormSectionLimitRevision>().HasIndex(item => new { item.FormSectionId, item.Number }).IsUnique();
        modelBuilder.Entity<SpecificationLimitRevision>().HasOne<FormSection>()
            .WithMany().HasForeignKey(item => item.FormSectionId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SpecificationLimitRevision>().HasOne<DOMAIN.Entities.MaterialSpecifications.MaterialSpecification>()
            .WithMany().HasForeignKey(item => item.MaterialSpecificationId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SpecificationLimitRevision>().HasOne<DOMAIN.Entities.ProductSpecifications.ProductSpecification>()
            .WithMany().HasForeignKey(item => item.ProductSpecificationId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SpecificationLimitRevision>().HasOne<User>()
            .WithMany().HasForeignKey(item => item.SavedById).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SpecificationLimitRevision>().HasIndex(item => new { item.MaterialSpecificationId, item.FormSectionId, item.Number }).IsUnique();
        modelBuilder.Entity<SpecificationLimitRevision>().HasIndex(item => new { item.ProductSpecificationId, item.FormSectionId, item.Number }).IsUnique();
        modelBuilder.Entity<SpecificationLimitRevision>().ToTable(table => table.HasCheckConstraint("CK_SpecificationLimitRevisions_OneSpecification",
            "(\"MaterialSpecificationId\" IS NULL) <> (\"ProductSpecificationId\" IS NULL)"));
        modelBuilder.Entity<SpecificationMicrobialLimit>().HasOne(item => item.FormField)
            .WithMany().HasForeignKey(item => item.FormFieldId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SpecificationMicrobialLimit>().HasOne(item => item.MaterialSpecification)
            .WithMany().HasForeignKey(item => item.MaterialSpecificationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SpecificationMicrobialLimit>().HasOne(item => item.ProductSpecification)
            .WithMany().HasForeignKey(item => item.ProductSpecificationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SpecificationMicrobialLimit>().Property(item => item.Value).HasPrecision(18, 4);
        modelBuilder.Entity<SpecificationMicrobialLimit>().Property(item => item.Quantity).HasPrecision(18, 4);
        modelBuilder.Entity<SpecificationMicrobialLimit>().ToTable(table => table.HasCheckConstraint("CK_SpecificationMicrobialLimits_OneSpecification",
            "(\"MaterialSpecificationId\" IS NULL) <> (\"ProductSpecificationId\" IS NULL)"));
        modelBuilder.Entity<SpecificationCoaReporting>().HasOne(item => item.FormField)
            .WithMany().HasForeignKey(item => item.FormFieldId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SpecificationCoaReporting>().HasOne(item => item.ProductSpecification)
            .WithMany().HasForeignKey(item => item.ProductSpecificationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SpecificationCoaReporting>().HasIndex(item => new { item.ProductSpecificationId, item.FormFieldId }).IsUnique();
        modelBuilder.Entity<SpecificationCoaReporting>().HasOne(item => item.MaterialSpecification)
            .WithMany().HasForeignKey(item => item.MaterialSpecificationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SpecificationCoaReporting>().HasIndex(item => new { item.MaterialSpecificationId, item.FormFieldId }).IsUnique();
        // A cleared choice is only marked deleted; readers must not apply it.
        modelBuilder.Entity<SpecificationCoaReporting>().HasQueryFilter(item => item.DeletedAt == null);
        modelBuilder.Entity<SpecificationCoaReporting>().ToTable(table => table.HasCheckConstraint("CK_SpecificationCoaReportings_OneSpecification",
            "(\"MaterialSpecificationId\" IS NULL) <> (\"ProductSpecificationId\" IS NULL)"));
        modelBuilder.Entity<SpecificationCoaOutput>().HasOne(item => item.FormField)
            .WithMany().HasForeignKey(item => item.FormFieldId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SpecificationCoaOutput>().HasOne(item => item.ProductSpecification)
            .WithMany().HasForeignKey(item => item.ProductSpecificationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SpecificationCoaOutput>().HasIndex(item => new { item.ProductSpecificationId, item.FormFieldId }).IsUnique();
        modelBuilder.Entity<SpecificationCoaOutput>().HasOne(item => item.MaterialSpecification)
            .WithMany().HasForeignKey(item => item.MaterialSpecificationId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SpecificationCoaOutput>().HasIndex(item => new { item.MaterialSpecificationId, item.FormFieldId }).IsUnique();
        modelBuilder.Entity<SpecificationCoaOutput>().HasQueryFilter(item => item.DeletedAt == null);
        modelBuilder.Entity<SpecificationCoaOutput>().ToTable(table => table.HasCheckConstraint("CK_SpecificationCoaOutputs_OneSpecification",
            "(\"MaterialSpecificationId\" IS NULL) <> (\"ProductSpecificationId\" IS NULL)"));
        modelBuilder.Entity<DOMAIN.Entities.RndProjects.RndProject>().HasOne(item => item.QtppForm)
            .WithMany().HasForeignKey(item => item.QtppFormId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndProjects.RndProject>().HasOne(item => item.Attachment)
            .WithMany().HasForeignKey(item => item.AttachmentId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DOMAIN.Entities.RndFormulations.RndFormulationItem>().HasOne(item => item.Material)
            .WithMany().HasForeignKey(item => item.MaterialId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndFormulations.RndFormulationItem>().HasOne(item => item.MaterialType)
            .WithMany().HasForeignKey(item => item.MaterialTypeId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndFormulations.RndFormulationItem>().HasOne(item => item.BaseUoM)
            .WithMany().HasForeignKey(item => item.BaseUoMId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndFormulations.RndFormulationItemSubstitute>().HasOne(item => item.SubstituteMaterial)
            .WithMany().HasForeignKey(item => item.SubstituteMaterialId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DOMAIN.Entities.RndTrialBatches.RndTrialBatch>().HasOne(item => item.RndFormulation)
            .WithMany().HasForeignKey(item => item.RndFormulationId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndTrialBatches.RndTrialBatch>().HasOne(item => item.BatchSizeUoM)
            .WithMany().HasForeignKey(item => item.BatchSizeUoMId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndTrialBatches.RndTrialBatch>().HasOne(item => item.PerformedBy)
            .WithMany().HasForeignKey(item => item.PerformedById).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndTrialBatches.RndTrialBatch>().HasOne(item => item.ProtocolForm)
            .WithMany().HasForeignKey(item => item.ProtocolFormId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DOMAIN.Entities.RndTrialBatches.RndTrialBatch>().HasOne(item => item.Department)
            .WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndMaterials.RndMaterialLot>().HasOne(item => item.Requisition)
            .WithMany().HasForeignKey(item => item.RequisitionId).OnDelete(DeleteBehavior.Restrict);
        // Stock is held for a production batch or for a trial, never both and never neither.
        modelBuilder.Entity<MaterialBatchReservedQuantity>().ToTable(table => table.HasCheckConstraint("CK_MaterialBatchReservedQuantities_HeldFor",
            """("ProductionScheduleProductId" IS NULL) <> ("RndMaterialLotId" IS NULL)"""));
        modelBuilder.Entity<MaterialBatchReservedQuantity>().HasOne(item => item.ProductionScheduleProduct)
            .WithMany().HasForeignKey(item => item.ProductionScheduleProductId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<MaterialBatchReservedQuantity>().HasOne(item => item.RndMaterialLot)
            .WithMany().HasForeignKey(item => item.RndMaterialLotId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Requisition>().HasOne(item => item.RndTrialBatch)
            .WithMany().HasForeignKey(item => item.RndTrialBatchId).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<DOMAIN.Entities.RndAnalyticalMethods.RndAnalyticalMethod>().HasOne(item => item.Material)
            .WithMany().HasForeignKey(item => item.MaterialId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndAnalyticalMethods.RndAnalyticalMethod>().HasOne(item => item.Product)
            .WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndAnalyticalMethods.RndAnalyticalMethod>().HasOne(item => item.ValidationProtocolForm)
            .WithMany().HasForeignKey(item => item.ValidationProtocolFormId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndAnalyticalMethods.RndAnalyticalMethod>().HasOne(item => item.ValidatedBy)
            .WithMany().HasForeignKey(item => item.ValidatedById).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DOMAIN.Entities.RndAnalyticalMethods.RndAnalyticalMethod>().HasOne(item => item.TransferredBy)
            .WithMany().HasForeignKey(item => item.TransferredById).OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Customer>().HasOne(item => item.TermsOfPayment)
            .WithMany().HasForeignKey(item => item.TermsOfPaymentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Customer>().HasOne(item => item.Currency)
            .WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CustomerContact>().HasOne(item => item.Customer)
            .WithMany(item => item.Contacts).HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CustomerPricingAgreement>().HasOne(item => item.Customer)
            .WithMany(item => item.PricingAgreements).HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CustomerPricingAgreement>().HasOne(item => item.Product)
            .WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CustomerPricingAgreement>().HasOne(item => item.ProductPacking)
            .WithMany().HasForeignKey(item => item.ProductPackingId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CustomerPricingAgreement>().HasOne(item => item.Currency)
            .WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CustomerQuotation>().HasOne(item => item.Customer)
            .WithMany().HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CustomerQuotation>().HasOne(item => item.Currency)
            .WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        // An amendment points at the quotation made into the customer order; one revision number each.
        modelBuilder.Entity<CustomerQuotation>().HasOne(item => item.AmendsQuotation)
            .WithMany().HasForeignKey(item => item.AmendsQuotationId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CustomerQuotation>().HasIndex(item => new { item.AmendsQuotationId, item.Revision }).IsUnique()
            .HasFilter("\"AmendsQuotationId\" IS NOT NULL");
        modelBuilder.Entity<AllocateProductionOrder>().HasIndex(item => item.RevisionOfId);
        modelBuilder.Entity<AllocateProductionOrder>().HasIndex(item => item.Code).IsUnique().HasFilter("\"Code\" IS NOT NULL");
        modelBuilder.Entity<CustomerQuotationItem>().HasOne(item => item.ProductPacking)
            .WithMany().HasForeignKey(item => item.ProductPackingId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<ProductionOrder>().HasOne(item => item.SourceCustomerQuotation)
            .WithOne().HasForeignKey<ProductionOrder>(item => item.SourceCustomerQuotationId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CustomerContact>().HasIndex(item => item.CustomerId)
            .IsUnique().HasFilter("\"DeletedAt\" IS NULL AND \"IsPrimary\" = TRUE");
        modelBuilder.Entity<CustomerPricingAgreement>()
            .HasIndex(item => new { item.CustomerId, item.ProductId, item.ProductPackingId, item.EffectiveFrom });
        modelBuilder.Entity<CustomerQuotation>().HasIndex(item => item.Code)
            .IsUnique().HasFilter("\"DeletedAt\" IS NULL");
        modelBuilder.Entity<ProductionOrder>().HasIndex(item => item.SourceCustomerQuotationId)
            .IsUnique().HasFilter("\"SourceCustomerQuotationId\" IS NOT NULL");
        modelBuilder.Entity<CustomerQuotationApproval>().HasIndex(item => new
            { item.ApprovalId, item.CustomerQuotationId, item.Order, item.UserId, item.RoleId }).IsUnique();

        // Requisition Approvals
        modelBuilder
            .Entity<RequisitionApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.RequisitionId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        // Billing Sheet Approvals
        modelBuilder
            .Entity<BillingSheetApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.BillingSheetId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        // Payment approvals and rate history are idempotent by workflow/rate date.
        modelBuilder
            .Entity<PaymentApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.PaymentId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        modelBuilder
            .Entity<ExchangeRate>()
            .HasIndex(rate => new { rate.CurrencyId, rate.EffectiveDate })
            .IsUnique();

        modelBuilder
            .Entity<Payment>()
            .HasIndex(payment => new
            {
                payment.PayableType,
                payment.PayableId,
                payment.Reference,
            })
            .IsUnique()
            .HasFilter("\"PayableType\" <> 0");

        modelBuilder
            .Entity<InvoiceAmount>()
            .HasIndex(amount => new { amount.InvoiceId, amount.CurrencyId })
            .IsUnique();

        modelBuilder.Entity<SupplierCertification>()
            .HasIndex(item => new { item.SupplierId, item.CertificateNumber }).IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL");
        modelBuilder.Entity<SupplierBankDetail>()
            .HasIndex(item => new { item.SupplierId, item.AccountNumber, item.CurrencyId }).IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL");
        modelBuilder.Entity<SupplierContact>().HasIndex(item => item.SupplierId).IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL AND \"IsPrimary\" = TRUE");
        modelBuilder.Entity<SupplierPricingAgreement>()
            .HasIndex(item => new { item.SupplierId, item.MaterialId, item.UoMId, item.EffectiveFrom });
        modelBuilder.Entity<SupplierPerformanceRecord>()
            .HasIndex(item => new { item.SupplierId, item.PeriodStart, item.PeriodEnd }).IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL");

        // Purchase Order Approvals
        modelBuilder
            .Entity<PurchaseOrderApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.PurchaseOrderId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        // Leave Request Approvals
        modelBuilder
            .Entity<LeaveRequestApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.LeaveRequestId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        // People work overtime again and again, so a person is linked to every request that names them.
        modelBuilder.Entity<OvertimeRequest>().HasMany(item => item.Employees).WithMany().UsingEntity("OvertimeRequestEmployees");

        // Overtime Request Approvals
        modelBuilder
            .Entity<OvertimeRequestApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.OvertimeRequestId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        // Response Approvals
        modelBuilder
            .Entity<ResponseApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.ResponseId,
                a.ApprovalRound,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        // Production Order Approvals
        modelBuilder
            .Entity<ProductionOrderApprovals>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.ProductionOrderId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        // RndProject Approvals
        modelBuilder
            .Entity<DOMAIN.Entities.RndProjects.RndProjectApprovals>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.RndProjectId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        modelBuilder
            .Entity<DOMAIN.Entities.RndFormulations.RndFormulationApprovals>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.RndFormulationId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        // Shipment Document Approvals
        modelBuilder
            .Entity<ShipmentDocumentApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.ShipmentDocumentId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        modelBuilder.Entity<ShipmentDiscrepancyApproval>()
            .HasIndex(a => new { a.ApprovalId, a.ShipmentDiscrepancyId,
                a.Order, a.UserId, a.RoleId }).IsUnique();

        modelBuilder.Entity<StockDiscrepancy>()
            .HasIndex(a => a.ShelfMaterialBatchId).IsUnique()
            .HasFilter("\"Rejected\" = false AND \"ReconciledAt\" IS NULL AND \"DeletedAt\" IS NULL");
        // Preserve the deployed lookup index even though the compound index shares its prefix.
        modelBuilder.Entity<StockDiscrepancyApproval>()
            .HasIndex(a => a.ApprovalId);
        modelBuilder.Entity<StockDiscrepancyApproval>()
            .HasIndex(a => new { a.ApprovalId, a.StockDiscrepancyId,
                a.Order, a.UserId, a.RoleId }).IsUnique()
            .HasDatabaseName("IX_StockDiscrepancyApprovals_StageUnique");

        // A stock requisition is issued once, so it has one issue check.
        modelBuilder.Entity<StockRequisitionIssue>()
            .HasIndex(issue => issue.RequisitionId).IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL");
        modelBuilder.Entity<StockRequisitionIssue>()
            .HasOne(issue => issue.IssuedBy).WithMany().HasForeignKey(issue => issue.IssuedById)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<StockRequisitionMaterialChoice>(choice =>
        {
            choice.HasOne(item => item.Requisition).WithMany().HasForeignKey(item => item.RequisitionId).OnDelete(DeleteBehavior.Restrict);
            choice.HasOne(item => item.SourceMaterial).WithMany().HasForeignKey(item => item.SourceMaterialId).OnDelete(DeleteBehavior.Restrict);
            choice.HasOne(item => item.FromMaterial).WithMany().HasForeignKey(item => item.FromMaterialId).OnDelete(DeleteBehavior.Restrict);
            choice.HasOne(item => item.ToMaterial).WithMany().HasForeignKey(item => item.ToMaterialId).OnDelete(DeleteBehavior.Restrict);
            choice.HasOne(item => item.ChosenBy).WithMany().HasForeignKey(item => item.ChosenById).OnDelete(DeleteBehavior.Restrict);
            choice.HasIndex(item => new { item.RequisitionId, item.ChosenAt });
        });
        modelBuilder.Entity<StockRequisitionIssueApproval>()
            .HasIndex(a => new { a.ApprovalId, a.StockRequisitionIssueId, a.Order, a.UserId, a.RoleId }).IsUnique()
            .HasDatabaseName("IX_StockRequisitionIssueApprovals_StageUnique");

        // Proforma Invoice Approvals
        modelBuilder
            .Entity<ProformaInvoiceApproval>()
            .HasIndex(a => new
            {
                a.ApprovalId,
                a.ProformaInvoiceId,
                a.Order,
                a.UserId,
                a.RoleId,
            })
            .IsUnique();

        modelBuilder
            .Entity<ShelfMaterialBatch>()
            .HasIndex(x => new { x.WarehouseLocationShelfId, x.MaterialBatchId })
            .HasDatabaseName("IX_ShelfMaterialBatch_Unique_Shelf_Batch")
            .IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL");
    }

    private void ConfigureRelationships(ModelBuilder modelBuilder)
    {
        #region Cashflow

        modelBuilder.Entity<ExchangeRate>()
            .HasOne(rate => rate.Currency)
            .WithMany()
            .HasForeignKey(rate => rate.CurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<InvoiceAmount>()
            .HasOne(amount => amount.Currency)
            .WithMany()
            .HasForeignKey(amount => amount.CurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Payment>()
            .HasOne(payment => payment.Currency)
            .WithMany()
            .HasForeignKey(payment => payment.CurrencyId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Payment>()
            .HasOne(payment => payment.RecordedBy)
            .WithMany()
            .HasForeignKey(payment => payment.RecordedById)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Payment>()
            .HasOne(payment => payment.BillingSheetCharge)
            .WithMany(charge => charge.Payments)
            .HasForeignKey(payment => payment.BillingSheetChargeId)
            .OnDelete(DeleteBehavior.Restrict);

        #endregion

        #region Supplier relationship management

        modelBuilder.Entity<SupplierCertification>().HasOne(item => item.Supplier)
            .WithMany(item => item.Certifications).HasForeignKey(item => item.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierCertification>().HasOne(item => item.Attachment)
            .WithMany().HasForeignKey(item => item.AttachmentId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierContact>().HasOne(item => item.Supplier)
            .WithMany(item => item.Contacts).HasForeignKey(item => item.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierBankDetail>().HasOne(item => item.Supplier)
            .WithMany(item => item.BankDetails).HasForeignKey(item => item.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierBankDetail>().HasOne(item => item.Currency)
            .WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierPricingAgreement>().HasOne(item => item.Supplier)
            .WithMany(item => item.PricingAgreements).HasForeignKey(item => item.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierPricingAgreement>().HasOne(item => item.Currency)
            .WithMany().HasForeignKey(item => item.CurrencyId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierPricingAgreement>().HasOne(item => item.Material)
            .WithMany().HasForeignKey(item => item.MaterialId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierPricingAgreement>().HasOne(item => item.UoM)
            .WithMany().HasForeignKey(item => item.UoMId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierPricingAgreementApproval>()
            .HasOne(item => item.SupplierPricingAgreement)
            .WithMany(item => item.Approvals)
            .HasForeignKey(item => item.SupplierPricingAgreementId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<SupplierPricingAgreementApproval>()
            .HasOne(item => item.Approval)
            .WithMany().HasForeignKey(item => item.ApprovalId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<SupplierPerformanceRecord>().HasOne(item => item.Supplier)
            .WithMany(item => item.PerformanceRecords).HasForeignKey(item => item.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);

        #endregion

        #region Employee

        modelBuilder.Entity<Employee>().OwnsOne(f => f.Mother);
        modelBuilder.Entity<Employee>().OwnsOne(f => f.Father);
        modelBuilder.Entity<Employee>().OwnsOne(f => f.Spouse);
        modelBuilder.Entity<Employee>().OwnsOne(f => f.EmergencyContact);
        modelBuilder.Entity<Employee>().OwnsOne(f => f.NextOfKin);

        modelBuilder
            .Entity<Employee>()
            .OwnsMany(
                e => e.Children,
                b =>
                {
                    b.WithOwner().HasForeignKey("EmployeeId");
                    b.Property<Guid>("Id");
                    b.HasKey("Id");
                }
            );

        modelBuilder
            .Entity<Employee>()
            .OwnsMany(
                e => e.EducationBackground,
                b =>
                {
                    b.WithOwner().HasForeignKey("EmployeeId");
                    b.Property<Guid>("Id");
                    b.HasKey("Id");
                }
            );

        modelBuilder
            .Entity<Employee>()
            .OwnsMany(
                e => e.EmploymentHistory,
                b =>
                {
                    b.WithOwner().HasForeignKey("EmployeeId");
                    b.Property<Guid>("Id");
                    b.HasKey("Id");
                }
            );

        #endregion

        #region Job Management

        // JobOrder has many ServiceQuotations
        modelBuilder
            .Entity<JobOrder>()
            .HasMany(jo => jo.Quotations)
            .WithOne(sq => sq.JobOrder)
            .HasForeignKey(sq => sq.JobOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        // JobOrder has one selected ServiceQuotation (without inverse navigation)
        modelBuilder
            .Entity<JobOrder>()
            .HasOne(jo => jo.SelectedQuotation)
            .WithMany()
            .HasForeignKey(jo => jo.SelectedQuotationId)
            .OnDelete(DeleteBehavior.Restrict);

        // JobOrder has one ServiceProformaInvoice (without inverse navigation on ServiceProformaInvoice side)
        modelBuilder
            .Entity<JobOrder>()
            .HasOne(jo => jo.ServiceProformaInvoice)
            .WithOne(spi => spi.JobOrder)
            .HasForeignKey<ServiceProformaInvoice>(spi => spi.JobOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        // JobOrder has one ServiceMemo (without inverse navigation on ServiceMemo side)
        modelBuilder
            .Entity<JobOrder>()
            .HasOne(jo => jo.ServiceMemo)
            .WithOne(sm => sm.JobOrder)
            .HasForeignKey<ServiceMemo>(sm => sm.JobOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        // JobOrder has one JobOrderExecution
        modelBuilder
            .Entity<JobOrder>()
            .HasOne(jo => jo.Execution)
            .WithOne(e => e.JobOrder)
            .HasForeignKey<JobOrderExecution>(e => e.JobOrderId)
            .OnDelete(DeleteBehavior.Restrict);

        // JobActivity can belong to either JobExecution or JobOrderExecution
        modelBuilder
            .Entity<JobActivity>()
            .HasOne(ja => ja.JobExecution)
            .WithMany(je => je.Activities)
            .HasForeignKey(ja => ja.JobExecutionId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired(false);

        modelBuilder
            .Entity<JobActivity>()
            .HasOne(ja => ja.JobOrderExecution)
            .WithMany(joe => joe.Activities)
            .HasForeignKey(ja => ja.JobOrderExecutionId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired(false);

        // ConsumedItem can belong to either JobExecution or JobOrderExecution
        modelBuilder
            .Entity<ConsumedItem>()
            .HasOne(ci => ci.JobExecution)
            .WithMany(je => je.ConsumedItems)
            .HasForeignKey(ci => ci.JobExecutionId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired(false);

        modelBuilder
            .Entity<ConsumedItem>()
            .HasOne(ci => ci.JobOrderExecution)
            .WithMany(joe => joe.ConsumedItems)
            .HasForeignKey(ci => ci.JobOrderExecutionId)
            .OnDelete(DeleteBehavior.Cascade)
            .IsRequired(false);

        // ServiceProformaInvoice has many ServiceProformaInvoiceItems
        modelBuilder
            .Entity<ServiceProformaInvoice>()
            .HasMany(spi => spi.Items)
            .WithOne(spii => spii.ServiceProformaInvoice)
            .HasForeignKey(spii => spii.ServiceProformaInvoiceId)
            .OnDelete(DeleteBehavior.Cascade);

        #endregion

        #region Bill of Materials

        modelBuilder.Entity<BillOfMaterialItemSubstitute>()
            .HasOne(s => s.BillOfMaterialItem)
            .WithMany(i => i.Substitutes)
            .HasForeignKey(s => s.BillOfMaterialItemId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BillOfMaterialItemSubstitute>()
            .HasOne(s => s.SubstituteMaterial)
            .WithMany()
            .HasForeignKey(s => s.SubstituteMaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<BillOfMaterialItemSubstitute>()
            .HasOne(s => s.BaseUoM)
            .WithMany()
            .HasForeignKey(s => s.BaseUoMId)
            .OnDelete(DeleteBehavior.Restrict);


        #endregion

        #region Product Packages

        modelBuilder.Entity<ProductPackageSubstitute>()
            .HasOne(s => s.ProductPackage)
            .WithMany(p => p.Substitutes)
            .HasForeignKey(s => s.ProductPackageId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ProductPackageSubstitute>()
            .HasOne(s => s.SubstituteMaterial)
            .WithMany()
            .HasForeignKey(s => s.SubstituteMaterialId)
            .OnDelete(DeleteBehavior.Restrict);

        #endregion

        // #region Question
        //
        // modelBuilder.Entity<Question>().OwnsOne(f => f.Formula);
        //
    }
}
