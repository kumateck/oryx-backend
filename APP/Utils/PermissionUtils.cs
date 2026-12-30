using System.Text.RegularExpressions;
using DOMAIN.Entities.Permissions;

namespace APP.Utils;

public static class PermissionModules
{
    public const string Procurement = "Procurement";
    public const string Logistics = "Logistics";
    public const string Warehouse = "Warehouse";
    public const string Production = "Production";
    public const string QualityControl = "Quality Control";
    public const string QualityAssurance = "Quality Assurance";
    public const string FinishedGoodsWarehouse = "Finished Goods Warehouse";
    public const string Stores = "STORES";
    public const string ServiceAndStoreProcurement = "Service and Store Procurement";
    public const string HumanResources = "Human Resources";
    public const string ItSupport = "IT Support";
    public const string Settings = "Settings";
    public const string InventoryManagement = "Inventory Management";
    public const string OrganizationalStructure = "Organizational Structure";
    public const string Reports = "Reports";
    public const string Finance = "Finance";
    public const string Audit = "Audit";
    public const string ResearchAndDevelopment = "Research & Development";
    public const string EnvironmentHealthAndSafety = "Environment, Health and Safety";
}

public static class PermissionSubmodules
{
    // Procurement
    public const string PurchaseRequisition = "Purchase Requisition";
    public const string QuotationsRequest = "Quotations Request";
    public const string QuotationsResponses = "Quotations Responses";
    public const string PriceComparison = "Price Comparison";
    public const string ProformaRequest = "Proforma Request";
    public const string ProformaResponses = "Proforma Responses";
    public const string CreatePurchaseOrdersPage = "Create Purchase Orders Page";
    public const string CheckPurchaseOrderPage = "Check Purchase Order Page";
    public const string ApprovePurchaseOrderPage = "Approve Purchase Order Page";
    public const string PurchaseOrderListPage = "Purchase Order List Page";
    public const string MaterialDistribution = "Material Distribution";

    // Logistics
    public const string ShipmentInvoice = "Shipment Invoice";
    public const string ShipmentDocument = "Shipment Document";
    public const string BillingSheet = "Billing Sheet";
    public const string Waybill = "Waybill";
    public const string AvailableStock = "Available Stock";
    public const string Payments = "Payments";
    public const string CashflowReports = "Cashflow Reports";
    public const string Costing = "Costing";

    // Warehouse
    public const string ReceivingArea = "Receiving Area";
    public const string QuarantineAreaGrn = "Quarantine Area / GRN";
    public const string DistributedArea = "Distributed Area";
    public const string ApprovedMaterials = "Approved Materials";
    public const string LinkedMaterials = "Linked Materials";
    public const string UnlinkedMaterials = "Unlinked Materials";
    public const string Materials = "Materials";
    public const string RejectedMaterials = "Rejected Materials";
    public const string IssueStockRequisitions = "Issue Stock Requisitions";
    public const string ExtraPackagingRequisitions = "Extra Packaging Requisitions";
    public const string MaterialReturnNote = "Material Return Note";
    public const string ExpiredMaterials = "Expired Materials";
    public const string MaterialLocation = "Material Location";
    public const string StockAdjustment = "Stock Adjustment";
    public const string StockTransferIssues = "Stock Transfer Issues";
    public const string StockTransferredAllocated = "Stock Transferred Allocated";

    // Production
    public const string Requisitions = "REQUISITIONS";
    public const string CreatePurchaseRequisitions = "Create Purchase Requisitions";
    public const string Products = "Products";
    public const string ProductSchedule = "Product Schedule";
    public const string StockTransferRequests = "Stock Transfer Requests";
    public const string WhitePlacebo = "White Placebo";

    // Quality Control
    public const string GoodsReceiptNote = "Goods Receipt Note (GRN)";
    public const string AnalyticalTestRequestProducts = "Analytical Test Request (Products)";
    public const string Testing = "Testing";
    public const string MaterialStp = "Material STP";
    public const string MaterialSpecification = "Material Specification";
    public const string MaterialArd = "Material ARD";
    public const string ProductStp = "Product STP";
    public const string ProductSpecification = "Product Specification";
    public const string ProductArd = "Product ARD";
    public const string RoutineTests = "Routine Tests";
    public const string RoutineSetup = "Routine Setup";
    public const string MicrobialRequirements = "Microbial Requirements";
    public const string WaterQuality = "Water Quality";
    public const string QualityCertificates = "Quality Certificates";

    // Quality Assurance
    public const string IssueBmr = "Issue BMR";
    public const string AnalyticalTestRequests = "Analytical Test Requests";
    public const string PendingApprovals = "Pending Approvals";
    public const string OosInvestigations = "OOS Investigations";
    public const string Verification = "Verification";
    public const string TransferApprovalRights = "Transfer Approval Rights";

    // Audit
    public const string QualityAudits = "Quality Audits";

    // Research & Development
    public const string RndProjects = "R&D Projects";
    public const string RndFormulations = "R&D Formulations";
    public const string RndFormulaBuilder = "R&D Formula Builder";
    public const string RndTrialBatches = "R&D Trial Batches";
    public const string RndTestRequests = "R&D Test Requests";
    public const string RndAnalyticalMethods = "R&D Analytical Methods";
    public const string RndStabilityStudies = "R&D Stability Studies";
    public const string RndTechnologyTransfers = "R&D Technology Transfers";
    public const string RndDocuments = "R&D Documents";
    public const string RndMaterials = "R&D Trial Materials";
    public const string RndDeviations = "R&D Deviations";
    public const string RndProductionDrafts = "R&D Production Drafts";

    // Finished Goods Warehouse
    public const string CustomerManagement = "Customer Management";
    public const string ProductionOrders = "Production Orders";
    public const string PackingList = "Packing List";
    public const string ProformaInvoice = "Proforma Invoice";
    public const string Invoice = "Invoice";
    public const string Allocations = "Allocations";
    public const string FinishedGoodsTransferNote = "Finished Goods Transfer Note";
    public const string ApprovedProducts = "Approved Products";

    // STORES
    public const string GeneralInventory = "General Inventory";
    public const string StoresReceivingArea = "Receiving Area";
    public const string StoresAvailableStocks = "Available Stocks";
    public const string StoresPurchaseRequisition = "Purchase Requisition";
    public const string StoresStockRequisition = "Stock Requisition";
    public const string StoresIssueStockRequisition = "Issue Stock Requisition";
    public const string StoresReturnMaterials = "Return Materials";
    public const string DamageMissingItems = "Damage / Missing Items";
    public const string VendorManagement = "Vendor Management";

    // Service and Store Procurement
    public const string PurchaseRequisitionSourcing = "Purchase Requisition Sourcing";
    public const string ServiceQuotationRequests = "Quotation Requests";
    public const string ServiceQuotationResponses = "Quotation Responses";
    public const string OpenMarketQuotationSheet = "Open Market Quotation Sheet";
    public const string ServicePriceComparison = "Price Comparison";
    public const string ServiceProformaRequests = "Proforma Requests";
    public const string ServiceProformaResponses = "Proforma Responses";
    public const string Memos = "Memos";
    public const string ServicePurchaseOrders = "Purchase Orders";
    public const string ServiceManagement = "Service Management";
    public const string JobRequests = "Job Requests";
    public const string JobOrders = "Job Orders";

    // Human Resources
    public const string EmployeeManagement = "Employee Management";
    public const string DepartmentEmployeeExport = "Department Employee Export";
    public const string DesignationManagement = "Designation Management";
    public const string StaffRequisition = "Staff Requisition";
    public const string LeaveManagement = "Leave Management";
    public const string LeaveTypeConfiguration = "Leave Type Configuration";
    public const string LeaveBalances = "Leave Balances";
    public const string MyLeave = "My Leave";
    public const string AttendanceReportUpload = "Attendance Report Upload";
    public const string AttendanceCorrections = "Attendance Corrections";
    public const string MyDetails = "My Details";
    public const string EmployeeDetailChanges = "Employee Detail Changes";
    public const string MyLoans = "My Loans";
    public const string StaffLoans = "Staff Loans";
    public const string StaffLoanRules = "Staff Loan Rules";
    public const string MedicalChecks = "Medical Checks";
    public const string MedicalCheckTypes = "Medical Check Types";
    public const string AttendanceSettings = "Attendance Settings";
    public const string ShiftScheduleReportUpload = "Shift Schedule Report Upload";
    public const string OvertimeManagement = "Overtime Management";
    public const string EmployeeCompensation = "Employee Compensation";
    public const string PayrollConfiguration = "Payroll Configuration";
    public const string PayrollManagement = "Payroll Management";
    public const string PerformanceCycleManagement = "Performance Cycle Management";
    public const string GoalManagement = "Goal Management";
    public const string PerformanceReviewManagement = "Performance Review Management";

    // IT SUPPORT
    public const string UserManagement = "Manage User Directory";
    public const string AuditTrail = "Audit Trail";
    public const string ManageRoles = "Manage Roles";
    public const string ManagePermissions = "Manage Permissions";
    public const string SupportTickets = "Support Tickets";

    // Settings
    public const string GeneralSettings = "General Settings";
    public const string ProductsCategory = "Product Category";
    public const string Procedures = "Procedures";
    public const string Site = "Site";
    public const string CountryAddress = "Address";
    public const string TermsOfPayment = "Terms of Payment";
    public const string DeliveryMode = "Delivery Mode";
    public const string Charges = "Charges";
    public const string Threshold = "Threshold";
    public const string CodeSettings = "CODE SETTINGS";
    public const string WorkflowBuilder = "Workflow Builder";
    public const string AlertsNotifications = "Alerts & Notifications";
    public const string Approvals = "Approvals";
    public const string DocumentReviews = "Document Reviews";
    public const string PendingReviews = "Pending Reviews";
    public const string RequisitionReviews = "Requisition Reviews";
    public const string SignatureSettings = "Signature Settings";
    public const string ChangePassword = "Change Password";

    // Inventory Management
    public const string Manufacturers = "Manufacturers";
    public const string Suppliers = "Suppliers";
    public const string Warehouses = "Warehouses";
    public const string Locations = "Locations";
    public const string Racks = "Racks";
    public const string Shelves = "Shelves";
    public const string Equipment = "Equipment";
    public const string QcEquipment = "QC Equipment";
    public const string InstrumentCalibration = "Instrument Calibration";
    public const string UnitOfMeasure = "Unit of Measure";

    // Organizational Structure
    public const string Departments = "Departments";
    public const string WorkingDays = "Working Days";
    public const string Holidays = "Holidays";
    public const string ShiftsType = "Shifts Type";
    public const string ShiftsSchedule = "Shifts Schedule";
    public const string ShiftCategory = "Shift Category";
    public const string WorkingHoursPolicy = "Working Hours Policy";
    public const string ShiftCrews = "Shift Crews";
    public const string ShiftPatterns = "Shift Patterns";
    public const string ShiftRosters = "Shift Rosters";
    public const string MyShifts = "My Shifts";
    public const string StaffTraining = "Staff Training";
    public const string EmploymentContracts = "Employment Contracts";
    public const string Leavers = "Leavers";
    public const string Recruitment = "Recruitment";
    public const string StaffCases = "Discipline and Grievance";
    public const string StaffingNeeds = "Staffing Needs";
    public const string ShiftHandovers = "Shift Handovers";
    public const string StepSigning = "Batch Step Signing";

    // Reports
    public const string Reports = "Reports";
    public const string SupplierReports = "Suppliers and Manufacturers Reports";
    public const string PurchasingReports = "Purchasing and Shipment Reports";
    public const string MaterialReports = "Material Reports";
    public const string ProductionReports = "Production and Batch Record Reports";
    public const string ProductReports = "Product and Finished Goods Reports";
    public const string GeneralStoreReports = "General Store Reports";
    public const string PeopleReports = "People Reports";
    public const string KpiReports = "KPI Reports";
}

/// <summary>Lists of report keys that several endpoints check together.</summary>
public static class ReportPermissions
{
    /// <summary>One key per report in the reports hub. Filter lookups that every report uses accept any of them.</summary>
    public static readonly IReadOnlyList<string> Hub =
    [
        PermissionKeys.CanViewApprovedManufacturerListReport,
        PermissionKeys.CanViewSupplierMappingSummaryReport,
        PermissionKeys.CanViewSupplierMappingDetailReport,
        PermissionKeys.CanViewPurchaseOrdersReport,
        PermissionKeys.CanViewInvoicedPurchaseOrdersReport,
        PermissionKeys.CanViewShipmentsReport,
        PermissionKeys.CanViewMaterialListReport,
        PermissionKeys.CanViewMaterialsPerDepartmentReport,
        PermissionKeys.CanViewMaterialStockSummaryReport,
        PermissionKeys.CanViewMaterialStockDetailReport,
        PermissionKeys.CanViewStockCountSheetReport,
        PermissionKeys.CanViewExpiredStockReport,
        PermissionKeys.CanViewInventoryValuationReport,
        PermissionKeys.CanViewMonthlyProductionScheduleReport,
        PermissionKeys.CanViewDailyProductionScheduleReport,
        PermissionKeys.CanViewProductReadinessReport,
        PermissionKeys.CanViewBmrIssuedReport,
        PermissionKeys.CanViewBmrIssuedByProductReport,
        PermissionKeys.CanViewStockIssuedReport,
        PermissionKeys.CanViewProductionMonthlyReport,
        PermissionKeys.CanViewProductionScheduleSummaryReport,
        PermissionKeys.CanViewProductionBatchValueReport,
        PermissionKeys.CanViewProductListReport,
        PermissionKeys.CanViewDepartmentProductListReport,
        PermissionKeys.CanViewProductStockSummaryReport,
        PermissionKeys.CanViewProductStockDetailReport,
        PermissionKeys.CanViewFinishedGoodsTransferSummaryReport,
        PermissionKeys.CanViewFinishedGoodsTransferDetailReport,
        PermissionKeys.CanViewFinishedGoodsTransferByDepartmentReport,
        PermissionKeys.CanViewInvoicedProductsReport,
        PermissionKeys.CanViewCustomerInvoicesReport,
        PermissionKeys.CanViewStoreItemsReport,
        PermissionKeys.CanViewStoreStockReport,
        PermissionKeys.CanViewVendorItemMappingSummaryReport,
        PermissionKeys.CanViewVendorItemMappingDetailReport,
        PermissionKeys.CanViewEmployeeMasterListReport,
        PermissionKeys.CanViewStaffGradeReport,
        PermissionKeys.CanViewStaffTotalReport,
        PermissionKeys.CanViewStaffGenderRatioReport,
        PermissionKeys.CanViewNewHiresAndExitsReport,
        PermissionKeys.CanViewStaffTurnoverReport,
        PermissionKeys.CanViewLeaveOverviewReport,
        PermissionKeys.CanViewDailyAttendanceReport,
        PermissionKeys.CanViewDepartmentAttendanceReport,
        PermissionKeys.CanViewAttendanceExceptionsReport,
        PermissionKeys.CanViewAttendanceHoursReport,
        PermissionKeys.CanViewAttendanceTrendReport,
    ];
}

public static class PermissionKeys
{
    /// <summary>Report an incident on the short page.</summary>
    public const string CanReportIncident = "CanReportIncident";
    /// <summary>Report an observation on the short page.</summary>
    public const string CanReportObservation = "CanReportObservation";
    /// <summary>See the reports they made and the actions and inspections given to them.</summary>
    public const string CanViewOwnEhsWork = "CanViewOwnEhsWork";
    /// <summary>Add a photo or document to an EHS record they may work on.</summary>
    public const string CanAddEhsFile = "CanAddEhsFile";
    /// <summary>Open a photo or document of an EHS record they may see.</summary>
    public const string CanViewEhsFile = "CanViewEhsFile";
    /// <summary>Remove a photo or document from an EHS record they may work on.</summary>
    public const string CanRemoveEhsFile = "CanRemoveEhsFile";
    /// <summary>See every incident, without who was hurt.</summary>
    public const string CanViewAllIncidents = "CanViewAllIncidents";
    /// <summary>See the incidents reported by people below them.</summary>
    public const string CanViewTeamIncidents = "CanViewTeamIncidents";
    /// <summary>Start on a reported incident and complete its details.</summary>
    public const string CanEditIncident = "CanEditIncident";
    /// <summary>Cancel an incident with a reason.</summary>
    public const string CanCancelIncident = "CanCancelIncident";
    /// <summary>Ask for an incident to be closed.</summary>
    public const string CanRequestIncidentClosure = "CanRequestIncidentClosure";
    /// <summary>Close an incident or return it.</summary>
    public const string CanCloseIncident = "CanCloseIncident";
    /// <summary>Open a closed incident again.</summary>
    public const string CanReopenIncident = "CanReopenIncident";
    /// <summary>Print an incident they may see. Injury details also need their own permission.</summary>
    public const string CanPrintIncident = "CanPrintIncident";
    /// <summary>See who was hurt, the injuries and the photos of them.</summary>
    public const string CanViewInjuryDetails = "CanViewInjuryDetails";
    /// <summary>Record who was hurt and the injuries.</summary>
    public const string CanEditInjuryDetails = "CanEditInjuryDetails";
    /// <summary>Record an incident in full, in seven steps. Needs the permission to see every incident.</summary>
    public const string CanRecordIncident = "CanRecordIncident";
    /// <summary>See what an incident cost, with the totals and their history.</summary>
    public const string CanViewIncidentCosts = "CanViewIncidentCosts";
    /// <summary>Add a cost to an incident. Needs the permission to see its costs.</summary>
    public const string CanCreateIncidentCost = "CanCreateIncidentCost";
    /// <summary>Change a cost of an incident. Needs the permission to see its costs.</summary>
    public const string CanEditIncidentCost = "CanEditIncidentCost";
    /// <summary>Remove a cost from an incident. Needs the permission to see its costs.</summary>
    public const string CanDeleteIncidentCost = "CanDeleteIncidentCost";
    /// <summary>Record an observation in full, in six steps. Needs the permission to see every observation.</summary>
    public const string CanRecordObservation = "CanRecordObservation";
    /// <summary>See every observation.</summary>
    public const string CanViewAllObservations = "CanViewAllObservations";
    /// <summary>See the observations reported by people below them.</summary>
    public const string CanViewTeamObservations = "CanViewTeamObservations";
    /// <summary>Start on a reported observation and complete its details.</summary>
    public const string CanEditObservation = "CanEditObservation";
    /// <summary>Cancel an observation with a reason.</summary>
    public const string CanCancelObservation = "CanCancelObservation";
    /// <summary>Ask for an observation to be closed.</summary>
    public const string CanRequestObservationClosure = "CanRequestObservationClosure";
    /// <summary>Close an observation or return it.</summary>
    public const string CanCloseObservation = "CanCloseObservation";
    /// <summary>Open a closed observation again.</summary>
    public const string CanReopenObservation = "CanReopenObservation";
    /// <summary>Print an observation they may see. Injury details also need their own permission.</summary>
    public const string CanPrintObservation = "CanPrintObservation";
    /// <summary>See every EHS inspection.</summary>
    public const string CanViewAllEhsInspections = "CanViewAllEhsInspections";
    /// <summary>See the EHS inspections given to people below them.</summary>
    public const string CanViewTeamEhsInspections = "CanViewTeamEhsInspections";
    /// <summary>Assign an EHS inspection.</summary>
    public const string CanCreateEhsInspection = "CanCreateEhsInspection";
    /// <summary>Change an EHS inspection that is not submitted.</summary>
    public const string CanEditEhsInspection = "CanEditEhsInspection";
    /// <summary>Cancel an EHS inspection with a reason.</summary>
    public const string CanCancelEhsInspection = "CanCancelEhsInspection";
    /// <summary>Return a submitted EHS inspection to the inspector.</summary>
    public const string CanReturnEhsInspection = "CanReturnEhsInspection";
    /// <summary>Ask for an EHS inspection to be closed.</summary>
    public const string CanRequestEhsInspectionClosure = "CanRequestEhsInspectionClosure";
    /// <summary>Close an EHS inspection or return it.</summary>
    public const string CanCloseEhsInspection = "CanCloseEhsInspection";
    /// <summary>Open a closed EHS inspection again.</summary>
    public const string CanReopenEhsInspection = "CanReopenEhsInspection";
    /// <summary>Print an EHS inspection they may see. Injury details also need their own permission.</summary>
    public const string CanPrintEhsInspection = "CanPrintEhsInspection";
    /// <summary>See every EHS audit.</summary>
    public const string CanViewAllEhsAudits = "CanViewAllEhsAudits";
    /// <summary>See the EHS audits led by people below them.</summary>
    public const string CanViewTeamEhsAudits = "CanViewTeamEhsAudits";
    /// <summary>Plan an EHS audit.</summary>
    public const string CanCreateEhsAudit = "CanCreateEhsAudit";
    /// <summary>Change an EHS audit that is not submitted.</summary>
    public const string CanEditEhsAudit = "CanEditEhsAudit";
    /// <summary>Cancel an EHS audit with a reason.</summary>
    public const string CanCancelEhsAudit = "CanCancelEhsAudit";
    /// <summary>Return a submitted EHS audit to its auditors.</summary>
    public const string CanReturnEhsAudit = "CanReturnEhsAudit";
    /// <summary>Ask for an EHS audit to be closed.</summary>
    public const string CanRequestEhsAuditClosure = "CanRequestEhsAuditClosure";
    /// <summary>Close an EHS audit or return it.</summary>
    public const string CanCloseEhsAudit = "CanCloseEhsAudit";
    /// <summary>Open a closed EHS audit again.</summary>
    public const string CanReopenEhsAudit = "CanReopenEhsAudit";
    /// <summary>Print an EHS audit they may see. Injury details also need their own permission.</summary>
    public const string CanPrintEhsAudit = "CanPrintEhsAudit";
    /// <summary>See the regulations with their checks, files and history.</summary>
    public const string CanViewEhsRegulations = "CanViewEhsRegulations";
    /// <summary>Add a regulation.</summary>
    public const string CanCreateEhsRegulation = "CanCreateEhsRegulation";
    /// <summary>Change a regulation, end it or put it back in force.</summary>
    public const string CanEditEhsRegulation = "CanEditEhsRegulation";
    /// <summary>Delete a regulation nothing belongs to.</summary>
    public const string CanDeleteEhsRegulation = "CanDeleteEhsRegulation";
    /// <summary>Record whether a regulation is met.</summary>
    public const string CanAssessEhsRegulation = "CanAssessEhsRegulation";
    /// <summary>See the company's licences and permits with their terms, files and history.</summary>
    public const string CanViewEhsLicences = "CanViewEhsLicences";
    /// <summary>Add a licence or permit.</summary>
    public const string CanCreateEhsLicence = "CanCreateEhsLicence";
    /// <summary>Change a licence, end it or mark it as needed again.</summary>
    public const string CanEditEhsLicence = "CanEditEhsLicence";
    /// <summary>Delete a licence nothing belongs to.</summary>
    public const string CanDeleteEhsLicence = "CanDeleteEhsLicence";
    /// <summary>Record a term of a licence, or that its renewal was applied for.</summary>
    public const string CanRenewEhsLicence = "CanRenewEhsLicence";
    /// <summary>Withdraw a wrong term of a licence.</summary>
    public const string CanWithdrawEhsLicenceTerm = "CanWithdrawEhsLicenceTerm";
    /// <summary>See the safety certificates of all employees.</summary>
    public const string CanViewSafetyCertificates = "CanViewSafetyCertificates";
    /// <summary>Record a safety certificate for employees and add its document.</summary>
    public const string CanRecordSafetyCertificate = "CanRecordSafetyCertificate";
    /// <summary>Withdraw a safety certificate with a reason.</summary>
    public const string CanWithdrawSafetyCertificate = "CanWithdrawSafetyCertificate";
    /// <summary>Add a finding to a report or inspection.</summary>
    public const string CanCreateEhsFinding = "CanCreateEhsFinding";
    /// <summary>Change a finding.</summary>
    public const string CanEditEhsFinding = "CanEditEhsFinding";
    /// <summary>Delete a finding without actions.</summary>
    public const string CanDeleteEhsFinding = "CanDeleteEhsFinding";
    /// <summary>See every EHS action.</summary>
    public const string CanViewAllEhsActions = "CanViewAllEhsActions";
    /// <summary>See the EHS actions given to people below them.</summary>
    public const string CanViewTeamEhsActions = "CanViewTeamEhsActions";
    /// <summary>Give somebody an EHS action.</summary>
    public const string CanCreateEhsAction = "CanCreateEhsAction";
    /// <summary>Change an EHS action, its person or its due date.</summary>
    public const string CanEditEhsAction = "CanEditEhsAction";
    /// <summary>Check a finished EHS action and close or return it.</summary>
    public const string CanCloseEhsAction = "CanCloseEhsAction";
    /// <summary>Cancel an EHS action with a reason.</summary>
    public const string CanCancelEhsAction = "CanCancelEhsAction";
    /// <summary>See the EHS checklists.</summary>
    public const string CanViewEhsChecklists = "CanViewEhsChecklists";
    /// <summary>Make an EHS checklist.</summary>
    public const string CanCreateEhsChecklist = "CanCreateEhsChecklist";
    /// <summary>Change an EHS checklist.</summary>
    public const string CanEditEhsChecklist = "CanEditEhsChecklist";
    /// <summary>Delete an EHS checklist.</summary>
    public const string CanDeleteEhsChecklist = "CanDeleteEhsChecklist";
    /// <summary>See the EHS lists, such as incident types.</summary>
    public const string CanViewEhsLists = "CanViewEhsLists";
    /// <summary>Add a choice to an EHS list.</summary>
    public const string CanCreateEhsListItem = "CanCreateEhsListItem";
    /// <summary>Rename, order or switch off a choice in an EHS list.</summary>
    public const string CanEditEhsListItem = "CanEditEhsListItem";
    /// <summary>Delete an EHS list choice that was never used.</summary>
    public const string CanDeleteEhsListItem = "CanDeleteEhsListItem";
    /// <summary>See the EHS rules.</summary>
    public const string CanViewEhsRules = "CanViewEhsRules";
    /// <summary>Change the EHS rules.</summary>
    public const string CanEditEhsRules = "CanEditEhsRules";
    /// <summary>See the hours worked that injury rates divide by.</summary>
    public const string CanViewEhsHours = "CanViewEhsHours";
    /// <summary>Record or correct the hours worked at a site in a month.</summary>
    public const string CanRecordEhsHours = "CanRecordEhsHours";
    /// <summary>Correct the manufacture date, expiry date, and GRN reference of migrated stock.</summary>
    public const string CanUpdateMigrationBatchDetails = "CanUpdateMigrationBatchDetails";
    public const string CanUpdateMigrationRetestDate = "CanUpdateMigrationRetestDate";
    // Warehouse and sourcing tasks no page offers yet; granted to nobody (permissions audit phase 4).
    /// <summary>Create an arrival location.</summary>
    public const string CanCreateArrivalLocation = "CanCreateArrivalLocation";
    /// <summary>Change an arrival location.</summary>
    public const string CanEditArrivalLocation = "CanEditArrivalLocation";
    /// <summary>Confirm that distributed material has arrived.</summary>
    public const string CanConfirmMaterialArrival = "CanConfirmMaterialArrival";
    /// <summary>Create a material batch by hand.</summary>
    public const string CanCreateMaterialBatch = "CanCreateMaterialBatch";
    /// <summary>Import material batches from a file.</summary>
    public const string CanImportMaterialBatches = "CanImportMaterialBatches";
    /// <summary>Move a material batch between locations (legacy move).</summary>
    public const string CanMoveMaterialBatch = "CanMoveMaterialBatch";
    /// <summary>Consume material at a location.</summary>
    public const string CanConsumeMaterialAtLocation = "CanConsumeMaterialAtLocation";
    /// <summary>Change a material batch status.</summary>
    public const string CanChangeMaterialBatchStatus = "CanChangeMaterialBatchStatus";
    /// <summary>Request a retest of a material batch.</summary>
    public const string CanRequestMaterialBatchRetest = "CanRequestMaterialBatchRetest";
    /// <summary>Complete a material batch retest.</summary>
    public const string CanCompleteMaterialBatchRetest = "CanCompleteMaterialBatchRetest";
    /// <summary>Run the stock inconsistency repair.</summary>
    public const string CanFixStockInconsistencies = "CanFixStockInconsistencies";
    /// <summary>Change a source requisition.</summary>
    public const string CanEditSourceRequisition = "CanEditSourceRequisition";
    /// <summary>Delete a source requisition.</summary>
    public const string CanDeleteSourceRequisition = "CanDeleteSourceRequisition";
    // QC/QA tasks no page offers yet; granted to nobody (permissions audit phase 4).
    /// <summary>Change an analytical test request.</summary>
    public const string CanEditAnalyticalTestRequest = "CanEditAnalyticalTestRequest";
    /// <summary>Change the status of an analytical test request.</summary>
    public const string CanChangeAnalyticalTestRequestStatus = "CanChangeAnalyticalTestRequestStatus";
    /// <summary>Delete an analytical test request.</summary>
    public const string CanDeleteAnalyticalTestRequest = "CanDeleteAnalyticalTestRequest";
    /// <summary>Create a uniformity-of-weight record.</summary>
    public const string CanCreateUniformityOfWeight = "CanCreateUniformityOfWeight";
    /// <summary>Change a uniformity-of-weight record.</summary>
    public const string CanEditUniformityOfWeight = "CanEditUniformityOfWeight";
    /// <summary>Delete a uniformity-of-weight record.</summary>
    public const string CanDeleteUniformityOfWeight = "CanDeleteUniformityOfWeight";
    /// <summary>Submit uniformity-of-weight results.</summary>
    public const string CanSubmitUniformityOfWeight = "CanSubmitUniformityOfWeight";
    // Production work orders: no page offers them yet; granted to nobody (permissions audit phase 4).
    /// <summary>Create a production work order.</summary>
    public const string CanCreateWorkOrder = "CanCreateWorkOrder";
    /// <summary>Change a production work order.</summary>
    public const string CanEditWorkOrder = "CanEditWorkOrder";
    /// <summary>Delete a production work order.</summary>
    public const string CanDeleteWorkOrder = "CanDeleteWorkOrder";
    // Reference lists, uploads and invoices no page offers yet; granted to nobody (permissions audit phase 4).
    /// <summary>Create, change or delete items in reference lists no settings page manages (currencies, package types, market types, instruments, reagents, warehouse location names, shipment discrepancy types).</summary>
    public const string CanManageOtherCollectionTypes = "CanManageOtherCollectionTypes";
    /// <summary>Import equipment from a file.</summary>
    public const string CanUploadEquipment = "CanUploadEquipment";
    /// <summary>Import product stock from a file.</summary>
    public const string CanUploadProductStock = "CanUploadProductStock";
    /// <summary>Create or change a purchase order invoice.</summary>
    public const string CanCreatePurchaseOrderInvoice = "CanCreatePurchaseOrderInvoice";
    /// <summary>Delete a purchase order invoice.</summary>
    public const string CanDeletePurchaseOrderInvoice = "CanDeletePurchaseOrderInvoice";
    // Store item GRNs: no page offers them yet; granted to nobody (permissions audit phase 4).
    /// <summary>Create a store item goods received note.</summary>
    public const string CanCreateItemGrn = "CanCreateItemGrn";
    /// <summary>Change a store item goods received note.</summary>
    public const string CanEditItemGrn = "CanEditItemGrn";
    /// <summary>Delete a store item goods received note.</summary>
    public const string CanDeleteItemGrn = "CanDeleteItemGrn";
    // Dashboards: one key each (permissions audit phase 4).
    /// <summary>View the HR dashboard.</summary>
    public const string CanViewHrDashboard = "CanViewHrDashboard";
    /// <summary>View the HR executive summary.</summary>
    public const string CanViewHrExecutiveSummary = "CanViewHrExecutiveSummary";
    /// <summary>View the production health dashboard.</summary>
    public const string CanViewProductionHealthDashboard = "CanViewProductionHealthDashboard";
    /// <summary>View the FGTN dashboard.</summary>
    public const string CanViewFgtnDashboard = "CanViewFgtnDashboard";
    /// <summary>View the warehouse dashboard.</summary>
    public const string CanViewWarehouseDashboard = "CanViewWarehouseDashboard";
    /// <summary>View the inventory command centre.</summary>
    public const string CanViewInventoryCommandCenter = "CanViewInventoryCommandCenter";
    /// <summary>View the logistics dashboard.</summary>
    public const string CanViewLogisticsDashboard = "CanViewLogisticsDashboard";
    /// <summary>View the procurement dashboard.</summary>
    public const string CanViewProcurementDashboard = "CanViewProcurementDashboard";
    /// <summary>View the QC dashboard.</summary>
    public const string CanViewQcDashboard = "CanViewQcDashboard";
    /// <summary>View the QA dashboard.</summary>
    public const string CanViewQaDashboard = "CanViewQaDashboard";
    /// <summary>View the services dashboard.</summary>
    public const string CanViewServicesDashboard = "CanViewServicesDashboard";
    /// <summary>View the stores dashboard.</summary>
    public const string CanViewStoresDashboard = "CanViewStoresDashboard";
    // Products: one key per task and section, per context (permissions audit phase 2).
    /// <summary>View the Production product list.</summary>
    public const string CanViewProductionProducts = "CanViewProductionProducts";
    /// <summary>Import products from a spreadsheet.</summary>
    public const string CanImportProductionProducts = "CanImportProductionProducts";
    /// <summary>Export the product list.</summary>
    public const string CanExportProductionProducts = "CanExportProductionProducts";
    /// <summary>View a product's general information.</summary>
    public const string CanViewProductionProductInfo = "CanViewProductionProductInfo";
    /// <summary>Create a product.</summary>
    public const string CanCreateProductionProduct = "CanCreateProductionProduct";
    /// <summary>Edit a product's general information.</summary>
    public const string CanEditProductionProductInfo = "CanEditProductionProductInfo";
    /// <summary>Delete a product.</summary>
    public const string CanDeleteProductionProduct = "CanDeleteProductionProduct";
    /// <summary>View a product's bill of materials.</summary>
    public const string CanViewProductionProductBom = "CanViewProductionProductBom";
    /// <summary>Add materials to a bill of materials.</summary>
    public const string CanAddProductionProductBom = "CanAddProductionProductBom";
    /// <summary>Edit bill of materials lines.</summary>
    public const string CanEditProductionProductBom = "CanEditProductionProductBom";
    /// <summary>Remove bill of materials lines or a bill of materials.</summary>
    public const string CanDeleteProductionProductBom = "CanDeleteProductionProductBom";
    /// <summary>Archive the active bill of materials.</summary>
    public const string CanArchiveProductionProductBom = "CanArchiveProductionProductBom";
    /// <summary>Import bills of materials.</summary>
    public const string CanImportProductionProductBom = "CanImportProductionProductBom";
    /// <summary>View a product's packing materials.</summary>
    public const string CanViewProductionProductPackingMaterials = "CanViewProductionProductPackingMaterials";
    /// <summary>Add packing materials.</summary>
    public const string CanAddProductionProductPackingMaterials = "CanAddProductionProductPackingMaterials";
    /// <summary>Edit packing materials.</summary>
    public const string CanEditProductionProductPackingMaterials = "CanEditProductionProductPackingMaterials";
    /// <summary>Remove packing materials.</summary>
    public const string CanDeleteProductionProductPackingMaterials = "CanDeleteProductionProductPackingMaterials";
    /// <summary>Import packing materials.</summary>
    public const string CanImportProductionProductPackingMaterials = "CanImportProductionProductPackingMaterials";
    /// <summary>View packing styles.</summary>
    public const string CanViewProductionProductPackingStyles = "CanViewProductionProductPackingStyles";
    /// <summary>Add packing styles.</summary>
    public const string CanAddProductionProductPackingStyles = "CanAddProductionProductPackingStyles";
    /// <summary>Edit packing styles.</summary>
    public const string CanEditProductionProductPackingStyles = "CanEditProductionProductPackingStyles";
    /// <summary>View packing style revisions on the Production product page.</summary>
    public const string CanViewProductionProductPackingStyleHistory = "CanViewProductionProductPackingStyleHistory";
    /// <summary>Remove packing styles.</summary>
    public const string CanDeleteProductionProductPackingStyles = "CanDeleteProductionProductPackingStyles";
    /// <summary>View the packing order.</summary>
    public const string CanViewProductionProductPackingOrder = "CanViewProductionProductPackingOrder";
    /// <summary>Edit the packing order.</summary>
    public const string CanEditProductionProductPackingOrder = "CanEditProductionProductPackingOrder";
    /// <summary>View the production procedure.</summary>
    public const string CanViewProductionProductProcedure = "CanViewProductionProductProcedure";
    /// <summary>Add procedure steps.</summary>
    public const string CanAddProductionProductProcedure = "CanAddProductionProductProcedure";
    /// <summary>Edit procedure steps.</summary>
    public const string CanEditProductionProductProcedure = "CanEditProductionProductProcedure";
    /// <summary>Remove procedure steps.</summary>
    public const string CanDeleteProductionProductProcedure = "CanDeleteProductionProductProcedure";
    /// <summary>View the product specification on the product.</summary>
    public const string CanViewProductionProductSpecifications = "CanViewProductionProductSpecifications";
    /// <summary>View the product STPs on the product.</summary>
    public const string CanViewProductionProductStps = "CanViewProductionProductStps";
    /// <summary>View the product ARDs on the product.</summary>
    public const string CanViewProductionProductArds = "CanViewProductionProductArds";
    /// <summary>Print a product.</summary>
    public const string CanPrintProductionProduct = "CanPrintProductionProduct";
    /// <summary>View the approved vendor (manufacturer) list and its revisions.</summary>
    public const string CanViewApprovedVendorList = "CanViewApprovedVendorList";
    /// <summary>Prepare the first approved vendor list.</summary>
    public const string CanCreateApprovedVendorList = "CanCreateApprovedVendorList";
    /// <summary>Save an approved vendor list draft's header and lines.</summary>
    public const string CanEditApprovedVendorListDraft = "CanEditApprovedVendorListDraft";
    /// <summary>Submit an approved vendor list draft: it becomes the fixed version and goes for review.</summary>
    public const string CanSubmitApprovedVendorList = "CanSubmitApprovedVendorList";
    /// <summary>Correct a vendor list in review or submit a correction of the current approved list for review.</summary>
    public const string CanEditApprovedVendorList = "CanEditApprovedVendorList";
    /// <summary>Delete an approved vendor list revision in any status while retaining its history.</summary>
    public const string CanDeleteApprovedVendorList = "CanDeleteApprovedVendorList";
    /// <summary>Prepare a new revision of the current approved vendor list.</summary>
    public const string CanReviseApprovedVendorList = "CanReviseApprovedVendorList";
    /// <summary>Check an approved vendor list: confirm its review, which sends it for approval.</summary>
    public const string CanReviewApprovedVendorList = "CanReviewApprovedVendorList";
    /// <summary>Return an approved vendor list in review to its preparer for correction.</summary>
    public const string CanReturnApprovedVendorList = "CanReturnApprovedVendorList";
    /// <summary>Approve an approved vendor list at the caller's approval stage.</summary>
    public const string CanApproveApprovedVendorList = "CanApproveApprovedVendorList";
    /// <summary>Reject an approved vendor list at the caller's approval stage.</summary>
    public const string CanRejectApprovedVendorList = "CanRejectApprovedVendorList";
    /// <summary>Print an approved vendor list.</summary>
    public const string CanPrintApprovedVendorList = "CanPrintApprovedVendorList";
    /// <summary>See which suppliers and manufacturers the current approved vendor list allows for materials, on procurement screens.</summary>
    public const string CanViewApprovedVendorEligibility = "CanViewApprovedVendorEligibility";
    /// <summary>View raw material STP revisions and their structured content.</summary>
    public const string CanViewRawMaterialStpRevisions = "CanViewRawMaterialStpRevisions";
    /// <summary>Start the first structured revision of a raw material STP number, blank or from an import.</summary>
    public const string CanCreateRawMaterialStpRevision = "CanCreateRawMaterialStpRevision";
    /// <summary>Read a Word raw material STP into an import proposal (nothing is saved).</summary>
    public const string CanImportRawMaterialStpRevision = "CanImportRawMaterialStpRevision";
    /// <summary>Save a raw material STP revision draft.</summary>
    public const string CanEditRawMaterialStpRevisionDraft = "CanEditRawMaterialStpRevisionDraft";
    /// <summary>Submit a raw material STP revision draft for review.</summary>
    public const string CanSubmitRawMaterialStpRevision = "CanSubmitRawMaterialStpRevision";
    /// <summary>Correct a raw material STP revision while it is in review, and send a returned one back for review.</summary>
    public const string CanEditRawMaterialStpRevision = "CanEditRawMaterialStpRevision";
    /// <summary>Start a new revision of the approved raw material STP revision.</summary>
    public const string CanReviseRawMaterialStpRevision = "CanReviseRawMaterialStpRevision";
    /// <summary>Check a raw material STP revision: confirm its review, which sends it for approval.</summary>
    public const string CanReviewRawMaterialStpRevision = "CanReviewRawMaterialStpRevision";
    /// <summary>Return a raw material STP revision in review to its preparer for correction.</summary>
    public const string CanReturnRawMaterialStpRevision = "CanReturnRawMaterialStpRevision";
    /// <summary>Approve a raw material STP revision at the caller's approval stage.</summary>
    public const string CanApproveRawMaterialStpRevision = "CanApproveRawMaterialStpRevision";
    /// <summary>Reject a raw material STP revision at the caller's approval stage.</summary>
    public const string CanRejectRawMaterialStpRevision = "CanRejectRawMaterialStpRevision";
    /// <summary>Delete a raw material STP revision in any status while retaining its history.</summary>
    public const string CanDeleteRawMaterialStpRevision = "CanDeleteRawMaterialStpRevision";
    /// <summary>View packaging material STP revisions and their structured content.</summary>
    public const string CanViewPackagingMaterialStpRevisions = "CanViewPackagingMaterialStpRevisions";
    /// <summary>Start the first structured revision of a packaging material STP number, blank or from an import.</summary>
    public const string CanCreatePackagingMaterialStpRevision = "CanCreatePackagingMaterialStpRevision";
    /// <summary>Read a Word packaging material STP into an import proposal (nothing is saved).</summary>
    public const string CanImportPackagingMaterialStpRevision = "CanImportPackagingMaterialStpRevision";
    /// <summary>Save a packaging material STP revision draft.</summary>
    public const string CanEditPackagingMaterialStpRevisionDraft = "CanEditPackagingMaterialStpRevisionDraft";
    /// <summary>Submit a packaging material STP revision draft for review.</summary>
    public const string CanSubmitPackagingMaterialStpRevision = "CanSubmitPackagingMaterialStpRevision";
    /// <summary>Correct a packaging material STP revision while it is in review, and send a returned one back for review.</summary>
    public const string CanEditPackagingMaterialStpRevision = "CanEditPackagingMaterialStpRevision";
    /// <summary>Start a new revision of the approved packaging material STP revision.</summary>
    public const string CanRevisePackagingMaterialStpRevision = "CanRevisePackagingMaterialStpRevision";
    /// <summary>Check a packaging material STP revision: confirm its review, which sends it for approval.</summary>
    public const string CanReviewPackagingMaterialStpRevision = "CanReviewPackagingMaterialStpRevision";
    /// <summary>Return a packaging material STP revision in review to its preparer for correction.</summary>
    public const string CanReturnPackagingMaterialStpRevision = "CanReturnPackagingMaterialStpRevision";
    /// <summary>Approve a packaging material STP revision at the caller's approval stage.</summary>
    public const string CanApprovePackagingMaterialStpRevision = "CanApprovePackagingMaterialStpRevision";
    /// <summary>Reject a packaging material STP revision at the caller's approval stage.</summary>
    public const string CanRejectPackagingMaterialStpRevision = "CanRejectPackagingMaterialStpRevision";
    /// <summary>Delete a packaging material STP revision in any status while retaining its history.</summary>
    public const string CanDeletePackagingMaterialStpRevision = "CanDeletePackagingMaterialStpRevision";
    /// <summary>View product STP revisions and their structured content.</summary>
    public const string CanViewProductStpRevisions = "CanViewProductStpRevisions";
    /// <summary>Start the first structured revision of a product STP number, blank or from an import.</summary>
    public const string CanCreateProductStpRevision = "CanCreateProductStpRevision";
    /// <summary>Read a Word product STP into an import proposal (nothing is saved).</summary>
    public const string CanImportProductStpRevision = "CanImportProductStpRevision";
    /// <summary>Save a product STP revision draft.</summary>
    public const string CanEditProductStpRevisionDraft = "CanEditProductStpRevisionDraft";
    /// <summary>Submit a product STP revision draft for review.</summary>
    public const string CanSubmitProductStpRevision = "CanSubmitProductStpRevision";
    /// <summary>Correct a product STP revision while it is in review, and send a returned one back for review.</summary>
    public const string CanEditProductStpRevision = "CanEditProductStpRevision";
    /// <summary>Start a new revision of the approved product STP revision.</summary>
    public const string CanReviseProductStpRevision = "CanReviseProductStpRevision";
    /// <summary>Check a product STP revision: confirm its review, which sends it for approval.</summary>
    public const string CanReviewProductStpRevision = "CanReviewProductStpRevision";
    /// <summary>Return a product STP revision in review to its preparer for correction.</summary>
    public const string CanReturnProductStpRevision = "CanReturnProductStpRevision";
    /// <summary>Approve a product STP revision at the caller's approval stage.</summary>
    public const string CanApproveProductStpRevision = "CanApproveProductStpRevision";
    /// <summary>Reject a product STP revision at the caller's approval stage.</summary>
    public const string CanRejectProductStpRevision = "CanRejectProductStpRevision";
    /// <summary>Delete a product STP revision in any status while retaining its history.</summary>
    public const string CanDeleteProductStpRevision = "CanDeleteProductStpRevision";
    /// <summary>Download a raw material STP revision as its Word file (the approved file, byte for byte, once approved).</summary>
    public const string CanExportRawMaterialStpRevision = "CanExportRawMaterialStpRevision";
    /// <summary>Print a raw material STP revision.</summary>
    public const string CanPrintRawMaterialStpRevision = "CanPrintRawMaterialStpRevision";
    /// <summary>Download a packaging material STP revision as its Word file (the approved file, byte for byte, once approved).</summary>
    public const string CanExportPackagingMaterialStpRevision = "CanExportPackagingMaterialStpRevision";
    /// <summary>Print a packaging material STP revision.</summary>
    public const string CanPrintPackagingMaterialStpRevision = "CanPrintPackagingMaterialStpRevision";
    /// <summary>Download a product STP revision as its Word file (the approved file, byte for byte, once approved).</summary>
    public const string CanExportProductStpRevision = "CanExportProductStpRevision";
    /// <summary>Print a product STP revision.</summary>
    public const string CanPrintProductStpRevision = "CanPrintProductStpRevision";
    /// <summary>View the QA product list.</summary>
    public const string CanViewQaProducts = "CanViewQaProducts";
    /// <summary>View a product's general information in QA.</summary>
    public const string CanViewQaProductInfo = "CanViewQaProductInfo";
    /// <summary>Edit a product's general information in QA.</summary>
    public const string CanEditQaProductInfo = "CanEditQaProductInfo";
    /// <summary>View the bill of materials in QA.</summary>
    public const string CanViewQaProductBom = "CanViewQaProductBom";
    /// <summary>Add bill of materials lines in QA.</summary>
    public const string CanAddQaProductBom = "CanAddQaProductBom";
    /// <summary>Edit bill of materials lines in QA.</summary>
    public const string CanEditQaProductBom = "CanEditQaProductBom";
    /// <summary>Remove bill of materials lines in QA.</summary>
    public const string CanDeleteQaProductBom = "CanDeleteQaProductBom";
    /// <summary>Archive the active bill of materials in QA.</summary>
    public const string CanArchiveQaProductBom = "CanArchiveQaProductBom";
    /// <summary>View packing materials in QA.</summary>
    public const string CanViewQaProductPackingMaterials = "CanViewQaProductPackingMaterials";
    /// <summary>Add packing materials in QA.</summary>
    public const string CanAddQaProductPackingMaterials = "CanAddQaProductPackingMaterials";
    /// <summary>Edit packing materials in QA.</summary>
    public const string CanEditQaProductPackingMaterials = "CanEditQaProductPackingMaterials";
    /// <summary>Remove packing materials in QA.</summary>
    public const string CanDeleteQaProductPackingMaterials = "CanDeleteQaProductPackingMaterials";
    /// <summary>View packing styles in QA.</summary>
    public const string CanViewQaProductPackingStyles = "CanViewQaProductPackingStyles";
    /// <summary>Add packing styles in QA.</summary>
    public const string CanAddQaProductPackingStyles = "CanAddQaProductPackingStyles";
    /// <summary>Edit packing styles in QA.</summary>
    public const string CanEditQaProductPackingStyles = "CanEditQaProductPackingStyles";
    /// <summary>View packing style revisions on the QA product page.</summary>
    public const string CanViewQaProductPackingStyleHistory = "CanViewQaProductPackingStyleHistory";
    /// <summary>View the tests a product must pass before QA may release a batch, and the history of that list.</summary>
    public const string CanViewProductReleaseTests = "CanViewProductReleaseTests";
    /// <summary>Change the tests a product must pass before QA may release a batch.</summary>
    public const string CanEditProductReleaseTests = "CanEditProductReleaseTests";
    /// <summary>Remove packing styles in QA.</summary>
    public const string CanDeleteQaProductPackingStyles = "CanDeleteQaProductPackingStyles";
    /// <summary>View the packing order in QA.</summary>
    public const string CanViewQaProductPackingOrder = "CanViewQaProductPackingOrder";
    /// <summary>Edit the packing order in QA.</summary>
    public const string CanEditQaProductPackingOrder = "CanEditQaProductPackingOrder";
    /// <summary>View the procedure in QA.</summary>
    public const string CanViewQaProductProcedure = "CanViewQaProductProcedure";
    /// <summary>Add procedure steps in QA.</summary>
    public const string CanAddQaProductProcedure = "CanAddQaProductProcedure";
    /// <summary>Edit procedure steps in QA.</summary>
    public const string CanEditQaProductProcedure = "CanEditQaProductProcedure";
    /// <summary>Remove procedure steps in QA.</summary>
    public const string CanDeleteQaProductProcedure = "CanDeleteQaProductProcedure";
    /// <summary>View the product specification in QA.</summary>
    public const string CanViewQaProductSpecifications = "CanViewQaProductSpecifications";
    /// <summary>View the product ARDs in QA.</summary>
    public const string CanViewQaProductArds = "CanViewQaProductArds";
    /// <summary>View the product STPs in QA.</summary>
    public const string CanViewQaProductStps = "CanViewQaProductStps";
    /// <summary>View the finished goods product list.</summary>
    public const string CanViewFgProducts = "CanViewFgProducts";
    /// <summary>Release a material batch whose QC analysis is complete (PUT material/batch/{id}/approve).</summary>
    public const string CanApproveMaterialBatch = "CanApproveMaterialBatch";
    /// <summary>Ask for a product analytical test request to be retested.</summary>
    public const string CanRequestRetestProductTest = "CanRequestRetestProductTest";
    /// <summary>Complete a product analytical test request retest.</summary>
    public const string CanCompleteRetestProductTest = "CanCompleteRetestProductTest";
    public const string CanViewProductionScheduleMaterialForecast = "CanViewProductionScheduleMaterialForecast";
    public const string CanViewOpeningBalances = "CanViewOpeningBalances";
    public const string CanUploadOpeningBalances = "CanUploadOpeningBalances";
    public const string CanCorrectOpeningBalances = "CanCorrectOpeningBalances";
    public const string CanApproveOpeningBalances = "CanApproveOpeningBalances";
    /// <summary>Consolidate an unused approved raw-material migration top-up into its matching lot.</summary>
    public const string CanConsolidateRawMaterialTopUps = "CanConsolidateRawMaterialTopUps";
    /// <summary>Consolidate an unused approved packaging-material migration top-up into its matching lot.</summary>
    public const string CanConsolidatePackagingMaterialTopUps = "CanConsolidatePackagingMaterialTopUps";
    // Procurement
    public const string CanViewPurchaseRequisitions = "CanViewPurchaseRequisitions";
    public const string CanSourcePurchaseRequisition = "CanSourcePurchaseRequisition";
    public const string CanViewForeignQuotation = "CanViewForeignQuotation";
    public const string CanSendForeignQuotationRequest = "CanSendForeignQuotationRequest";
    public const string CanViewLocalQuotation = "CanViewLocalQuotation";
    public const string CanSendLocalQuotationRequest = "CanSendLocalQuotationRequest";
    public const string CanViewForeignQuotationResponse = "CanViewForeignQuotationResponse";
    public const string CanSendForeignQuotationResponse = "CanSendForeignQuotationResponse";
    public const string CanViewLocalQuotationResponse = "CanViewLocalQuotationResponse";
    public const string CanSendLocalQuotationResponse = "CanSendLocalQuotationResponse";
    public const string CanViewForeignVendorPricing = "CanViewForeignVendorPricing";
    public const string CanApplyChangesForForeignVendorPricingSelection =
        "CanApplyChangesForForeignVendorPricingSelection";
    public const string CanViewLocalVendorPricing = "CanViewLocalVendorPricing";
    public const string CanApplyChangesForLocalVendorPricingSelection =
        "CanApplyChangesForLocalVendorPricingSelection";
    public const string CanViewForeignProformaRequest = "CanViewForeignProformaRequest";
    public const string CanSendForeignProformaRequest = "CanSendForeignProformaRequest";
    public const string CanViewLocalProformaRequest = "CanViewLocalProformaRequest";
    public const string CanSendLocalProformaRequest = "CanSendLocalProformaRequest";
    public const string CanViewForeignProformaInvoiceSubmissions =
        "CanViewForeignProformaInvoiceSubmissions";
    public const string CanSendForeignProformaInvoice = "CanSendForeignProformaInvoice";
    public const string CanViewLocalProformaInvoiceSubmissions =
        "CanViewLocalProformaInvoiceSubmissions";
    public const string CanSendLocalProformaInvoice = "CanSendLocalProformaInvoice";
    public const string CanViewForeignPurchaseOrder = "CanViewForeignPurchaseOrder";
    public const string CanViewApprovedForeignPurchaseOrder = "CanViewApprovedForeignPurchaseOrder";
    public const string CanCreateForeignPurchaseOrder = "CanCreateForeignPurchaseOrder";
    public const string CanViewLocalPurchaseOrder = "CanViewLocalPurchaseOrder";
    public const string CanViewApprovedLocalPurchaseOrder = "CanViewApprovedLocalPurchaseOrder";
    public const string CanCreateLocalPurchaseOrder = "CanCreateLocalPurchaseOrder";
    public const string CanCheckForeignPurchaseOrder = "CanCheckForeignPurchaseOrder";
    public const string CanCheckLocalPurchaseOrder = "CanCheckLocalPurchaseOrder";
    public const string CanSendForeignPurchaseOrder = "CanSendForeignPurchaseOrder";
    public const string CanSendApprovedForeignPurchaseOrder = "CanSendApprovedForeignPurchaseOrder";
    public const string CanSendLocalPurchaseOrder = "CanSendLocalPurchaseOrder";
    public const string CanSendApprovedLocalPurchaseOrder = "CanSendApprovedLocalPurchaseOrder";
    public const string CanReviseForeignPurchaseOrder = "CanReviseForeignPurchaseOrder";
    public const string CanDeleteForeignPurchaseOrderItem = "CanDeleteForeignPurchaseOrderItem";
    public const string CanReAssignForeignPurchaseOrderItem = "CanReAssignForeignPurchaseOrderItem";
    public const string CanChangeSupplySourceForeignPurchaseOrderItem =
        "CanChangeSupplySourceForeignPurchaseOrderItem";
    public const string CanReviseLocalPurchaseOrder = "CanReviseLocalPurchaseOrder";
    /// <summary>Cancel a foreign or local purchase order (audit phase 3; granted to roles that could revise orders).</summary>
    public const string CanCancelForeignPurchaseOrder = "CanCancelForeignPurchaseOrder";
    public const string CanCancelLocalPurchaseOrder = "CanCancelLocalPurchaseOrder";
    /// <summary>Delete a foreign or local purchase order (audit phase 3; granted to nobody until assigned).</summary>
    public const string CanDeleteForeignPurchaseOrder = "CanDeleteForeignPurchaseOrder";
    public const string CanDeleteLocalPurchaseOrder = "CanDeleteLocalPurchaseOrder";
    public const string CanDeleteLocalPurchaseOrderItem = "CanDeleteLocalPurchaseOrderItem";
    public const string CanReAssignLocalPurchaseOrderItem = "CanReAssignLocalPurchaseOrderItem";
    public const string CanChangeSupplySourceLocalPurchaseOrderItem =
        "CanChangeSupplySourceLocalPurchaseOrderItem";
    public const string CanViewMaterialDistribution = "CanViewMaterialDistribution";
    public const string CanDistributeMaterial = "CanDistributeMaterial";

    // Logistics
    public const string CanCreateShipmentInvoice = "CanCreateShipmentInvoice";
    public const string CanViewShipmentInvoice = "CanViewShipmentInvoice";
    public const string CanEditShipmentInvoice = "CanEditShipmentInvoice";
    public const string CanDeleteShipmentInvoice = "CanDeleteShipmentInvoice";
    public const string CanCreateShipmentDocument = "CanCreateShipmentDocument";
    public const string CanViewShipmentDocument = "CanViewShipmentDocument";
    public const string CanChangeShipmentDocumentStatus = "CanChangeShipmentDocumentStatus";
    public const string CanEditShipmentDocument = "CanEditShipmentDocument";
    public const string CanDeleteShipmentDocument = "CanDeleteShipmentDocument";
    public const string CanViewShipmentDiscrepancy = "CanViewShipmentDiscrepancy";
    public const string CanRecordShipmentDiscrepancy = "CanRecordShipmentDiscrepancy";
    public const string CanCreateShortageMakeUpInvoice = "CanCreateShortageMakeUpInvoice";
    public const string CanApproveShipmentDiscrepancy = "CanApproveShipmentDiscrepancy";
    public const string CanRejectShipmentDiscrepancy = "CanRejectShipmentDiscrepancy";
    public const string CanCreateBillingSheet = "CanCreateBillingSheet";
    public const string CanViewBillingSheet = "CanViewBillingSheet";
    public const string CanEditBillingSheet = "CanEditBillingSheet";
    public const string CanDeleteBillingSheet = "CanDeleteBillingSheet";
    public const string CanCreateWaybill = "CanCreateWaybill";
    public const string CanViewWaybill = "CanViewWaybill";
    public const string CanChangeWaybillStatus = "CanChangeWaybillStatus";
    public const string CanEditWaybill = "CanEditWaybill";
    public const string CanDeleteWaybill = "CanDeleteWaybill";
    public const string CanViewRawMaterialStock = "CanViewRawMaterialStock";
    public const string CanViewPackingMaterialStock = "CanViewPackingMaterialStock";
    public const string CanViewPayments = "CanViewPayments";
    public const string CanRecordPayment = "CanRecordPayment";
    public const string CanApprovePayment = "CanApprovePayment";
    public const string CanViewCashflowReports = "CanViewCashflowReports";

    // Warehouse
    public const string CanViewRawMaterialsItems = "CanViewRawMaterialsItems";
    public const string CanCreatePreSamplingChecklist = "CanCreatePreSamplingChecklist";
    public const string CanCreateChecklistForRawMaterials = "CanCreateChecklistForRawMaterials";
    public const string CanCreateGrnForRawMaterials = "CanCreateGrnForRawMaterials";
    public const string CanViewPackagingMaterialsItems = "CanViewPackagingMaterialsItems";
    public const string CanCreateChecklistForPackagingMaterials =
        "CanCreateChecklistForPackagingMaterials";
    public const string CanCreateGrnForPackagingMaterials = "CanCreateGrnForPackagingMaterials";
    public const string CanViewRawMaterials = "CanViewRawMaterials";
    public const string CanViewQuarantineRawMaterials = "CanViewQuarantineRawMaterials";
    public const string CanDistributeRawMaterials = "CanDistributeRawMaterials";
    public const string CanViewDistributedRawMaterials = "CanViewDistributedRawMaterials";
    public const string CanViewRawMaterialsReceivedList = "CanViewRawMaterialsReceivedList";
    public const string CanViewPackagingMaterials = "CanViewPackagingMaterials";
    public const string CanViewDistributedPackagingMaterials =
        "CanViewDistributedPackagingMaterials";
    public const string CanViewQuarantinePackagingMaterials = "CanViewQuarantinePackagingMaterials";
    public const string CanDistributePackagingMaterials = "CanDistributePackagingMaterials";
    public const string CanViewPackagingMaterialsReceivedList =
        "CanViewPackagingMaterialsReceivedList";
    public const string CanAssignRawMaterialsStockToShelves = "CanAssignRawMaterialsStockToShelves";
    public const string CanAssignPackagingMaterialsStockToShelves =
        "CanAssignPackagingMaterialsStockToShelves";
    /// <summary>Release unused raw material reservations retained after a recorded production Unstart.</summary>
    public const string CanRepairUnstartRawMaterialReservations = "CanRepairUnstartRawMaterialReservations";
    /// <summary>Release unused packaging reservations retained after a recorded production Unstart.</summary>
    public const string CanRepairUnstartPackagingMaterialReservations = "CanRepairUnstartPackagingMaterialReservations";
    public const string CanViewApprovedRawMaterials = "CanViewApprovedRawMaterials";
    public const string CanViewApprovedPackagingMaterials = "CanViewApprovedPackagingMaterials";
    /// <summary>Read a material's department bin card.</summary>
    public const string CanViewMaterialBinCard = "CanViewMaterialBinCard";
    /// <summary>View and print the reconciled raw-material store, production-floor and consumed stock trace.</summary>
    public const string CanViewRawMaterialStockTrace = "CanViewRawMaterialStockTrace";
    /// <summary>View and print the reconciled packaging-material store, production-floor and consumed stock trace.</summary>
    public const string CanViewPackagingMaterialStockTrace = "CanViewPackagingMaterialStockTrace";
    /// <summary>Generate and print raw-material stock position, bin-card and consumption reports.</summary>
    public const string CanPrintRawMaterialStockTrace = "CanPrintRawMaterialStockTrace";
    /// <summary>Generate and print packaging-material stock position, bin-card and consumption reports.</summary>
    public const string CanPrintPackagingMaterialStockTrace = "CanPrintPackagingMaterialStockTrace";
    public const string CanViewLinkedRawMaterials = "CanViewLinkedRawMaterials";
    public const string CanEditLinkedRawMaterials = "CanEditLinkedRawMaterials";
    public const string CanUnlinkRawMaterials = "CanUnlinkRawMaterials";
    public const string CanViewLinkedPackagingMaterials = "CanViewLinkedPackagingMaterials";
    public const string CanUnlinkPackagingMaterials = "CanUnlinkPackagingMaterials";
    public const string CanViewUnlinkedRawMaterials = "CanViewUnlinkedRawMaterials";
    /// <summary>Sets the shared verified density of a raw material.</summary>
    public const string CanEditRawMaterialDensity = "CanEditRawMaterialDensity";
    /// <summary>Sets the shared verified density of a packaging material.</summary>
    public const string CanEditPackagingMaterialDensity = "CanEditPackagingMaterialDensity";
    /// <summary>Changes the unit the department counts a raw material in, converting every value it stores in that unit.</summary>
    public const string CanChangeRawMaterialCountingUnit = "CanChangeRawMaterialCountingUnit";
    /// <summary>Changes the unit the department counts a packaging material in, converting every value it stores in that unit.</summary>
    public const string CanChangePackagingMaterialCountingUnit = "CanChangePackagingMaterialCountingUnit";
    public const string CanLinkRawMaterials = "CanLinkRawMaterials";
    public const string CanViewUnlinkedPackagingMaterials = "CanViewUnlinkedPackagingMaterials";
    public const string CanLinkPackagingMaterials = "CanLinkPackagingMaterials";
    public const string CanCreateNewRawMaterials = "CanCreateNewRawMaterials";
    public const string CanEditRawMaterials = "CanEditRawMaterials";
    public const string CanDeleteRawMaterials = "CanDeleteRawMaterials";
    public const string CanCreateNewPackagingMaterials = "CanCreateNewPackagingMaterials";
    public const string CanEditPackagingMaterials = "CanEditPackagingMaterials";
    public const string CanDeletePackagingMaterials = "CanDeletePackagingMaterials";
    public const string CanViewRejectedRawMaterials = "CanViewRejectedRawMaterials";
    public const string CanViewRejectedPackagingMaterials = "CanViewRejectedPackagingMaterials";
    public const string CanViewRawMaterialRequisitions = "CanViewRawMaterialRequisitions";
    /// <summary>Cancel unissued raw material requests left behind by a recorded production unstart.</summary>
    public const string CanRepairUnstartRawMaterialRequisitions = "CanRepairUnstartRawMaterialRequisitions";
    /// <summary>Cancel unissued packaging requests left behind by a recorded production unstart.</summary>
    public const string CanRepairUnstartPackagingMaterialRequisitions = "CanRepairUnstartPackagingMaterialRequisitions";
    public const string CanIssueRawMaterialRequisitions = "CanIssueRawMaterialRequisitions";
    public const string CanSwapRawMaterialRequisitions = "CanSwapRawMaterialRequisitions";
    /// <summary>Choose which BOM option (main material or a substitute) a raw-material stock requisition line is issued as, before issue.</summary>
    public const string CanChooseRawMaterialRequisitionSubstitute = "CanChooseRawMaterialRequisitionSubstitute";
    public const string CanChoosePackagingMaterialRequisitionSubstitute = "CanChoosePackagingMaterialRequisitionSubstitute";
    public const string CanViewPackagingMaterialRequisitions =
        "CanViewPackagingMaterialRequisitions";
    public const string CanIssuePackagingMaterialRequisitions =
        "CanIssuePackagingMaterialRequisitions";
    /// <summary>Set how much of a packaging stock requisition line is issued when whole packs make it differ from the requirement, with a reason.</summary>
    public const string CanAdjustPackagingMaterialIssueQuantity = "CanAdjustPackagingMaterialIssueQuantity";
    public const string CanSwapPackagingMaterialRequisitions =
        "CanSwapPackagingMaterialRequisitions";
    public const string CanViewMaterialsReturnNote = "CanViewMaterialsReturnNote";
    public const string CanViewExpiredMaterials = "CanViewExpiredMaterials";
    /// <summary>View disposal records for expired raw material.</summary>
    public const string CanViewRawMaterialDisposal = "CanViewRawMaterialDisposal";
    /// <summary>View disposal records for expired packaging material.</summary>
    public const string CanViewPackagingMaterialDisposal = "CanViewPackagingMaterialDisposal";
    /// <summary>Request disposal of expired raw material.</summary>
    public const string CanRequestRawMaterialDisposal = "CanRequestRawMaterialDisposal";
    /// <summary>Request disposal of expired packaging material.</summary>
    public const string CanRequestPackagingMaterialDisposal = "CanRequestPackagingMaterialDisposal";
    /// <summary>Approve requests to dispose of expired raw material.</summary>
    public const string CanApproveRawMaterialDisposal = "CanApproveRawMaterialDisposal";
    /// <summary>Approve requests to dispose of expired packaging material.</summary>
    public const string CanApprovePackagingMaterialDisposal = "CanApprovePackagingMaterialDisposal";
    /// <summary>Reject requests to dispose of expired raw material.</summary>
    public const string CanRejectRawMaterialDisposal = "CanRejectRawMaterialDisposal";
    /// <summary>Reject requests to dispose of expired packaging material.</summary>
    public const string CanRejectPackagingMaterialDisposal = "CanRejectPackagingMaterialDisposal";
    /// <summary>Record permanent disposal of expired raw material.</summary>
    public const string CanCompleteRawMaterialDisposal = "CanCompleteRawMaterialDisposal";
    /// <summary>Record permanent disposal of expired packaging material.</summary>
    public const string CanCompletePackagingMaterialDisposal = "CanCompletePackagingMaterialDisposal";
    public const string CanViewAboutToExpireMaterials = "CanViewAboutToExpireMaterials";
    public const string CanViewExpiryAcrossDepartments = "CanViewExpiryAcrossDepartments";
    public const string CanViewUpcomingBatchIssues = "CanViewUpcomingBatchIssues";
    public const string CanViewRawMaterialLocationChartList = "CanViewRawMaterialLocationChartList";
    public const string CanReassignRawMaterialStock = "CanReassignRawMaterialStock";
    public const string CanViewRawMaterialLocationList = "CanViewRawMaterialLocationList";
    public const string CanViewPackagingMaterialLocationChartList =
        "CanViewPackagingMaterialLocationChartList";
    public const string CanReassignPackagingMaterialStock = "CanReassignPackagingMaterialStock";
    public const string CanViewPackagingMaterialLocationList =
        "CanViewPackagingMaterialLocationList";
    public const string CanViewRawMaterialTransferList = "CanViewRawMaterialTransferList";
    public const string CanIssueRawMaterialStockTransfers = "CanIssueRawMaterialStockTransfers";
    public const string CanViewPackagingMaterialTransferList =
        "CanViewPackagingMaterialTransferList";
    public const string CanIssuePackagingMaterialStockTransfers =
        "CanIssuePackagingMaterialStockTransfers";
    public const string CanAssignRawMaterialStockTransfers = "CanAssignRawMaterialStockTransfers";
    public const string CanAssignPackagingMaterialStockTransfers =
        "CanAssignPackagingMaterialStockTransfers";
    public const string CanViewMaterialStockAdjustment = "CanViewMaterialStockAdjustment";
    public const string CanCreateMaterialStockAdjustment = "CanCreateMaterialStockAdjustment";
    public const string CanViewStockDiscrepancy = "CanViewStockDiscrepancy";
    public const string CanRecordStockDiscrepancy = "CanRecordStockDiscrepancy";
    public const string CanApproveStockDiscrepancy = "CanApproveStockDiscrepancy";
    public const string CanRejectStockDiscrepancy = "CanRejectStockDiscrepancy";
    public const string CanReconcileStockDiscrepancy = "CanReconcileStockDiscrepancy";

    // Production
    // Production's requisition list has its own keys; they used to be aliases of the Warehouse issue-list keys.
    public const string CanViewRawMaterialRequisitionsForProduction = "CanViewProductionRawMaterialRequisitions";
    public const string CanViewPackagingMaterialRequisitionsForProduction = "CanViewProductionPackagingMaterialRequisitions";
    public const string CanViewRawMaterialRequisitionsForCreation =
        "CanViewRawMaterialRequisitionsForCreation";
    public const string CanCreateRawMaterialRequisitions = "CanCreateRawMaterialRequisitions";
    public const string CanViewPackageMaterialRequisitionsForCreation =
        "CanViewPackageMaterialRequisitionsForCreation";
    public const string CanCreatePackageMaterialRequisitions =
        "CanCreatePackageMaterialRequisitions";
    public const string CanViewPlannedProducts = "CanViewPlannedProducts";
    public const string CanCreateNewProductionPlan = "CanCreateNewProductionPlan";
    public const string CanEditProductionPlan = "CanEditProductionPlan";
    /// <summary>Re-apply a product's current procedure to a running batch's active and upcoming steps.</summary>
    public const string CanRepairProcedure = "CanRepairProcedure";
    public const string CanRepairIssuedBom = "CanRepairIssuedBom";
    public const string CanRepairIssuedPackaging = "CanRepairIssuedPackaging";
    public const string CanUnstartProduction = "CanUnstartProduction";
    public const string CanRepairStockReservations = "CanRepairStockReservations";
    // White Placebo preparation: one key per task (view, recipe, request, issue, record output).
    public const string CanViewWhitePlacebo = "CanViewWhitePlacebo";
    public const string CanEditWhitePlaceboRecipe = "CanEditWhitePlaceboRecipe";
    public const string CanRequestWhitePlaceboIngredients = "CanRequestWhitePlaceboIngredients";
    public const string CanIssueWhitePlaceboIngredients = "CanIssueWhitePlaceboIngredients";
    public const string CanRecordWhitePlaceboOutput = "CanRecordWhitePlaceboOutput";
    public const string CanRepairBom = "CanRepairBom";
    public const string CanRepairPackaging = "CanRepairPackaging";
    public const string CanViewProductSchedules = "CanViewProductSchedules";
    public const string CanCreateProductSchedule = "CanCreateProductSchedule";
    public const string CanEditProductSchedule = "CanEditProductSchedule";
    public const string CanViewIncomingStockTransferRequests =
        "CanViewIncomingStockTransferRequests";
    public const string CanApproveIncomingStockTransferRequest =
        "CanApproveIncomingStockTransferRequest";
    public const string CanRejectIncomingStockTransferRequest =
        "CanRejectIncomingStockTransferRequest";
    public const string CanViewOutgoingStockTransferRequests =
        "CanViewOutgoingStockTransferRequests";
    public const string CanCreateInternalStockTransfer = "CanCreateInternalStockTransfer";
    public const string CanAddProductsToProductSchedule = "CanAddProductsToProductSchedule";
    public const string CanRemoveProductsFromProductSchedule =
        "CanRemoveProductsFromProductSchedule";

    // Quality Control
    public const string CanViewRawMaterialGoodsReceiptNotes = "CanViewRawMaterialGoodsReceiptNotes";
    public const string CanTakeRawMaterialSample = "CanTakeRawMaterialSample";
    public const string CanAssignRawMaterialTest = "CanAssignRawMaterialTest";
    public const string CanStartRawMaterialTest = "CanStartRawMaterialTest";
    public const string CanCheckRawMaterialTestResult = "CanCheckRawMaterialTestResult";
    public const string CanViewPackagingMaterialGoodsReceiptNotes =
        "CanViewPackagingMaterialGoodsReceiptNotes";
    public const string CanTakePackagingMaterialSample = "CanTakePackagingMaterialSample";
    public const string CanAssignPackagingMaterialTest = "CanAssignPackagingMaterialTest";
    public const string CanStartPackagingMaterialTest = "CanStartPackagingMaterialTest";
    public const string CanCheckPackagingMaterialTestResult = "CanCheckPackagingMaterialTestResult";
    public const string CanReassignRawMaterialTest = "CanReassignRawMaterialTest";
    public const string CanReassignPackagingMaterialTest = "CanReassignPackagingMaterialTest";
    public const string CanViewProductAnalyticalTestRequests =
        "CanViewProductAnalyticalTestRequests";
    public const string CanViewProductAnalyticalTestRequestsForAnalysing =
        "CanViewProductAnalyticalTestRequestsForAnalysing";
    public const string CanAcknowledgeSampleTaken = "CanAcknowledgeSampleTaken";
    public const string CanAssignProductTest = "CanAssignProductTest";
    /// <summary>Return a submitted Product test correction record before COA generation.</summary>
    public const string CanReturnProductTestForCorrection = "CanReturnProductTestForCorrection";
    /// <summary>Read the Product test correction record before COA generation.</summary>
    public const string CanViewProductTestCorrectionHistory = "CanViewProductTestCorrectionHistory";
    /// <summary>Return a submitted RawMaterial test correction record before COA generation.</summary>
    public const string CanReturnRawMaterialTestForCorrection = "CanReturnRawMaterialTestForCorrection";
    /// <summary>Read the RawMaterial test correction record before COA generation.</summary>
    public const string CanViewRawMaterialTestCorrectionHistory = "CanViewRawMaterialTestCorrectionHistory";
    /// <summary>Return a submitted PackagingMaterial test correction record before COA generation.</summary>
    public const string CanReturnPackagingMaterialTestForCorrection = "CanReturnPackagingMaterialTestForCorrection";
    /// <summary>Read the PackagingMaterial test correction record before COA generation.</summary>
    public const string CanViewPackagingMaterialTestCorrectionHistory = "CanViewPackagingMaterialTestCorrectionHistory";
    public const string CanReassignProductTest = "CanReassignProductTest";
    public const string CanStartProductTest = "CanStartProductTest";
    public const string CanCheckProductTest = "CanCheckProductTest";
    /// <summary>Allows printing a product's Analytical Test Request form (QAD/SOP/046/F02-04).</summary>
    public const string CanPrintProductAnalyticalTestRequest = "CanPrintProductAnalyticalTestRequest";
    /// <summary>Allows printing a product batch's generated certificate of analysis.</summary>
    public const string CanPrintProductCertificateOfAnalysis = "CanPrintProductCertificateOfAnalysis";
    public const string CanVerifyProduct = "CanVerifyProduct";
    public const string CanViewRawMaterialStps = "CanViewRawMaterialStps";
    public const string CanCreateRawMaterialStp = "CanCreateRawMaterialStp";
    public const string CanEditRawMaterialStp = "CanEditRawMaterialStp";
    public const string CanDeleteRawMaterialStp = "CanDeleteRawMaterialStp";
    public const string CanViewPackagingMaterialStps = "CanViewPackagingMaterialStps";
    public const string CanCreatePackagingMaterialStp = "CanCreatePackagingMaterialStp";
    public const string CanEditPackagingMaterialStp = "CanEditPackagingMaterialStp";
    public const string CanDeletePackagingMaterialStp = "CanDeletePackagingMaterialStp";
    public const string CanViewRawMaterialSpecifications = "CanViewRawMaterialSpecifications";
    /// <summary>Print raw material specifications with their recorded revisions.</summary>
    public const string CanExportRawMaterialSpecification = "CanExportRawMaterialSpecification";
    public const string CanCreateRawMaterialSpecification = "CanCreateRawMaterialSpecification";
    public const string CanEditRawMaterialSpecification = "CanEditRawMaterialSpecification";
    public const string CanDeleteRawMaterialSpecification = "CanDeleteRawMaterialSpecification";
    public const string CanVerifyRawMaterialSpecification = "CanVerifyRawMaterialSpecification";
    public const string CanViewPackagingMaterialSpecifications =
        "CanViewPackagingMaterialSpecifications";
    /// <summary>Print packaging material specifications with their recorded revisions.</summary>
    public const string CanExportPackagingMaterialSpecification = "CanExportPackagingMaterialSpecification";
    public const string CanCreatePackagingMaterialSpecification =
        "CanCreatePackagingMaterialSpecification";
    public const string CanEditPackagingMaterialSpecification =
        "CanEditPackagingMaterialSpecification";
    public const string CanDeletePackagingMaterialSpecification =
        "CanDeletePackagingMaterialSpecification";
    public const string CanVerifyPackagingMaterialSpecification =
        "CanVerifyPackagingMaterialSpecification";
    public const string CanViewRawMaterialArds = "CanViewRawMaterialArds";
    public const string CanCreateRawMaterialArd = "CanCreateRawMaterialArd";
    public const string CanEditRawMaterialArd = "CanEditRawMaterialArd";
    public const string CanDeleteRawMaterialArd = "CanDeleteRawMaterialArd";
    public const string CanVerifyRawMaterialArd = "CanVerifyRawMaterialArd";
    public const string CanViewPackagingMaterialArds = "CanViewPackagingMaterialArds";
    public const string CanCreatePackagingMaterialArd = "CanCreatePackagingMaterialArd";
    public const string CanEditPackagingMaterialArd = "CanEditPackagingMaterialArd";
    public const string CanDeletePackagingMaterialArd = "CanDeletePackagingMaterialArd";
    public const string CanVerifyPackagingMaterialArd = "CanVerifyPackagingMaterialArd";
    public const string CanViewProductStps = "CanViewProductStps";
    public const string CanCreateProductStp = "CanCreateProductStp";
    public const string CanEditProductStp = "CanEditProductStp";
    public const string CanDeleteProductStp = "CanDeleteProductStp";
    public const string CanViewProductSpecifications = "CanViewProductSpecifications";
    /// <summary>View the typed microbial limits of a raw material specification.</summary>
    public const string CanViewRawMaterialMicrobialLimits = "CanViewRawMaterialMicrobialLimits";
    /// <summary>Change the typed microbial limits of a raw material specification, with a recorded reason.</summary>
    public const string CanEditRawMaterialMicrobialLimits = "CanEditRawMaterialMicrobialLimits";
    /// <summary>View the typed microbial limits of a packaging material specification.</summary>
    public const string CanViewPackagingMaterialMicrobialLimits = "CanViewPackagingMaterialMicrobialLimits";
    /// <summary>Change the typed microbial limits of a packaging material specification, with a recorded reason.</summary>
    public const string CanEditPackagingMaterialMicrobialLimits = "CanEditPackagingMaterialMicrobialLimits";
    /// <summary>View the typed microbial limits of a product specification.</summary>
    public const string CanViewProductMicrobialLimits = "CanViewProductMicrobialLimits";
    /// <summary>Change the typed microbial limits of a product specification, with a recorded reason.</summary>
    public const string CanEditProductMicrobialLimits = "CanEditProductMicrobialLimits";
    /// <summary>View which tests of a product specification's templates print on the certificate of analysis.</summary>
    public const string CanViewProductCoaReportedTests = "CanViewProductCoaReportedTests";
    /// <summary>Override, with a recorded reason, which tests of a product specification's templates print on the certificate of analysis.</summary>
    public const string CanEditProductCoaReportedTests = "CanEditProductCoaReportedTests";
    /// <summary>See which raw material specification tests print on the certificate of analysis.</summary>
    public const string CanViewRawMaterialCoaReportedTests = "CanViewRawMaterialCoaReportedTests";
    /// <summary>Choose which raw material specification tests print on the certificate of analysis, overriding the template.</summary>
    public const string CanEditRawMaterialCoaReportedTests = "CanEditRawMaterialCoaReportedTests";
    /// <summary>See which packaging material specification tests print on the certificate of analysis.</summary>
    public const string CanViewPackagingMaterialCoaReportedTests = "CanViewPackagingMaterialCoaReportedTests";
    /// <summary>Choose which packaging material specification tests print on the certificate of analysis, overriding the template.</summary>
    public const string CanEditPackagingMaterialCoaReportedTests = "CanEditPackagingMaterialCoaReportedTests";
    /// <summary>View the acceptance limits a product specification uses for its tests.</summary>
    public const string CanViewProductAcceptanceLimits = "CanViewProductAcceptanceLimits";
    /// <summary>Set, with a recorded reason, a product specification's own acceptance limits instead of its template's.</summary>
    public const string CanEditProductAcceptanceLimits = "CanEditProductAcceptanceLimits";
    /// <summary>View the acceptance limits a raw material specification uses for its tests.</summary>
    public const string CanViewRawMaterialAcceptanceLimits = "CanViewRawMaterialAcceptanceLimits";
    /// <summary>Set, with a recorded reason, a raw material specification's own acceptance limits instead of its template's.</summary>
    public const string CanEditRawMaterialAcceptanceLimits = "CanEditRawMaterialAcceptanceLimits";
    /// <summary>View the acceptance limits a packaging material specification uses for its tests.</summary>
    public const string CanViewPackagingMaterialAcceptanceLimits = "CanViewPackagingMaterialAcceptanceLimits";
    /// <summary>Set, with a recorded reason, a packaging material specification's own acceptance limits instead of its template's.</summary>
    public const string CanEditPackagingMaterialAcceptanceLimits = "CanEditPackagingMaterialAcceptanceLimits";
    /// <summary>View the per-product assay outputs and their COA reporting configuration.</summary>
    public const string CanViewProductAssayReporting = "CanViewProductAssayReporting";
    /// <summary>Change per-product assay COA reporting rules with a recorded reason.</summary>
    public const string CanEditProductAssayReporting = "CanEditProductAssayReporting";
    /// <summary>Print product specifications with their recorded revisions.</summary>
    public const string CanExportProductSpecification = "CanExportProductSpecification";
    public const string CanCreateProductSpecification = "CanCreateProductSpecification";
    public const string CanEditProductSpecification = "CanEditProductSpecification";
    public const string CanDeleteProductSpecification = "CanDeleteProductSpecification";
    public const string CanVerifyProductSpecification = "CanVerifyProductSpecification";
    public const string CanViewProductArds = "CanViewProductArds";
    public const string CanCreateProductArd = "CanCreateProductArd";
    public const string CanEditProductArd = "CanEditProductArd";
    public const string CanDeleteProductArd = "CanDeleteProductArd";
    public const string CanVerifyProductArd = "CanVerifyProductArd";
    public const string CanViewRoutineTests = "CanViewRoutineTests";
    public const string CanCreateRoutineTest = "CanCreateRoutineTest";
    public const string CanAssignRoutineTest = "CanAssignRoutineTest";
    public const string CanPerformRoutineTest = "CanPerformRoutineTest";
    public const string CanCheckRoutineTest = "CanCheckRoutineTest";
    public const string CanApproveRoutineTest = "CanApproveRoutineTest";
    public const string CanViewRoutineSetup = "CanViewRoutineSetup";
    public const string CanManageRoutineSetup = "CanManageRoutineSetup";
    public const string CanManageMicrobialRequirements = "CanManageMicrobialRequirements";
    public const string CanViewWaterQuality = "CanViewWaterQuality";
    public const string CanManageWaterQuality = "CanManageWaterQuality";
    public const string CanViewQualityCertificates = "CanViewQualityCertificates";
    public const string CanGenerateQualityCertificate = "CanGenerateQualityCertificate";

    // Quality Assurance
    public const string CanViewIssuedBmrBprs = "CanViewIssuedBmrBprs";
    public const string CanIssueBmr = "CanIssueBmr";
    /// <summary>Delete a production schedule.</summary>
    public const string CanDeleteProductSchedule = "CanDeleteProductSchedule";
    /// <summary>Start production of a scheduled batch.</summary>
    public const string CanStartProduction = "CanStartProduction";
    /// <summary>Start or complete a production step on the batch board.</summary>
    public const string CanUpdateProductionStep = "CanUpdateProductionStep";
    /// <summary>Return materials before or after production.</summary>
    public const string CanReturnProductionMaterials = "CanReturnProductionMaterials";
    /// <summary>Record, change or remove a batch's final packing.</summary>
    public const string CanRecordFinalPacking = "CanRecordFinalPacking";
    /// <summary>Record the check of raw materials received at a production stage.</summary>
    public const string CanRecordRawMaterialReconciliation = "CanRecordRawMaterialReconciliation";
    /// <summary>Confirm, as supervisor, raw materials another person received.</summary>
    public const string CanConfirmRawMaterialReconciliation = "CanConfirmRawMaterialReconciliation";
    /// <summary>Send a raw material reconciliation back to be corrected.</summary>
    public const string CanSendBackRawMaterialReconciliation = "CanSendBackRawMaterialReconciliation";
    /// <summary>Read the latest deviation for a production batch.</summary>
    public const string CanViewPackingDeviationStatus = "CanViewPackingDeviationStatus";
    /// <summary>Review reported packing yields in the QA queue.</summary>
    public const string CanViewQaPackingDeviations = "CanViewQaPackingDeviations";
    /// <summary>Approve a reported packing yield deviation for QA.</summary>
    public const string CanApproveQaPackingDeviation = "CanApproveQaPackingDeviation";
    /// <summary>Reject a reported packing yield deviation for QA.</summary>
    public const string CanRejectQaPackingDeviation = "CanRejectQaPackingDeviation";
    /// <summary>Raise or change a finished goods transfer note.</summary>
    public const string CanCreateFgtn = "CanCreateFgtn";
    /// <summary>Request extra packing material for a batch.</summary>
    public const string CanRequestExtraPacking = "CanRequestExtraPacking";
    /// <summary>Create, change or issue a batch packaging record.</summary>
    public const string CanIssueBpr = "CanIssueBpr";
    /// <summary>Complete a material return note.</summary>
    public const string CanCompleteMaterialReturnNote = "CanCompleteMaterialReturnNote";
    public const string CanViewIssuedBmrRecords = "CanViewIssuedBmrRecords";
    /// <summary>Read issued BMR records and registers across production departments.</summary>
    public const string CanViewIssuedBmrRecordsAcrossDepartments = "CanViewIssuedBmrRecordsAcrossDepartments";
    public const string CanCorrectIssuedBmrBatchNumber = "CanCorrectIssuedBmrBatchNumber";
    public const string CanRequestIssuedBmrRevision = "CanRequestIssuedBmrRevision";
    public const string CanApproveIssuedBmrRevision = "CanApproveIssuedBmrRevision";
    /// <summary>Print the issued BMR/BPR register and the issued-by-product report.</summary>
    public const string CanPrintIssuedBmrRecords = "CanPrintIssuedBmrRecords";
    public const string CanViewAnalyticalTestRequests = "CanViewAnalyticalTestRequests";
    public const string CanViewAnalyticalTestRequestsForSampling =
        "CanViewAnalyticalTestRequestsForSampling";
    public const string CanTakeSamples = "CanTakeSamples";
    public const string CanViewPendingApprovals = "CanViewPendingApprovals";
    /// <summary>See who is assigned to the current approval step on requests the caller raised or prepared.</summary>
    public const string CanViewOwnApprovalRouting = "CanViewOwnApprovalRouting";
    public const string CanApprovePendingApproval = "CanApprovePendingApproval";
    /// <summary>Reject an unissued raw material stock requisition and allow production to request it again.</summary>
    public const string CanRejectRawMaterialStockRequisition = "CanRejectRawMaterialStockRequisition";
    /// <summary>Reject an unissued packaging stock requisition and allow production to request it again.</summary>
    public const string CanRejectPackagingMaterialStockRequisition = "CanRejectPackagingMaterialStockRequisition";
    public const string CanRejectPendingApproval = "CanRejectPendingApproval";
    /// <summary>Edit a product certificate before approval and resubmit it.</summary>
    public const string CanEditProductCertificateOfAnalysis = "CanEditProductCertificateOfAnalysis";
    /// <summary>Request review of a product certificate assigned for approval.</summary>
    public const string CanRequestProductCertificateReview = "CanRequestProductCertificateReview";
    /// <summary>Request a correction of a product certificate assigned for approval.</summary>
    public const string CanRequestProductCertificateCorrection = "CanRequestProductCertificateCorrection";
    /// <summary>Return an assigned product certificate to its worksheet for correction.</summary>
    public const string CanReturnProductCertificateToWorksheet = "CanReturnProductCertificateToWorksheet";
    /// <summary>Edit a raw material certificate before approval and resubmit it.</summary>
    public const string CanEditRawMaterialCertificateOfAnalysis = "CanEditRawMaterialCertificateOfAnalysis";
    /// <summary>Request review of a raw material certificate assigned for approval.</summary>
    public const string CanRequestRawMaterialCertificateReview = "CanRequestRawMaterialCertificateReview";
    /// <summary>Request a correction of a raw material certificate assigned for approval.</summary>
    public const string CanRequestRawMaterialCertificateCorrection = "CanRequestRawMaterialCertificateCorrection";
    /// <summary>Return an assigned raw material certificate to its worksheet for correction.</summary>
    public const string CanReturnRawMaterialCertificateToWorksheet = "CanReturnRawMaterialCertificateToWorksheet";
    /// <summary>Edit a packaging material certificate before approval and resubmit it.</summary>
    public const string CanEditPackagingMaterialCertificateOfAnalysis = "CanEditPackagingMaterialCertificateOfAnalysis";
    /// <summary>Request review of a packaging material certificate assigned for approval.</summary>
    public const string CanRequestPackagingMaterialCertificateReview = "CanRequestPackagingMaterialCertificateReview";
    /// <summary>Request a correction of a packaging material certificate assigned for approval.</summary>
    public const string CanRequestPackagingMaterialCertificateCorrection = "CanRequestPackagingMaterialCertificateCorrection";
    /// <summary>Return an assigned packaging material certificate to its worksheet for correction.</summary>
    public const string CanReturnPackagingMaterialCertificateToWorksheet = "CanReturnPackagingMaterialCertificateToWorksheet";
    public const string CanApproveResponse = "CanApproveResponse";
    public const string CanRejectResponse = "CanRejectResponse";
    public const string CanTransferApprovalRights = "CanTransferApprovalRights";
    public const string CanTransferAnyApprovalRights = "CanTransferAnyApprovalRights";
    public const string CanInitiateOosInvestigation = "CanInitiateOosInvestigation";
    public const string CanViewOosInvestigations = "CanViewOosInvestigations";
    public const string CanSubmitOosInvestigation = "CanSubmitOosInvestigation";
    public const string CanReviewOosInvestigation = "CanReviewOosInvestigation";

    // Audit
    public const string CanViewQualityAudits = "CanViewQualityAudits";
    public const string CanCreateQualityAudit = "CanCreateQualityAudit";
    public const string CanConductQualityAudit = "CanConductQualityAudit";
    public const string CanRaiseCorrectiveAction = "CanRaiseCorrectiveAction";
    public const string CanReviewCorrectiveAction = "CanReviewCorrectiveAction";
    public const string CanCloseQualityAudit = "CanCloseQualityAudit";

    // Research & Development
    // Note: approving/rejecting an RndProject goes through the generic
    // ApprovalController (POST /approval/approve|reject/RndProject/{id}), which -
    // like every other approval-gated module in this codebase - authorizes purely
    // by approval-stage UserId/RoleId assignment rather than a permission key, so
    // no CanApproveRndProject key exists here (it would have nowhere to be applied).
    public const string CanViewRndProjects = "CanViewRndProjects";
    public const string CanCreateRndProject = "CanCreateRndProject";
    public const string CanEditRndProject = "CanEditRndProject";
    public const string CanUpdateRndProjectStatus = "CanUpdateRndProjectStatus";
    public const string CanDeleteRndProject = "CanDeleteRndProject";
    public const string CanViewRndFormulations = "CanViewRndFormulations";
    // A calculation scratchpad in the desktop app; it reads and writes nothing on the server.
    public const string CanViewFormulaBuilder = "CanViewFormulaBuilder";
    public const string CanCreateRndFormulation = "CanCreateRndFormulation";
    public const string CanEditRndFormulation = "CanEditRndFormulation";
    public const string CanViewRndTrialBatches = "CanViewRndTrialBatches";
    public const string CanCreateRndTrialBatch = "CanCreateRndTrialBatch";
    public const string CanEditRndTrialBatch = "CanEditRndTrialBatch";
    /// <summary>Start a planned trial, which fixes its formula.</summary>
    public const string CanStartRndTrial = "CanStartRndTrial";
    /// <summary>Start, complete, add and skip the stages of a running trial.</summary>
    public const string CanRecordRndTrialStage = "CanRecordRndTrialStage";
    /// <summary>Put a trial on hold and resume it.</summary>
    public const string CanHoldRndTrial = "CanHoldRndTrial";
    /// <summary>Sign the end of a trial.</summary>
    public const string CanEndRndTrial = "CanEndRndTrial";
    /// <summary>Stop a trial early, with a signature.</summary>
    public const string CanAbortRndTrial = "CanAbortRndTrial";
    /// <summary>Sign the second-person review of a closed trial record.</summary>
    public const string CanReviewRndTrialRecord = "CanReviewRndTrialRecord";
    /// <summary>See the samples R&amp;D has sent to QC.</summary>
    public const string CanViewRndTestRequests = "CanViewRndTestRequests";
    /// <summary>Raise a test request (ATR) during a trial.</summary>
    public const string CanRequestRndTest = "CanRequestRndTest";
    /// <summary>Cancel a test request before testing begins.</summary>
    public const string CanCancelRndTest = "CanCancelRndTest";
    /// <summary>Record that the sample was taken.</summary>
    public const string CanCollectRndTestSample = "CanCollectRndTestSample";
    /// <summary>Receive the sample into QC and give it an AR number.</summary>
    public const string CanReceiveRndTestSample = "CanReceiveRndTestSample";
    /// <summary>Enter, correct and submit results.</summary>
    public const string CanRecordRndTestResult = "CanRecordRndTestResult";
    /// <summary>Release or reject a sample, or send it back to the analyst.</summary>
    public const string CanDecideRndTestRequest = "CanDecideRndTestRequest";
    public const string CanViewRndAnalyticalMethods = "CanViewRndAnalyticalMethods";
    public const string CanCreateRndAnalyticalMethod = "CanCreateRndAnalyticalMethod";
    public const string CanEditRndAnalyticalMethod = "CanEditRndAnalyticalMethod";
    public const string CanTransferRndAnalyticalMethod = "CanTransferRndAnalyticalMethod";
    public const string CanViewRndStabilityStudies = "CanViewRndStabilityStudies";
    public const string CanCreateRndStabilityStudy = "CanCreateRndStabilityStudy";
    public const string CanManageRndStabilityChambers = "CanManageRndStabilityChambers";
    public const string CanViewRndTechnologyTransfers = "CanViewRndTechnologyTransfers";
    public const string CanCreateRndTechnologyTransfer = "CanCreateRndTechnologyTransfer";
    /// <summary>See product designs.</summary>
    public const string CanViewRndProductDesigns = "CanViewRndProductDesigns";
    /// <summary>Start product designs.</summary>
    public const string CanCreateRndProductDesign = "CanCreateRndProductDesign";
    /// <summary>Write, submit and version product designs.</summary>
    public const string CanEditRndProductDesign = "CanEditRndProductDesign";
    /// <summary>Sign the review of product designs.</summary>
    public const string CanReviewRndProductDesign = "CanReviewRndProductDesign";
    /// <summary>Sign the approval of product designs.</summary>
    public const string CanApproveRndProductDesign = "CanApproveRndProductDesign";
    /// <summary>See R&amp;D procedures.</summary>
    public const string CanViewRndProcedures = "CanViewRndProcedures";
    /// <summary>Start R&amp;D procedures.</summary>
    public const string CanCreateRndProcedure = "CanCreateRndProcedure";
    /// <summary>Write, submit and version R&amp;D procedures.</summary>
    public const string CanEditRndProcedure = "CanEditRndProcedure";
    /// <summary>Sign the review of R&amp;D procedures.</summary>
    public const string CanReviewRndProcedure = "CanReviewRndProcedure";
    /// <summary>Sign the approval of R&amp;D procedures.</summary>
    public const string CanApproveRndProcedure = "CanApproveRndProcedure";
    /// <summary>See stability protocols.</summary>
    public const string CanViewRndStabilityProtocols = "CanViewRndStabilityProtocols";
    /// <summary>Start stability protocols.</summary>
    public const string CanCreateRndStabilityProtocol = "CanCreateRndStabilityProtocol";
    /// <summary>Write, submit and version stability protocols.</summary>
    public const string CanEditRndStabilityProtocol = "CanEditRndStabilityProtocol";
    /// <summary>Sign the review of stability protocols.</summary>
    public const string CanReviewRndStabilityProtocol = "CanReviewRndStabilityProtocol";
    /// <summary>Sign the approval of stability protocols.</summary>
    public const string CanApproveRndStabilityProtocol = "CanApproveRndStabilityProtocol";
    /// <summary>See transfer protocols.</summary>
    public const string CanViewRndTransferProtocols = "CanViewRndTransferProtocols";
    /// <summary>Start transfer protocols.</summary>
    public const string CanCreateRndTransferProtocol = "CanCreateRndTransferProtocol";
    /// <summary>Write, submit and version transfer protocols.</summary>
    public const string CanEditRndTransferProtocol = "CanEditRndTransferProtocol";
    /// <summary>Sign the review of transfer protocols.</summary>
    public const string CanReviewRndTransferProtocol = "CanReviewRndTransferProtocol";
    /// <summary>Sign the approval of transfer protocols.</summary>
    public const string CanApproveRndTransferProtocol = "CanApproveRndTransferProtocol";
    /// <summary>See transfer reports.</summary>
    public const string CanViewRndTransferReports = "CanViewRndTransferReports";
    /// <summary>Start transfer reports.</summary>
    public const string CanCreateRndTransferReport = "CanCreateRndTransferReport";
    /// <summary>Write, submit and version transfer reports.</summary>
    public const string CanEditRndTransferReport = "CanEditRndTransferReport";
    /// <summary>Sign the review of transfer reports.</summary>
    public const string CanReviewRndTransferReport = "CanReviewRndTransferReport";
    /// <summary>Sign the approval of transfer reports.</summary>
    public const string CanApproveRndTransferReport = "CanApproveRndTransferReport";
    /// <summary>See development reports.</summary>
    public const string CanViewRndDevelopmentReports = "CanViewRndDevelopmentReports";
    /// <summary>Start development reports.</summary>
    public const string CanCreateRndDevelopmentReport = "CanCreateRndDevelopmentReport";
    /// <summary>Write, submit and version development reports.</summary>
    public const string CanEditRndDevelopmentReport = "CanEditRndDevelopmentReport";
    /// <summary>Sign the review of development reports.</summary>
    public const string CanReviewRndDevelopmentReport = "CanReviewRndDevelopmentReport";
    /// <summary>Sign the approval of development reports.</summary>
    public const string CanApproveRndDevelopmentReport = "CanApproveRndDevelopmentReport";
    /// <summary>Choose the product a project will update.</summary>
    public const string CanLinkRndProjectProduct = "CanLinkRndProjectProduct";
    /// <summary>See and print the compiled development record.</summary>
    public const string CanViewRndDossier = "CanViewRndDossier";
    /// <summary>Sign the second-person check of a trial stage.</summary>
    public const string CanCheckRndTrialStage = "CanCheckRndTrialStage";
    /// <summary>Raise stock requisitions for a trial, and withdraw them.</summary>
    public const string CanRequestRndMaterial = "CanRequestRndMaterial";
    /// <summary>Record weighings.</summary>
    public const string CanWeighRndMaterial = "CanWeighRndMaterial";
    /// <summary>Sign the second-person check of a weighing.</summary>
    public const string CanCheckRndWeighing = "CanCheckRndWeighing";
    /// <summary>Account for what was used, returned and lost.</summary>
    public const string CanReconcileRndMaterial = "CanReconcileRndMaterial";
    /// <summary>See R&amp;D deviations.</summary>
    public const string CanViewRndDeviations = "CanViewRndDeviations";
    /// <summary>Raise a deviation.</summary>
    public const string CanRaiseRndDeviation = "CanRaiseRndDeviation";
    /// <summary>Record the cause, effect and action.</summary>
    public const string CanAssessRndDeviation = "CanAssessRndDeviation";
    /// <summary>Sign the closure of a deviation.</summary>
    public const string CanCloseRndDeviation = "CanCloseRndDeviation";
    /// <summary>Record evidence that a method meets a requirement.</summary>
    public const string CanRecordRndMethodResult = "CanRecordRndMethodResult";
    /// <summary>Sign a method as validated.</summary>
    public const string CanValidateRndAnalyticalMethod = "CanValidateRndAnalyticalMethod";
    /// <summary>Record a stability sample as taken or missed.</summary>
    public const string CanPullRndStabilitySample = "CanPullRndStabilitySample";
    /// <summary>Sign the conclusion of a stability study.</summary>
    public const string CanCloseRndStabilityStudy = "CanCloseRndStabilityStudy";
    /// <summary>Start a transfer under its approved protocol.</summary>
    public const string CanStartRndTechnologyTransfer = "CanStartRndTechnologyTransfer";
    /// <summary>Sign a transfer as complete.</summary>
    public const string CanCompleteRndTechnologyTransfer = "CanCompleteRndTechnologyTransfer";
    /// <summary>Cancel a transfer.</summary>
    public const string CanCancelRndTechnologyTransfer = "CanCancelRndTechnologyTransfer";
    /// <summary>See the bills of materials and procedures R&amp;D handed over.</summary>
    public const string CanViewRndProductionDrafts = "CanViewRndProductionDrafts";
    /// <summary>Sign for Production, or refuse.</summary>
    public const string CanApproveRndProductionDraft = "CanApproveRndProductionDraft";
    /// <summary>Sign for Quality, which puts the draft into use, or refuse.</summary>
    public const string CanReleaseRndProductionDraft = "CanReleaseRndProductionDraft";

    // Finished Goods Warehouse
    public const string CanViewCustomers = "CanViewCustomers";
    public const string CanCreateCustomer = "CanCreateCustomer";
    public const string CanEditCustomer = "CanEditCustomer";
    public const string CanDeleteCustomer = "CanDeleteCustomer";
    public const string CanViewCustomerCreditStatus = "ViewCustomerCreditStatus";
    public const string CanManageCustomerContracts = "ManageCustomerContracts";
    /// <summary>Finance costing: product list prices and customer pricing agreements.</summary>
    public const string CanManageCosting = "ManageCosting";
    /// <summary>View price-list revisions and their prices.</summary>
    public const string CanViewCostingPriceList = "CanViewCostingPriceList";
    /// <summary>Prepare the first price-list revision for a division.</summary>
    public const string CanCreateCostingPriceList = "CanCreateCostingPriceList";
    /// <summary>Correct an editable price-list revision.</summary>
    public const string CanEditCostingPriceList = "CanEditCostingPriceList";
    /// <summary>Remove a price-list revision from use while retaining its history.</summary>
    public const string CanDeleteCostingPriceList = "CanDeleteCostingPriceList";
    /// <summary>Prepare a correction of an approved price-list revision for review.</summary>
    public const string CanCorrectCostingPriceList = "CanCorrectCostingPriceList";
    /// <summary>Prepare a replacement price-list revision.</summary>
    public const string CanReviseCostingPriceList = "CanReviseCostingPriceList";
    /// <summary>Submit a price-list revision for review.</summary>
    public const string CanSubmitCostingPriceList = "CanSubmitCostingPriceList";
    /// <summary>Confirm the review of a price-list revision.</summary>
    public const string CanReviewCostingPriceList = "CanReviewCostingPriceList";
    /// <summary>Return a price-list revision for correction.</summary>
    public const string CanReturnCostingPriceList = "CanReturnCostingPriceList";
    /// <summary>Approve an assigned price-list revision.</summary>
    public const string CanApproveCostingPriceList = "CanApproveCostingPriceList";
    /// <summary>Reject an assigned price-list revision.</summary>
    public const string CanRejectCostingPriceList = "CanRejectCostingPriceList";
    /// <summary>Return an assigned price-list revision for correction instead of approving or rejecting it.</summary>
    public const string CanReturnCostingPriceListApproval = "CanReturnCostingPriceListApproval";
    /// <summary>Print a price-list revision and its signatories.</summary>
    public const string CanPrintCostingPriceList = "CanPrintCostingPriceList";
    /// <summary>See landed costs, the invoices waiting for one, and the free zones fees.</summary>
    public const string CanViewLandedCosts = "CanViewLandedCosts";
    /// <summary>Work out and post the landed cost of a cleared supplier invoice.</summary>
    public const string CanPostLandedCost = "CanPostLandedCost";
    /// <summary>Share out billing sheet charges added after an invoice was costed.</summary>
    public const string CanPostLandedCostTopUp = "CanPostLandedCostTopUp";
    /// <summary>Cancel a landed cost posted this month, with a reason, so the invoice can be costed again.</summary>
    public const string CanCancelLandedCost = "CanCancelLandedCost";
    /// <summary>Look up what a unit of a material batch cost, by batch number.</summary>
    public const string CanViewMaterialBatchCosts = "CanViewMaterialBatchCosts";
    /// <summary>Set the free zones fee per sea container from a date on.</summary>
    public const string CanSetFreeZonesRate = "CanSetFreeZonesRate";
    /// <summary>See and print the raw and packaging materials costed in a month, by batch.</summary>
    public const string CanViewMaterialCostSchedule = "CanViewMaterialCostSchedule";
    /// <summary>See and print what the materials used in production in a month cost, by product.</summary>
    public const string CanViewProductCostingSchedule = "CanViewProductCostingSchedule";
    /// <summary>See the finance ledger companies one has access to.</summary>
    public const string CanViewFinanceCompanies = "CanViewFinanceCompanies";
    /// <summary>Create a finance ledger company.</summary>
    public const string CanCreateFinanceCompany = "CanCreateFinanceCompany";
    /// <summary>Change a finance ledger company's settings and add accounts from a setup pack.</summary>
    public const string CanEditFinanceCompanySettings = "CanEditFinanceCompanySettings";
    /// <summary>Choose who may work in a finance ledger company.</summary>
    public const string CanAssignFinanceCompanyAccess = "CanAssignFinanceCompanyAccess";
    /// <summary>See the chart of accounts.</summary>
    public const string CanViewFinanceAccounts = "CanViewFinanceAccounts";
    /// <summary>Add a ledger account.</summary>
    public const string CanCreateFinanceAccount = "CanCreateFinanceAccount";
    /// <summary>Rename a ledger account.</summary>
    public const string CanEditFinanceAccount = "CanEditFinanceAccount";
    /// <summary>Close a ledger account to new entries.</summary>
    public const string CanCloseFinanceAccount = "CanCloseFinanceAccount";
    /// <summary>Choose what a ledger account is used for by posting rules.</summary>
    public const string CanEditFinanceAccountRoles = "CanEditFinanceAccountRoles";
    /// <summary>See the ledger exchange rates.</summary>
    public const string CanViewFinanceRates = "CanViewFinanceRates";
    /// <summary>Enter a ledger exchange rate.</summary>
    public const string CanCreateFinanceRate = "CanCreateFinanceRate";
    /// <summary>Approve a ledger exchange rate another person entered.</summary>
    public const string CanApproveFinanceRate = "CanApproveFinanceRate";
    /// <summary>Reject a ledger exchange rate.</summary>
    public const string CanRejectFinanceRate = "CanRejectFinanceRate";
    /// <summary>See ledger entries.</summary>
    public const string CanViewFinanceEntries = "CanViewFinanceEntries";
    /// <summary>Prepare a ledger entry.</summary>
    public const string CanCreateFinanceEntry = "CanCreateFinanceEntry";
    /// <summary>Post a ledger entry another person prepared.</summary>
    public const string CanApproveFinanceEntry = "CanApproveFinanceEntry";
    /// <summary>Reject a ledger entry waiting for approval.</summary>
    public const string CanRejectFinanceEntry = "CanRejectFinanceEntry";
    /// <summary>Prepare the reversal of a posted ledger entry.</summary>
    public const string CanReverseFinanceEntry = "CanReverseFinanceEntry";
    /// <summary>See the trial balance, the profit and loss and the balance sheet.</summary>
    public const string CanViewFinanceStatements = "CanViewFinanceStatements";
    /// <summary>Take a trial balance, a profit and loss or a balance sheet out of ORYX.</summary>
    public const string CanExportFinanceStatements = "CanExportFinanceStatements";
    /// <summary>See what suppliers and other creditors are owed, and claims on suppliers.</summary>
    public const string CanViewFinancePayableItems = "CanViewFinancePayableItems";
    /// <summary>See what customers owe.</summary>
    public const string CanViewFinanceReceivableItems = "CanViewFinanceReceivableItems";
    /// <summary>Match payments and credits with bills and invoices.</summary>
    public const string CanAllocateFinancePayment = "CanAllocateFinancePayment";
    /// <summary>Undo the matching of payments with bills and invoices.</summary>
    public const string CanReverseFinanceAllocation = "CanReverseFinanceAllocation";
    /// <summary>See the customers and suppliers in a company's books.</summary>
    public const string CanViewFinanceParties = "CanViewFinanceParties";
    /// <summary>Add a customer or supplier to a company's books.</summary>
    public const string CanCreateFinanceParty = "CanCreateFinanceParty";
    /// <summary>Change the name or payment days of a customer or supplier in a company's books.</summary>
    public const string CanEditFinanceParty = "CanEditFinanceParty";
    /// <summary>See what stock is worth and what each batch cost.</summary>
    public const string CanViewFinanceStockValue = "CanViewFinanceStockValue";
    /// <summary>See which areas of daily work feed the books, what was kept and what the check found.</summary>
    public const string CanViewFinanceDailyWork = "CanViewFinanceDailyWork";
    /// <summary>Connect an area of daily work to the books of a company, or disconnect it.</summary>
    public const string CanSwitchFinanceDailyWork = "CanSwitchFinanceDailyWork";
    /// <summary>Compare daily records with the books now instead of at night.</summary>
    public const string CanRunFinanceDailyCheck = "CanRunFinanceDailyCheck";
    /// <summary>Bring a daily record the check found missing into the books.</summary>
    public const string CanRecordMissingFinanceFact = "CanRecordMissingFinanceFact";
    /// <summary>Settle a daily record ORYX could not decide, with a reason.</summary>
    public const string CanSettleFinanceDailyFact = "CanSettleFinanceDailyFact";
    /// <summary>See the hours of production batches.</summary>
    public const string CanViewFinanceBatchHours = "CanViewFinanceBatchHours";
    /// <summary>Enter the labour and work centre hours of a production batch.</summary>
    public const string CanCreateFinanceBatchHours = "CanCreateFinanceBatchHours";
    /// <summary>Approve hours another person entered, which charges them to the batch.</summary>
    public const string CanApproveFinanceBatchHours = "CanApproveFinanceBatchHours";
    /// <summary>Reject hours of a production batch.</summary>
    public const string CanRejectFinanceBatchHours = "CanRejectFinanceBatchHours";
    /// <summary>Follow goods and money from an invoice to the supplier's bill, and from a batch to its customers.</summary>
    public const string CanViewFinanceTrace = "CanViewFinanceTrace";
    /// <summary>See what a recall of a batch is worth: in stock, in production, sold and owed, by customer.</summary>
    public const string CanViewFinanceRecallValue = "CanViewFinanceRecallValue";
    /// <summary>See what batches and products earn.</summary>
    public const string CanViewFinanceBatchProfit = "CanViewFinanceBatchProfit";
    /// <summary>See the labour and overhead rates of a company's books.</summary>
    public const string CanViewFinanceProductionRates = "CanViewFinanceProductionRates";
    /// <summary>Enter a labour or overhead rate. Another person approves it.</summary>
    public const string CanCreateFinanceProductionRate = "CanCreateFinanceProductionRate";
    /// <summary>Approve a labour or overhead rate another person entered.</summary>
    public const string CanApproveFinanceProductionRate = "CanApproveFinanceProductionRate";
    /// <summary>Reject a labour or overhead rate.</summary>
    public const string CanRejectFinanceProductionRate = "CanRejectFinanceProductionRate";
    /// <summary>See the cost centres of a company's books.</summary>
    public const string CanViewFinanceCostCentres = "CanViewFinanceCostCentres";
    /// <summary>Add a cost centre to a company's books.</summary>
    public const string CanCreateFinanceCostCentre = "CanCreateFinanceCostCentre";
    /// <summary>Change a cost centre: its name, department or manager, and whether it is closed.</summary>
    public const string CanEditFinanceCostCentre = "CanEditFinanceCostCentre";
    /// <summary>See the finance settings of a company and their history.</summary>
    public const string CanViewFinanceSettings = "CanViewFinanceSettings";
    /// <summary>Ask to change a finance setting or a close task of a company. Another person approves it.</summary>
    public const string CanChangeFinanceSettings = "CanChangeFinanceSettings";
    /// <summary>Approve a change of a finance setting another person asked for.</summary>
    public const string CanApproveFinanceSettings = "CanApproveFinanceSettings";
    /// <summary>Reject a change of a finance setting.</summary>
    public const string CanRejectFinanceSettings = "CanRejectFinanceSettings";
    /// <summary>See the checks, signatures and history of the month close.</summary>
    public const string CanViewFinanceClose = "CanViewFinanceClose";
    /// <summary>Sign a task of the month close with its evidence.</summary>
    public const string CanSignFinanceCloseTask = "CanSignFinanceCloseTask";
    /// <summary>Post open balances in other currencies at the rate of the last day of a month.</summary>
    public const string CanPostFinanceRevaluation = "CanPostFinanceRevaluation";
    /// <summary>Close a month whose tasks other people signed.</summary>
    public const string CanCloseFinancePeriod = "CanCloseFinancePeriod";
    /// <summary>Ask to open a closed month again. Another person decides.</summary>
    public const string CanRequestFinancePeriodReopening = "CanRequestFinancePeriodReopening";
    /// <summary>Open a closed month again after another person asked.</summary>
    public const string CanApproveFinancePeriodReopening = "CanApproveFinancePeriodReopening";
    /// <summary>Reject a request to open a closed month again.</summary>
    public const string CanRejectFinancePeriodReopening = "CanRejectFinancePeriodReopening";
    /// <summary>Open the next financial year.</summary>
    public const string CanOpenFinanceYear = "CanOpenFinanceYear";
    /// <summary>Prepare the entry that moves the profit of a year to retained earnings.</summary>
    public const string CanPrepareFinanceYearTransfer = "CanPrepareFinanceYearTransfer";
    /// <summary>See the tax codes and rates of a company's books, and what tax a line would have.</summary>
    public const string CanViewFinanceTaxCodes = "CanViewFinanceTaxCodes";
    /// <summary>Enter a tax code or its next version. Another person approves it.</summary>
    public const string CanCreateFinanceTaxCode = "CanCreateFinanceTaxCode";
    /// <summary>Approve a tax code another person entered or brought in with a country pack.</summary>
    public const string CanApproveFinanceTaxCode = "CanApproveFinanceTaxCode";
    /// <summary>Reject a tax code.</summary>
    public const string CanRejectFinanceTaxCode = "CanRejectFinanceTaxCode";
    /// <summary>See the tax charged, claimed and kept back, beside the ledger accounts.</summary>
    public const string CanViewFinanceTaxReports = "CanViewFinanceTaxReports";
    /// <summary>Enter a purchase, sale or import with tax by hand. Another person approves its entry.</summary>
    public const string CanCreateFinanceTaxDocument = "CanCreateFinanceTaxDocument";
    /// <summary>Add the number of a tax invoice, a proof of export or a customer's certificate.</summary>
    public const string CanEditFinanceTaxEvidence = "CanEditFinanceTaxEvidence";
    /// <summary>Give a supplier a certificate for tax kept back.</summary>
    public const string CanIssueFinanceTaxCertificate = "CanIssueFinanceTaxCertificate";
    /// <summary>See the tax numbers and exemptions of customers and suppliers.</summary>
    public const string CanViewFinanceTaxParties = "CanViewFinanceTaxParties";
    /// <summary>Change the tax number or exemption of a customer or supplier.</summary>
    public const string CanEditFinanceTaxParty = "CanEditFinanceTaxParty";
    /// <summary>See tax returns, payments and what is due.</summary>
    public const string CanViewFinanceTaxReturns = "CanViewFinanceTaxReturns";
    /// <summary>Prepare a tax return and the entry that settles it.</summary>
    public const string CanCreateFinanceTaxReturn = "CanCreateFinanceTaxReturn";
    /// <summary>Approve a tax return another person prepared, which locks its month.</summary>
    public const string CanApproveFinanceTaxReturn = "CanApproveFinanceTaxReturn";
    /// <summary>Reject a tax return.</summary>
    public const string CanRejectFinanceTaxReturn = "CanRejectFinanceTaxReturn";
    /// <summary>Note the receipt of the tax office for a return a person filed.</summary>
    public const string CanRecordFinanceTaxFiling = "CanRecordFinanceTaxFiling";
    /// <summary>Record money paid to the tax office. Another person approves its entry.</summary>
    public const string CanCreateFinanceTaxPayment = "CanCreateFinanceTaxPayment";
    /// <summary>See income tax calculations and how tax treats each account.</summary>
    public const string CanViewFinanceIncomeTax = "CanViewFinanceIncomeTax";
    /// <summary>Prepare an income tax estimate or calculation.</summary>
    public const string CanCreateFinanceIncomeTax = "CanCreateFinanceIncomeTax";
    /// <summary>Approve an income tax calculation another person prepared.</summary>
    public const string CanApproveFinanceIncomeTax = "CanApproveFinanceIncomeTax";
    /// <summary>Reject an income tax calculation.</summary>
    public const string CanRejectFinanceIncomeTax = "CanRejectFinanceIncomeTax";
    /// <summary>Decide how the income tax calculation treats an account.</summary>
    public const string CanEditFinanceTaxAccountLabels = "CanEditFinanceTaxAccountLabels";
    /// <summary>See the bank accounts of a company, with only the end of each number.</summary>
    public const string CanViewFinanceBankAccounts = "CanViewFinanceBankAccounts";
    /// <summary>Add a bank account to a company's books. Another person approves it.</summary>
    public const string CanCreateFinanceBankAccount = "CanCreateFinanceBankAccount";
    /// <summary>Ask for other payment limits on a bank account. Another person approves them.</summary>
    public const string CanEditFinanceBankAccountLimits = "CanEditFinanceBankAccountLimits";
    /// <summary>Approve a bank account or new limits another person entered.</summary>
    public const string CanApproveFinanceBankAccount = "CanApproveFinanceBankAccount";
    /// <summary>Reject a bank account or new limits.</summary>
    public const string CanRejectFinanceBankAccount = "CanRejectFinanceBankAccount";
    /// <summary>Close a bank account, so no new payment, receipt or statement uses it.</summary>
    public const string CanCloseFinanceBankAccount = "CanCloseFinanceBankAccount";
    /// <summary>See full account numbers of the company and of its suppliers.</summary>
    public const string CanViewFinanceBankNumbers = "CanViewFinanceBankNumbers";
    /// <summary>See where suppliers are paid, with only the end of each number.</summary>
    public const string CanViewFinancePartyBankDetails = "CanViewFinancePartyBankDetails";
    /// <summary>Enter new bank or mobile money details of a supplier. Another person approves them.</summary>
    public const string CanCreateFinancePartyBankDetail = "CanCreateFinancePartyBankDetail";
    /// <summary>Approve supplier bank details another person entered, after calling the supplier.</summary>
    public const string CanApproveFinancePartyBankDetail = "CanApproveFinancePartyBankDetail";
    /// <summary>Reject supplier bank details.</summary>
    public const string CanRejectFinancePartyBankDetail = "CanRejectFinancePartyBankDetail";
    /// <summary>Stop the use of supplier bank details at once.</summary>
    public const string CanEndFinancePartyBankDetail = "CanEndFinancePartyBankDetail";
    /// <summary>See payment runs and where each payment stands.</summary>
    public const string CanViewFinancePaymentRuns = "CanViewFinancePaymentRuns";
    /// <summary>Choose bills to pay and prepare a payment run. Another person approves it.</summary>
    public const string CanCreateFinancePaymentRun = "CanCreateFinancePaymentRun";
    /// <summary>Approve a payment run another person prepared, or leave payments out of it.</summary>
    public const string CanApproveFinancePaymentRun = "CanApproveFinancePaymentRun";
    /// <summary>Reject a payment run.</summary>
    public const string CanRejectFinancePaymentRun = "CanRejectFinancePaymentRun";
    /// <summary>Make the payment file for the bank and check that a file is unchanged.</summary>
    public const string CanExportFinancePaymentFile = "CanExportFinancePaymentFile";
    /// <summary>Say that an approved payment was given to the bank or that a cheque was handed over.</summary>
    public const string CanSendFinancePayment = "CanSendFinancePayment";
    /// <summary>Confirm that the bank paid a payment, which posts it to the books.</summary>
    public const string CanConfirmFinancePaymentPaid = "CanConfirmFinancePaymentPaid";
    /// <summary>Record that a payment was not carried out, which frees its bills.</summary>
    public const string CanRecordFinancePaymentFailure = "CanRecordFinancePaymentFailure";
    /// <summary>Record that a paid payment came back, which opens its bills again.</summary>
    public const string CanRecordFinancePaymentReturn = "CanRecordFinancePaymentReturn";
    /// <summary>See which bills and suppliers must not be paid now, and why.</summary>
    public const string CanViewFinancePaymentHolds = "CanViewFinancePaymentHolds";
    /// <summary>Stop the payment of a bill or of everything owed to a supplier.</summary>
    public const string CanHoldFinancePayment = "CanHoldFinancePayment";
    /// <summary>Release a stopped bill or supplier for payment.</summary>
    public const string CanReleaseFinancePaymentHold = "CanReleaseFinancePaymentHold";
    /// <summary>See the money customers paid.</summary>
    public const string CanViewFinanceReceipts = "CanViewFinanceReceipts";
    /// <summary>Record money a customer paid into a bank account.</summary>
    public const string CanRecordFinanceReceipt = "CanRecordFinanceReceipt";
    /// <summary>Record that money a customer paid was taken back, such as a returned cheque.</summary>
    public const string CanRecordFinanceReceiptReturn = "CanRecordFinanceReceiptReturn";
    /// <summary>See bank statements, matches and reconciliations.</summary>
    public const string CanViewFinanceBankReconciliation = "CanViewFinanceBankReconciliation";
    /// <summary>Import a bank statement file.</summary>
    public const string CanImportFinanceBankStatement = "CanImportFinanceBankStatement";
    /// <summary>Match lines of the bank with lines of the ledger.</summary>
    public const string CanMatchFinanceBankLine = "CanMatchFinanceBankLine";
    /// <summary>Undo a match of bank and ledger lines.</summary>
    public const string CanUndoFinanceBankMatch = "CanUndoFinanceBankMatch";
    /// <summary>Post a bank charge or interest from a line of the bank.</summary>
    public const string CanPostFinanceBankCharge = "CanPostFinanceBankCharge";
    /// <summary>Write down why a line of the bank is not in the books yet.</summary>
    public const string CanExplainFinanceBankLine = "CanExplainFinanceBankLine";
    /// <summary>See money moved between the bank accounts of the company.</summary>
    public const string CanViewFinanceBankTransfers = "CanViewFinanceBankTransfers";
    /// <summary>Record money moved between two bank accounts of the company.</summary>
    public const string CanRecordFinanceBankTransfer = "CanRecordFinanceBankTransfer";
    /// <summary>See what a company chose about payments: waiting days and which steps need a second person.</summary>
    public const string CanViewFinancePaymentSettings = "CanViewFinancePaymentSettings";
    /// <summary>Ask for other payment settings. Another person approves them.</summary>
    public const string CanEditFinancePaymentSettings = "CanEditFinancePaymentSettings";
    /// <summary>Approve payment settings another person asked for.</summary>
    public const string CanApproveFinancePaymentSettings = "CanApproveFinancePaymentSettings";
    /// <summary>Reject payment settings.</summary>
    public const string CanRejectFinancePaymentSettings = "CanRejectFinancePaymentSettings";
    /// <summary>See how the payment file of a bank account is set up.</summary>
    public const string CanViewFinancePaymentFileSetups = "CanViewFinancePaymentFileSetups";
    /// <summary>Ask for another payment file set-up of a bank account. Another person approves it.</summary>
    public const string CanEditFinancePaymentFileSetup = "CanEditFinancePaymentFileSetup";
    /// <summary>Approve a payment file set-up another person asked for.</summary>
    public const string CanApproveFinancePaymentFileSetup = "CanApproveFinancePaymentFileSetup";
    /// <summary>Reject a payment file set-up.</summary>
    public const string CanRejectFinancePaymentFileSetup = "CanRejectFinancePaymentFileSetup";
    /// <summary>See receipts that wait for a second person.</summary>
    public const string CanViewWaitingFinanceReceipts = "CanViewWaitingFinanceReceipts";
    /// <summary>Approve a receipt another person recorded, which posts it.</summary>
    public const string CanApproveFinanceReceipt = "CanApproveFinanceReceipt";
    /// <summary>Reject a receipt that waits for approval.</summary>
    public const string CanRejectFinanceReceipt = "CanRejectFinanceReceipt";
    /// <summary>See bank transfers that wait for a second person.</summary>
    public const string CanViewWaitingFinanceBankTransfers = "CanViewWaitingFinanceBankTransfers";
    /// <summary>Approve a bank transfer another person recorded, which posts it.</summary>
    public const string CanApproveFinanceBankTransfer = "CanApproveFinanceBankTransfer";
    /// <summary>Reject a bank transfer that waits for approval.</summary>
    public const string CanRejectFinanceBankTransfer = "CanRejectFinanceBankTransfer";
    /// <summary>Prepare the reconciliation of a bank account. Another person approves it.</summary>
    public const string CanPrepareFinanceBankReconciliation = "CanPrepareFinanceBankReconciliation";
    /// <summary>Approve a bank reconciliation another person prepared.</summary>
    public const string CanApproveFinanceBankReconciliation = "CanApproveFinanceBankReconciliation";
    /// <summary>Reject a bank reconciliation.</summary>
    public const string CanRejectFinanceBankReconciliation = "CanRejectFinanceBankReconciliation";
    /// <summary>Open an approved bank reconciliation again, with a reason.</summary>
    public const string CanReopenFinanceBankReconciliation = "CanReopenFinanceBankReconciliation";
    /// <summary>See the cash position and the forecast.</summary>
    public const string CanViewFinanceCashPosition = "CanViewFinanceCashPosition";
    /// <summary>See the asset register, one asset, its history and its plan.</summary>
    public const string CanViewFinanceAssets = "CanViewFinanceAssets";
    /// <summary>Register a bought asset. Another person approves it.</summary>
    public const string CanCreateFinanceAsset = "CanCreateFinanceAsset";
    /// <summary>Bring in an asset the company had before ORYX. Another person approves it.</summary>
    public const string CanTakeOnFinanceAsset = "CanTakeOnFinanceAsset";
    /// <summary>Change the name, serial number, note or equipment link of an asset.</summary>
    public const string CanEditFinanceAssetDetails = "CanEditFinanceAssetDetails";
    /// <summary>Ask to add a cost to an asset.</summary>
    public const string CanAddFinanceAssetCost = "CanAddFinanceAssetCost";
    /// <summary>Ask to put a finished asset in use, which starts its depreciation.</summary>
    public const string CanPutFinanceAssetInUse = "CanPutFinanceAssetInUse";
    /// <summary>Ask to change the life, method or remaining value of an asset.</summary>
    public const string CanChangeFinanceAssetLife = "CanChangeFinanceAssetLife";
    /// <summary>Ask to revalue an asset.</summary>
    public const string CanRevalueFinanceAsset = "CanRevalueFinanceAsset";
    /// <summary>Ask to write an asset down to what can be recovered.</summary>
    public const string CanImpairFinanceAsset = "CanImpairFinanceAsset";
    /// <summary>Ask to take an earlier write-down of an asset back.</summary>
    public const string CanRestoreFinanceAssetValue = "CanRestoreFinanceAssetValue";
    /// <summary>Ask to sell or scrap an asset or a part of it.</summary>
    public const string CanDisposeFinanceAsset = "CanDisposeFinanceAsset";
    /// <summary>Ask to move an asset to another place, department or keeper.</summary>
    public const string CanMoveFinanceAsset = "CanMoveFinanceAsset";
    /// <summary>Approve a request about an asset that another person made. It is posted at once.</summary>
    public const string CanApproveFinanceAssetChange = "CanApproveFinanceAssetChange";
    /// <summary>Reject or withdraw a request about an asset.</summary>
    public const string CanRejectFinanceAssetChange = "CanRejectFinanceAssetChange";
    /// <summary>See the asset classes of a company.</summary>
    public const string CanViewFinanceAssetClasses = "CanViewFinanceAssetClasses";
    /// <summary>Add an asset class.</summary>
    public const string CanCreateFinanceAssetClass = "CanCreateFinanceAssetClass";
    /// <summary>Rename or close an asset class.</summary>
    public const string CanEditFinanceAssetClass = "CanEditFinanceAssetClass";
    /// <summary>Ask for other rules of an asset class: life, method, rate and tax class.</summary>
    public const string CanChangeFinanceAssetClassRules = "CanChangeFinanceAssetClassRules";
    /// <summary>Approve rules of an asset class that another person asked for.</summary>
    public const string CanApproveFinanceAssetClassRules = "CanApproveFinanceAssetClassRules";
    /// <summary>Reject or withdraw rules of an asset class.</summary>
    public const string CanRejectFinanceAssetClassRules = "CanRejectFinanceAssetClassRules";
    /// <summary>See the movements of assets and the register beside the ledger.</summary>
    public const string CanViewFinanceAssetReport = "CanViewFinanceAssetReport";
    /// <summary>See the months of depreciation.</summary>
    public const string CanViewFinanceDepreciation = "CanViewFinanceDepreciation";
    /// <summary>Prepare a month of depreciation.</summary>
    public const string CanPrepareFinanceDepreciation = "CanPrepareFinanceDepreciation";
    /// <summary>Approve a month of depreciation another person prepared. It is posted at once.</summary>
    public const string CanApproveFinanceDepreciation = "CanApproveFinanceDepreciation";
    /// <summary>Reject or withdraw a prepared month of depreciation.</summary>
    public const string CanRejectFinanceDepreciation = "CanRejectFinanceDepreciation";
    /// <summary>See the tax book of assets.</summary>
    public const string CanViewFinanceAssetTaxBook = "CanViewFinanceAssetTaxBook";
    /// <summary>Enter an opening balance of the tax book.</summary>
    public const string CanAddFinanceAssetTaxOpening = "CanAddFinanceAssetTaxOpening";
    /// <summary>Remove an opening balance of the tax book that no approved year used.</summary>
    public const string CanRemoveFinanceAssetTaxOpening = "CanRemoveFinanceAssetTaxOpening";
    /// <summary>Prepare the capital allowances of a year.</summary>
    public const string CanPrepareFinanceAssetTaxYear = "CanPrepareFinanceAssetTaxYear";
    /// <summary>Approve the capital allowances another person prepared.</summary>
    public const string CanApproveFinanceAssetTaxYear = "CanApproveFinanceAssetTaxYear";
    /// <summary>Reject prepared capital allowances.</summary>
    public const string CanRejectFinanceAssetTaxYear = "CanRejectFinanceAssetTaxYear";
    /// <summary>See the counts of assets.</summary>
    public const string CanViewFinanceAssetCounts = "CanViewFinanceAssetCounts";
    /// <summary>Start a count of assets.</summary>
    public const string CanStartFinanceAssetCount = "CanStartFinanceAssetCount";
    /// <summary>Write down what was found in a count of assets.</summary>
    public const string CanCountFinanceAssets = "CanCountFinanceAssets";
    /// <summary>Approve a count that other people did.</summary>
    public const string CanApproveFinanceAssetCount = "CanApproveFinanceAssetCount";
    /// <summary>See the leases of a company, their schedules and payments.</summary>
    public const string CanViewFinanceLeases = "CanViewFinanceLeases";
    /// <summary>Enter a lease. Another person approves it.</summary>
    public const string CanCreateFinanceLease = "CanCreateFinanceLease";
    /// <summary>Approve a lease another person entered. It is posted at once.</summary>
    public const string CanApproveFinanceLease = "CanApproveFinanceLease";
    /// <summary>Reject or withdraw an entered lease.</summary>
    public const string CanRejectFinanceLease = "CanRejectFinanceLease";
    /// <summary>Record a payment of a lease. Another person approves it.</summary>
    public const string CanRecordFinanceLeasePayment = "CanRecordFinanceLeasePayment";
    /// <summary>Ask to change the term, the payments or the size of a lease.</summary>
    public const string CanChangeFinanceLease = "CanChangeFinanceLease";
    /// <summary>Ask to end a lease early.</summary>
    public const string CanEndFinanceLease = "CanEndFinanceLease";
    /// <summary>See which leases may stay off the balance sheet, and every change of that rule.</summary>
    public const string CanViewFinanceLeaseRules = "CanViewFinanceLeaseRules";
    /// <summary>Ask for other limits for leases off the balance sheet.</summary>
    public const string CanChangeFinanceLeaseRules = "CanChangeFinanceLeaseRules";
    /// <summary>Approve limits for leases that another person asked for.</summary>
    public const string CanApproveFinanceLeaseRules = "CanApproveFinanceLeaseRules";
    /// <summary>Reject or withdraw limits for leases.</summary>
    public const string CanRejectFinanceLeaseRules = "CanRejectFinanceLeaseRules";
    /// <summary>Approve a payment or a change of a lease that another person entered. It is posted at once.</summary>
    public const string CanApproveFinanceLeaseChange = "CanApproveFinanceLeaseChange";
    /// <summary>Reject or withdraw a payment or a change of a lease.</summary>
    public const string CanRejectFinanceLeaseChange = "CanRejectFinanceLeaseChange";
    /// <summary>See the months of lease interest.</summary>
    public const string CanViewFinanceLeaseInterest = "CanViewFinanceLeaseInterest";
    /// <summary>Prepare a month of lease interest and exchange differences.</summary>
    public const string CanPrepareFinanceLeaseInterest = "CanPrepareFinanceLeaseInterest";
    /// <summary>Approve a month of lease interest another person prepared. It is posted at once.</summary>
    public const string CanApproveFinanceLeaseInterest = "CanApproveFinanceLeaseInterest";
    /// <summary>Reject or withdraw a prepared month of lease interest.</summary>
    public const string CanRejectFinanceLeaseInterest = "CanRejectFinanceLeaseInterest";
    /// <summary>See the lease figures for the notes of the statements.</summary>
    public const string CanViewFinanceLeaseReport = "CanViewFinanceLeaseReport";
    /// <summary>See payrolls in a company's books, as totals only.</summary>
    public const string CanViewFinancePayroll = "CanViewFinancePayroll";
    /// <summary>Bring an approved ORYX payroll run into a company's books. Another person approves it.</summary>
    public const string CanImportFinancePayrollRun = "CanImportFinancePayrollRun";
    /// <summary>Bring payroll totals into a company's books from a sheet. Another person approves it.</summary>
    public const string CanUploadFinancePayrollSheet = "CanUploadFinancePayrollSheet";
    /// <summary>Approve a payroll for a company's books, brought in by another person.</summary>
    public const string CanApproveFinancePayroll = "CanApproveFinancePayroll";
    /// <summary>Reject a payroll that waits for a company's books.</summary>
    public const string CanRejectFinancePayroll = "CanRejectFinancePayroll";
    /// <summary>See what a company still owes to staff, tax, social security and pension bodies, and what staff owe, as totals.</summary>
    public const string CanViewFinancePayrollDebts = "CanViewFinancePayrollDebts";
    /// <summary>See which accounts pay items and departments go to.</summary>
    public const string CanViewFinancePayrollMapping = "CanViewFinancePayrollMapping";
    /// <summary>Choose which accounts pay items and departments go to.</summary>
    public const string CanEditFinancePayrollMapping = "CanEditFinancePayrollMapping";
    /// <summary>Ask for another number of people a payroll figure must stand for. Another person approves it.</summary>
    public const string CanEditFinancePayrollPrivacy = "CanEditFinancePayrollPrivacy";
    /// <summary>Approve a change of the fewest people a payroll figure may stand for, asked for by another person.</summary>
    public const string CanApproveFinancePayrollPrivacy = "CanApproveFinancePayrollPrivacy";
    /// <summary>Reject a change of the fewest people a payroll figure may stand for.</summary>
    public const string CanRejectFinancePayrollPrivacy = "CanRejectFinancePayrollPrivacy";
    /// <summary>See what is set aside for leave and the end of service, as totals.</summary>
    public const string CanViewFinanceStaffProvisions = "CanViewFinanceStaffProvisions";
    /// <summary>Enter what is owed for leave or the end of service. Another person approves it.</summary>
    public const string CanCreateFinanceStaffProvision = "CanCreateFinanceStaffProvision";
    /// <summary>Approve an amount for leave or the end of service entered by another person.</summary>
    public const string CanApproveFinanceStaffProvision = "CanApproveFinanceStaffProvision";
    /// <summary>Reject an amount for leave or the end of service.</summary>
    public const string CanRejectFinanceStaffProvision = "CanRejectFinanceStaffProvision";
    /// <summary>Compare the actual cost of production labour with the approved rates.</summary>
    public const string CanViewFinanceLabourCost = "CanViewFinanceLabourCost";
    /// <summary>See every budget, forecast and comparison with the ledger.</summary>
    public const string CanViewFinanceBudgets = "CanViewFinanceBudgets";
    /// <summary>See the budget and spending of the cost centres the person manages, and no others.</summary>
    public const string CanViewFinanceOwnBudget = "CanViewFinanceOwnBudget";
    /// <summary>Start a budget or a revision of one.</summary>
    public const string CanCreateFinanceBudget = "CanCreateFinanceBudget";
    /// <summary>Change or discard a draft budget.</summary>
    public const string CanEditFinanceBudget = "CanEditFinanceBudget";
    /// <summary>Load the lines of a draft budget from a file.</summary>
    public const string CanImportFinanceBudget = "CanImportFinanceBudget";
    /// <summary>Take a budget out as a file.</summary>
    public const string CanExportFinanceBudget = "CanExportFinanceBudget";
    /// <summary>Send a draft budget for approval.</summary>
    public const string CanSubmitFinanceBudget = "CanSubmitFinanceBudget";
    /// <summary>Approve a budget another person prepared.</summary>
    public const string CanApproveFinanceBudget = "CanApproveFinanceBudget";
    /// <summary>Reject a budget.</summary>
    public const string CanRejectFinanceBudget = "CanRejectFinanceBudget";
    /// <summary>Ask to move budget between accounts or cost centres.</summary>
    public const string CanCreateFinanceBudgetTransfer = "CanCreateFinanceBudgetTransfer";
    /// <summary>Approve a move of budget another person asked for.</summary>
    public const string CanApproveFinanceBudgetTransfer = "CanApproveFinanceBudgetTransfer";
    /// <summary>Reject a move of budget.</summary>
    public const string CanRejectFinanceBudgetTransfer = "CanRejectFinanceBudgetTransfer";
    /// <summary>Start a forecast.</summary>
    public const string CanCreateFinanceForecast = "CanCreateFinanceForecast";
    /// <summary>Change or discard a draft forecast.</summary>
    public const string CanEditFinanceForecast = "CanEditFinanceForecast";
    /// <summary>Send a draft forecast for approval.</summary>
    public const string CanSubmitFinanceForecast = "CanSubmitFinanceForecast";
    /// <summary>Approve a forecast another person prepared.</summary>
    public const string CanApproveFinanceForecast = "CanApproveFinanceForecast";
    /// <summary>Reject a forecast.</summary>
    public const string CanRejectFinanceForecast = "CanRejectFinanceForecast";
    /// <summary>Ask for a rule about what happens when a request or an order is over budget.</summary>
    public const string CanEditFinanceBudgetRules = "CanEditFinanceBudgetRules";
    /// <summary>Approve a rule for going over budget another person asked for.</summary>
    public const string CanApproveFinanceBudgetRules = "CanApproveFinanceBudgetRules";
    /// <summary>Reject a rule for going over budget.</summary>
    public const string CanRejectFinanceBudgetRules = "CanRejectFinanceBudgetRules";
    /// <summary>Let another person's request or order go over a budget that stops it.</summary>
    public const string CanApproveFinanceOverBudget = "CanApproveFinanceOverBudget";
    /// <summary>See bank facilities, their limits and what uses them.</summary>
    public const string CanViewFinanceFacilities = "CanViewFinanceFacilities";
    /// <summary>Add a bank facility. Another person approves its limit.</summary>
    public const string CanCreateFinanceFacility = "CanCreateFinanceFacility";
    /// <summary>Prepare a new limit for a bank facility.</summary>
    public const string CanEditFinanceFacilityLimit = "CanEditFinanceFacilityLimit";
    /// <summary>Approve a facility limit another person prepared.</summary>
    public const string CanApproveFinanceFacilityLimit = "CanApproveFinanceFacilityLimit";
    /// <summary>Reject a facility limit.</summary>
    public const string CanRejectFinanceFacilityLimit = "CanRejectFinanceFacilityLimit";
    /// <summary>Close a bank facility nothing uses any more.</summary>
    public const string CanCloseFinanceFacility = "CanCloseFinanceFacility";
    /// <summary>See loans and what happened to them.</summary>
    public const string CanViewFinanceLoans = "CanViewFinanceLoans";
    /// <summary>Prepare a loan. Another person approves it.</summary>
    public const string CanCreateFinanceLoan = "CanCreateFinanceLoan";
    /// <summary>Approve a loan another person prepared.</summary>
    public const string CanApproveFinanceLoan = "CanApproveFinanceLoan";
    /// <summary>Reject a loan.</summary>
    public const string CanRejectFinanceLoan = "CanRejectFinanceLoan";
    /// <summary>Prepare new terms for a loan.</summary>
    public const string CanEditFinanceLoanTerms = "CanEditFinanceLoanTerms";
    /// <summary>Approve new terms of a loan another person prepared.</summary>
    public const string CanApproveFinanceLoanTerms = "CanApproveFinanceLoanTerms";
    /// <summary>Reject new terms of a loan.</summary>
    public const string CanRejectFinanceLoanTerms = "CanRejectFinanceLoanTerms";
    /// <summary>Close a loan with nothing left on it.</summary>
    public const string CanCloseFinanceLoan = "CanCloseFinanceLoan";
    /// <summary>Record money drawn from a loan.</summary>
    public const string CanRecordFinanceLoanDrawing = "CanRecordFinanceLoanDrawing";
    /// <summary>Enter a repayment the bank took. Another person approves it.</summary>
    public const string CanCreateFinanceLoanRepayment = "CanCreateFinanceLoanRepayment";
    /// <summary>Post interest of loans and split them by due date.</summary>
    public const string CanPostFinanceLoanInterest = "CanPostFinanceLoanInterest";
    /// <summary>See letter of credit or collections and what happened to them.</summary>
    public const string CanViewFinanceTradeCredits = "CanViewFinanceTradeCredits";
    /// <summary>Prepare a letter of credit or collection. Another person approves it.</summary>
    public const string CanCreateFinanceTradeCredit = "CanCreateFinanceTradeCredit";
    /// <summary>Approve a letter of credit or collection another person prepared.</summary>
    public const string CanApproveFinanceTradeCredit = "CanApproveFinanceTradeCredit";
    /// <summary>Reject a letter of credit or collection.</summary>
    public const string CanRejectFinanceTradeCredit = "CanRejectFinanceTradeCredit";
    /// <summary>Prepare new terms for a letter of credit or collection.</summary>
    public const string CanEditFinanceTradeCreditTerms = "CanEditFinanceTradeCreditTerms";
    /// <summary>Approve new terms of a letter of credit or collection another person prepared.</summary>
    public const string CanApproveFinanceTradeCreditTerms = "CanApproveFinanceTradeCreditTerms";
    /// <summary>Reject new terms of a letter of credit or collection.</summary>
    public const string CanRejectFinanceTradeCreditTerms = "CanRejectFinanceTradeCreditTerms";
    /// <summary>Close a letter of credit or collection with nothing left on it.</summary>
    public const string CanCloseFinanceTradeCredit = "CanCloseFinanceTradeCredit";
    /// <summary>Record that a bank received, issued or amended a letter of credit.</summary>
    public const string CanRecordFinanceTradeCreditBankStep = "CanRecordFinanceTradeCreditBankStep";
    /// <summary>Enter papers that arrived at the bank.</summary>
    public const string CanReceiveFinanceTradeDocuments = "CanReceiveFinanceTradeDocuments";
    /// <summary>Accept papers that agree with the credit.</summary>
    public const string CanAcceptFinanceTradeDocuments = "CanAcceptFinanceTradeDocuments";
    /// <summary>Accept papers that differ from the credit, which gives up a protection.</summary>
    public const string CanAcceptFinanceTradeDocumentDifferences = "CanAcceptFinanceTradeDocumentDifferences";
    /// <summary>Refuse papers.</summary>
    public const string CanRefuseFinanceTradeDocuments = "CanRefuseFinanceTradeDocuments";
    /// <summary>Enter the payment of accepted papers. Another person approves it.</summary>
    public const string CanCreateFinanceTradeDocumentPayment = "CanCreateFinanceTradeDocumentPayment";
    /// <summary>See guarantees and what happened to them.</summary>
    public const string CanViewFinanceGuarantees = "CanViewFinanceGuarantees";
    /// <summary>Prepare a guarantee. Another person approves it.</summary>
    public const string CanCreateFinanceGuarantee = "CanCreateFinanceGuarantee";
    /// <summary>Approve a guarantee another person prepared.</summary>
    public const string CanApproveFinanceGuarantee = "CanApproveFinanceGuarantee";
    /// <summary>Reject a guarantee.</summary>
    public const string CanRejectFinanceGuarantee = "CanRejectFinanceGuarantee";
    /// <summary>Prepare new terms for a guarantee.</summary>
    public const string CanEditFinanceGuaranteeTerms = "CanEditFinanceGuaranteeTerms";
    /// <summary>Approve new terms of a guarantee another person prepared.</summary>
    public const string CanApproveFinanceGuaranteeTerms = "CanApproveFinanceGuaranteeTerms";
    /// <summary>Reject new terms of a guarantee.</summary>
    public const string CanRejectFinanceGuaranteeTerms = "CanRejectFinanceGuaranteeTerms";
    /// <summary>Close a guarantee with nothing left on it.</summary>
    public const string CanCloseFinanceGuarantee = "CanCloseFinanceGuarantee";
    /// <summary>Record that a bank received, issued or amended a guarantee.</summary>
    public const string CanRecordFinanceGuaranteeBankStep = "CanRecordFinanceGuaranteeBankStep";
    /// <summary>Enter that a guarantee was called. Another person approves it.</summary>
    public const string CanCreateFinanceGuaranteeCall = "CanCreateFinanceGuaranteeCall";
    /// <summary>Enter a fee a bank took for a loan, credit, guarantee or facility. Another person approves it.</summary>
    public const string CanCreateFinanceBankFee = "CanCreateFinanceBankFee";
    /// <summary>Enter a deposit paid to a bank. Another person approves it.</summary>
    public const string CanCreateFinanceMarginPayment = "CanCreateFinanceMarginPayment";
    /// <summary>Record a deposit a bank gave back.</summary>
    public const string CanRecordFinanceMarginReturn = "CanRecordFinanceMarginReturn";
    /// <summary>See what banks took for loans and trade credit.</summary>
    public const string CanViewFinanceFundingPayments = "CanViewFinanceFundingPayments";
    /// <summary>Approve what a bank took, entered by another person.</summary>
    public const string CanApproveFinanceFundingPayment = "CanApproveFinanceFundingPayment";
    /// <summary>Reject what was entered as taken by a bank.</summary>
    public const string CanRejectFinanceFundingPayment = "CanRejectFinanceFundingPayment";
    /// <summary>See repayments, papers and end dates that are due soon.</summary>
    public const string CanViewFinanceFundingDue = "CanViewFinanceFundingDue";
    /// <summary>See that loans and trade credit equal their accounts.</summary>
    public const string CanViewFinanceFundingProof = "CanViewFinanceFundingProof";
    /// <summary>See promises to banks and their figures.</summary>
    public const string CanViewFinanceCovenants = "CanViewFinanceCovenants";
    /// <summary>Add a promise to a bank.</summary>
    public const string CanCreateFinanceCovenant = "CanCreateFinanceCovenant";
    /// <summary>Confirm the figure of a promise on its test day.</summary>
    public const string CanConfirmFinanceCovenantTest = "CanConfirmFinanceCovenantTest";
    /// <summary>End a promise to a bank.</summary>
    public const string CanEndFinanceCovenant = "CanEndFinanceCovenant";
    /// <summary>See the settings for loans and trade credit.</summary>
    public const string CanViewFinanceFundingSettings = "CanViewFinanceFundingSettings";
    /// <summary>Prepare new settings for loans and trade credit.</summary>
    public const string CanEditFinanceFundingSettings = "CanEditFinanceFundingSettings";
    /// <summary>Approve settings for loans and trade credit another person prepared.</summary>
    public const string CanApproveFinanceFundingSettings = "CanApproveFinanceFundingSettings";
    /// <summary>Reject settings for loans and trade credit.</summary>
    public const string CanRejectFinanceFundingSettings = "CanRejectFinanceFundingSettings";
    /// <summary>See supplier rebate agreements, what they earn, and their claims.</summary>
    public const string CanViewFinanceRebates = "CanViewFinanceRebates";
    /// <summary>Enter a supplier rebate agreement. Another person approves it.</summary>
    public const string CanCreateFinanceRebateAgreement = "CanCreateFinanceRebateAgreement";
    /// <summary>Approve a supplier rebate agreement another person entered.</summary>
    public const string CanApproveFinanceRebateAgreement = "CanApproveFinanceRebateAgreement";
    /// <summary>Reject a supplier rebate agreement.</summary>
    public const string CanRejectFinanceRebateAgreement = "CanRejectFinanceRebateAgreement";
    /// <summary>End an approved supplier rebate agreement early, with a reason.</summary>
    public const string CanEndFinanceRebateAgreement = "CanEndFinanceRebateAgreement";
    /// <summary>Prepare the rebate to record for purchases so far. Another person approves it.</summary>
    public const string CanCreateFinanceRebateAccrual = "CanCreateFinanceRebateAccrual";
    /// <summary>Approve a recorded rebate another person prepared, which posts it to the cost of the goods.</summary>
    public const string CanApproveFinanceRebateAccrual = "CanApproveFinanceRebateAccrual";
    /// <summary>Reject a recorded rebate that waits for approval.</summary>
    public const string CanRejectFinanceRebateAccrual = "CanRejectFinanceRebateAccrual";
    /// <summary>Claim an earned rebate from the supplier.</summary>
    public const string CanCreateFinanceRebateClaim = "CanCreateFinanceRebateClaim";
    /// <summary>Record the credit note a supplier gave for a rebate claim.</summary>
    public const string CanCreateFinanceRebateCredit = "CanCreateFinanceRebateCredit";
    /// <summary>Prepare the difference between a rebate claim and what the supplier gives. Another person approves it.</summary>
    public const string CanCreateFinanceRebateDifference = "CanCreateFinanceRebateDifference";
    /// <summary>Approve a difference on a rebate claim another person prepared.</summary>
    public const string CanApproveFinanceRebateDifference = "CanApproveFinanceRebateDifference";
    /// <summary>Reject a difference on a rebate claim.</summary>
    public const string CanRejectFinanceRebateDifference = "CanRejectFinanceRebateDifference";
    /// <summary>See credit limits, what customers owe in total, and customers on hold.</summary>
    public const string CanViewFinanceCredit = "CanViewFinanceCredit";
    /// <summary>Ask for a new credit limit of a customer.</summary>
    public const string CanCreateFinanceCreditLimit = "CanCreateFinanceCreditLimit";
    /// <summary>Approve a credit limit another person asked for.</summary>
    public const string CanApproveFinanceCreditLimit = "CanApproveFinanceCreditLimit";
    /// <summary>Reject a credit limit.</summary>
    public const string CanRejectFinanceCreditLimit = "CanRejectFinanceCreditLimit";
    /// <summary>See when customers are on hold and what that does to deliveries.</summary>
    public const string CanViewFinanceCreditRule = "CanViewFinanceCreditRule";
    /// <summary>Ask for a change of when customers are on hold.</summary>
    public const string CanEditFinanceCreditRule = "CanEditFinanceCreditRule";
    /// <summary>Approve a change of when customers are on hold.</summary>
    public const string CanApproveFinanceCreditRule = "CanApproveFinanceCreditRule";
    /// <summary>Reject a change of when customers are on hold.</summary>
    public const string CanRejectFinanceCreditRule = "CanRejectFinanceCreditRule";
    /// <summary>Ask to let goods leave for a customer on hold.</summary>
    public const string CanCreateFinanceCreditRelease = "CanCreateFinanceCreditRelease";
    /// <summary>Approve that goods leave for a customer on hold.</summary>
    public const string CanApproveFinanceCreditRelease = "CanApproveFinanceCreditRelease";
    /// <summary>Reject a release of a customer on hold.</summary>
    public const string CanRejectFinanceCreditRelease = "CanRejectFinanceCreditRelease";
    /// <summary>End a release before its last day.</summary>
    public const string CanEndFinanceCreditRelease = "CanEndFinanceCreditRelease";
    /// <summary>See before dispatch whether the customer of a delivery is on hold. It shows no amounts.</summary>
    public const string CanViewFinanceDeliveryCredit = "CanViewFinanceDeliveryCredit";
    /// <summary>See whom to remind, reminders, notes and promises to pay.</summary>
    public const string CanViewFinanceCollections = "CanViewFinanceCollections";
    /// <summary>Write down what was said with a customer.</summary>
    public const string CanCreateFinanceCollectionNote = "CanCreateFinanceCollectionNote";
    /// <summary>Record a promise to pay.</summary>
    public const string CanCreateFinancePromise = "CanCreateFinancePromise";
    /// <summary>Cancel a promise to pay.</summary>
    public const string CanCancelFinancePromise = "CanCancelFinancePromise";
    /// <summary>Change the levels and texts of reminders.</summary>
    public const string CanEditFinanceReminderLevels = "CanEditFinanceReminderLevels";
    /// <summary>Prepare a reminder for a customer.</summary>
    public const string CanCreateFinanceReminder = "CanCreateFinanceReminder";
    /// <summary>Say that a prepared reminder was sent.</summary>
    public const string CanConfirmFinanceReminder = "CanConfirmFinanceReminder";
    /// <summary>Cancel a prepared reminder.</summary>
    public const string CanCancelFinanceReminder = "CanCancelFinanceReminder";
    /// <summary>See the statement of a customer.</summary>
    public const string CanViewFinanceCustomerStatement = "CanViewFinanceCustomerStatement";
    /// <summary>Print or download the statement of a customer.</summary>
    public const string CanExportFinanceCustomerStatement = "CanExportFinanceCustomerStatement";
    /// <summary>See invoices that customers do not agree with.</summary>
    public const string CanViewFinanceDisputes = "CanViewFinanceDisputes";
    /// <summary>Record that a customer does not agree with an invoice.</summary>
    public const string CanCreateFinanceDispute = "CanCreateFinanceDispute";
    /// <summary>Give a dispute to another person.</summary>
    public const string CanAssignFinanceDispute = "CanAssignFinanceDispute";
    /// <summary>Record how a dispute ended.</summary>
    public const string CanSettleFinanceDispute = "CanSettleFinanceDispute";
    /// <summary>See expected losses on customers and their rates.</summary>
    public const string CanViewFinanceExpectedLosses = "CanViewFinanceExpectedLosses";
    /// <summary>Ask for new rates of expected losses.</summary>
    public const string CanEditFinanceLossRates = "CanEditFinanceLossRates";
    /// <summary>Approve rates of expected losses.</summary>
    public const string CanApproveFinanceLossRates = "CanApproveFinanceLossRates";
    /// <summary>Reject rates of expected losses.</summary>
    public const string CanRejectFinanceLossRates = "CanRejectFinanceLossRates";
    /// <summary>Prepare the expected losses of a month.</summary>
    public const string CanCreateFinanceExpectedLoss = "CanCreateFinanceExpectedLoss";
    /// <summary>Approve the expected losses of a month, which posts them.</summary>
    public const string CanApproveFinanceExpectedLoss = "CanApproveFinanceExpectedLoss";
    /// <summary>Reject the expected losses of a month.</summary>
    public const string CanRejectFinanceExpectedLoss = "CanRejectFinanceExpectedLoss";
    /// <summary>See invoices that were written off and money that came back.</summary>
    public const string CanViewFinanceWriteOffs = "CanViewFinanceWriteOffs";
    /// <summary>Ask to write off an invoice.</summary>
    public const string CanCreateFinanceWriteOff = "CanCreateFinanceWriteOff";
    /// <summary>Approve a write-off, which posts it.</summary>
    public const string CanApproveFinanceWriteOff = "CanApproveFinanceWriteOff";
    /// <summary>Reject a write-off.</summary>
    public const string CanRejectFinanceWriteOff = "CanRejectFinanceWriteOff";
    /// <summary>Record that a customer pays after a write-off.</summary>
    public const string CanCreateFinanceWriteOffRecovery = "CanCreateFinanceWriteOffRecovery";
    /// <summary>Approve that a written-off debt comes back, which posts it.</summary>
    public const string CanApproveFinanceWriteOffRecovery = "CanApproveFinanceWriteOffRecovery";
    /// <summary>Reject that a written-off debt comes back.</summary>
    public const string CanRejectFinanceWriteOffRecovery = "CanRejectFinanceWriteOffRecovery";
    /// <summary>Fill a practice company with the sample story.</summary>
    public const string CanLoadFinanceSampleData = "CanLoadFinanceSampleData";
    /// <summary>Remove every entry, rate and fact of a practice company.</summary>
    public const string CanResetFinancePracticeCompany = "CanResetFinancePracticeCompany";
    /// <summary>See how facts from daily work become ledger entries.</summary>
    public const string CanViewFinancePostingRules = "CanViewFinancePostingRules";
    /// <summary>Prepare a new version of a posting rule.</summary>
    public const string CanCreateFinancePostingRule = "CanCreateFinancePostingRule";
    /// <summary>Approve a posting rule another person prepared.</summary>
    public const string CanApproveFinancePostingRule = "CanApproveFinancePostingRule";
    /// <summary>Reject a posting rule.</summary>
    public const string CanRejectFinancePostingRule = "CanRejectFinancePostingRule";
    /// <summary>See the facts saved for the ledger and why any of them wait.</summary>
    public const string CanViewFinanceWaitingEvents = "CanViewFinanceWaitingEvents";
    /// <summary>Try again to post a fact.</summary>
    public const string CanRetryFinanceWaitingEvent = "CanRetryFinanceWaitingEvent";
    /// <summary>Set aside a fact that should not be posted, with a reason.</summary>
    public const string CanDismissFinanceWaitingEvent = "CanDismissFinanceWaitingEvent";
    /// <summary>See one's own expense claims and advances.</summary>
    public const string CanViewOwnFinanceExpenses = "CanViewOwnFinanceExpenses";
    /// <summary>See the expense claims of every employee.</summary>
    public const string CanViewFinanceExpenseClaims = "CanViewFinanceExpenseClaims";
    /// <summary>Start an expense claim.</summary>
    public const string CanCreateFinanceExpenseClaim = "CanCreateFinanceExpenseClaim";
    /// <summary>Change one's own claim before it is sent.</summary>
    public const string CanEditFinanceExpenseClaim = "CanEditFinanceExpenseClaim";
    /// <summary>Send one's own claim for approval.</summary>
    public const string CanSubmitFinanceExpenseClaim = "CanSubmitFinanceExpenseClaim";
    /// <summary>Enter a claim or ask for an advance for another employee.</summary>
    public const string CanEnterFinanceExpensesForOthers = "CanEnterFinanceExpensesForOthers";
    /// <summary>Take back one's own claim, advance request, bill or petty cash document before it is decided.</summary>
    public const string CanWithdrawFinanceExpenseDocument = "CanWithdrawFinanceExpenseDocument";
    /// <summary>Approve an expense claim of another person.</summary>
    public const string CanApproveFinanceExpenseClaim = "CanApproveFinanceExpenseClaim";
    /// <summary>Reject an expense claim.</summary>
    public const string CanRejectFinanceExpenseClaim = "CanRejectFinanceExpenseClaim";
    /// <summary>Approve a document in spite of its warnings, with a reason.</summary>
    public const string CanApproveFinanceExpenseException = "CanApproveFinanceExpenseException";
    /// <summary>Add a photo or scan of a receipt.</summary>
    public const string CanUploadFinanceExpenseReceipt = "CanUploadFinanceExpenseReceipt";
    /// <summary>Open the receipts one may see.</summary>
    public const string CanViewFinanceExpenseReceipt = "CanViewFinanceExpenseReceipt";
    /// <summary>See the advances of every employee.</summary>
    public const string CanViewFinanceStaffAdvances = "CanViewFinanceStaffAdvances";
    /// <summary>Ask for an advance.</summary>
    public const string CanCreateFinanceStaffAdvance = "CanCreateFinanceStaffAdvance";
    /// <summary>Approve an advance.</summary>
    public const string CanApproveFinanceStaffAdvance = "CanApproveFinanceStaffAdvance";
    /// <summary>Reject an advance.</summary>
    public const string CanRejectFinanceStaffAdvance = "CanRejectFinanceStaffAdvance";
    /// <summary>Record that an approved advance was paid out.</summary>
    public const string CanPayFinanceStaffAdvance = "CanPayFinanceStaffAdvance";
    /// <summary>Record money of an advance that was given back.</summary>
    public const string CanCreateFinanceAdvanceReturn = "CanCreateFinanceAdvanceReturn";
    /// <summary>Approve money of an advance that was given back.</summary>
    public const string CanApproveFinanceAdvanceReturn = "CanApproveFinanceAdvanceReturn";
    /// <summary>Reject money of an advance that was given back.</summary>
    public const string CanRejectFinanceAdvanceReturn = "CanRejectFinanceAdvanceReturn";
    /// <summary>See petty cash boxes and what happened to them.</summary>
    public const string CanViewFinancePettyCash = "CanViewFinancePettyCash";
    /// <summary>Add a petty cash box.</summary>
    public const string CanCreateFinancePettyCashBox = "CanCreateFinancePettyCashBox";
    /// <summary>Change or close a petty cash box.</summary>
    public const string CanEditFinancePettyCashBox = "CanEditFinancePettyCashBox";
    /// <summary>Record a payment from petty cash.</summary>
    public const string CanCreateFinancePettyCashVoucher = "CanCreateFinancePettyCashVoucher";
    /// <summary>Approve a payment from petty cash.</summary>
    public const string CanApproveFinancePettyCashVoucher = "CanApproveFinancePettyCashVoucher";
    /// <summary>Reject a payment from petty cash.</summary>
    public const string CanRejectFinancePettyCashVoucher = "CanRejectFinancePettyCashVoucher";
    /// <summary>Ask for a top-up, or to take cash to the bank.</summary>
    public const string CanCreateFinancePettyCashTransfer = "CanCreateFinancePettyCashTransfer";
    /// <summary>Approve a top-up or cash taken to the bank.</summary>
    public const string CanApproveFinancePettyCashTransfer = "CanApproveFinancePettyCashTransfer";
    /// <summary>Reject a top-up or cash taken to the bank.</summary>
    public const string CanRejectFinancePettyCashTransfer = "CanRejectFinancePettyCashTransfer";
    /// <summary>Record a count of petty cash.</summary>
    public const string CanCreateFinancePettyCashCount = "CanCreateFinancePettyCashCount";
    /// <summary>Approve the difference a count found.</summary>
    public const string CanApproveFinancePettyCashCount = "CanApproveFinancePettyCashCount";
    /// <summary>Reject a count of petty cash.</summary>
    public const string CanRejectFinancePettyCashCount = "CanRejectFinancePettyCashCount";
    /// <summary>See bills for services without a purchase order.</summary>
    public const string CanViewFinanceServiceBills = "CanViewFinanceServiceBills";
    /// <summary>Enter a bill for a service.</summary>
    public const string CanCreateFinanceServiceBill = "CanCreateFinanceServiceBill";
    /// <summary>Approve a bill for a service.</summary>
    public const string CanApproveFinanceServiceBill = "CanApproveFinanceServiceBill";
    /// <summary>Reject a bill for a service.</summary>
    public const string CanRejectFinanceServiceBill = "CanRejectFinanceServiceBill";
    /// <summary>See prepaid costs and what is left of them.</summary>
    public const string CanViewFinancePrepaidCosts = "CanViewFinancePrepaidCosts";
    /// <summary>Ask to make the rest of a prepaid cost an expense now.</summary>
    public const string CanCreateFinancePrepaidEnd = "CanCreateFinancePrepaidEnd";
    /// <summary>Approve that the rest of a prepaid cost becomes an expense now.</summary>
    public const string CanApproveFinancePrepaidEnd = "CanApproveFinancePrepaidEnd";
    /// <summary>Reject that the rest of a prepaid cost becomes an expense now.</summary>
    public const string CanRejectFinancePrepaidEnd = "CanRejectFinancePrepaidEnd";
    /// <summary>See what projects cost.</summary>
    public const string CanViewFinanceProjects = "CanViewFinanceProjects";
    /// <summary>Add a project.</summary>
    public const string CanCreateFinanceProject = "CanCreateFinanceProject";
    /// <summary>Change the name or budget of a project.</summary>
    public const string CanEditFinanceProject = "CanEditFinanceProject";
    /// <summary>Ask to record the costs of a project as an asset, or to finish it.</summary>
    public const string CanCreateFinanceProjectTreatment = "CanCreateFinanceProjectTreatment";
    /// <summary>Approve how the costs of a project are recorded.</summary>
    public const string CanApproveFinanceProjectTreatment = "CanApproveFinanceProjectTreatment";
    /// <summary>Reject how the costs of a project are recorded.</summary>
    public const string CanRejectFinanceProjectTreatment = "CanRejectFinanceProjectTreatment";
    /// <summary>See expense types, limits and travel allowances. Needed to enter any of these documents.</summary>
    public const string CanViewFinanceExpenseSetup = "CanViewFinanceExpenseSetup";
    /// <summary>Add an expense type.</summary>
    public const string CanCreateFinanceExpenseCategory = "CanCreateFinanceExpenseCategory";
    /// <summary>Change or close an expense type.</summary>
    public const string CanEditFinanceExpenseCategory = "CanEditFinanceExpenseCategory";
    /// <summary>Change the rules for receipts, advances and cash differences.</summary>
    public const string CanEditFinanceExpenseSettings = "CanEditFinanceExpenseSettings";
    /// <summary>Approve a change of the expense rules and limits that another person asked for.</summary>
    public const string CanApproveFinanceExpenseSettings = "CanApproveFinanceExpenseSettings";
    /// <summary>Reject a change of the expense rules and limits.</summary>
    public const string CanRejectFinanceExpenseSettings = "CanRejectFinanceExpenseSettings";
    /// <summary>Enter a travel allowance.</summary>
    public const string CanCreateFinanceTravelAllowance = "CanCreateFinanceTravelAllowance";
    /// <summary>Approve a travel allowance.</summary>
    public const string CanApproveFinanceTravelAllowance = "CanApproveFinanceTravelAllowance";
    /// <summary>Reject a travel allowance.</summary>
    public const string CanRejectFinanceTravelAllowance = "CanRejectFinanceTravelAllowance";
    /// <summary>See claims, advances, petty cash and prepaid costs beside their ledger accounts.</summary>
    public const string CanViewFinanceExpenseBalances = "CanViewFinanceExpenseBalances";
    /// <summary>See the groups a person belongs to, their companies and the shares owned.</summary>
    public const string CanViewFinanceGroups = "CanViewFinanceGroups";
    /// <summary>Create a group of companies with its parent.</summary>
    public const string CanCreateFinanceGroup = "CanCreateFinanceGroup";
    /// <summary>Change the name of a group.</summary>
    public const string CanEditFinanceGroupSettings = "CanEditFinanceGroupSettings";
    /// <summary>Say who may see the combined figures of a group.</summary>
    public const string CanAssignFinanceGroupAccess = "CanAssignFinanceGroupAccess";
    /// <summary>Add a company to a group.</summary>
    public const string CanAddFinanceGroupCompany = "CanAddFinanceGroupCompany";
    /// <summary>Remove a practice group with its dealings, rates and reports.</summary>
    public const string CanDeleteFinancePracticeGroup = "CanDeleteFinancePracticeGroup";
    /// <summary>Enter a bought, changed or sold share in a company.</summary>
    public const string CanCreateFinanceGroupOwnership = "CanCreateFinanceGroupOwnership";
    /// <summary>Approve a change in ownership another person entered.</summary>
    public const string CanApproveFinanceGroupOwnership = "CanApproveFinanceGroupOwnership";
    /// <summary>Refuse a change in ownership with a reason.</summary>
    public const string CanRejectFinanceGroupOwnership = "CanRejectFinanceGroupOwnership";
    /// <summary>See the rates a group translates other books with.</summary>
    public const string CanViewFinanceGroupRates = "CanViewFinanceGroupRates";
    /// <summary>Enter a day or average rate for a group.</summary>
    public const string CanCreateFinanceGroupRate = "CanCreateFinanceGroupRate";
    /// <summary>Approve a group rate another person entered.</summary>
    public const string CanApproveFinanceGroupRate = "CanApproveFinanceGroupRate";
    /// <summary>Refuse a group rate with a reason.</summary>
    public const string CanRejectFinanceGroupRate = "CanRejectFinanceGroupRate";
    /// <summary>Record whether a currency has very high inflation in a year.</summary>
    public const string CanDecideFinanceGroupInflation = "CanDecideFinanceGroupInflation";
    /// <summary>See the accounts of a group and what is matched to them.</summary>
    public const string CanViewFinanceGroupAccounts = "CanViewFinanceGroupAccounts";
    /// <summary>Add an account to a group.</summary>
    public const string CanCreateFinanceGroupAccount = "CanCreateFinanceGroupAccount";
    /// <summary>Change the name or the place of a group account.</summary>
    public const string CanEditFinanceGroupAccount = "CanEditFinanceGroupAccount";
    /// <summary>Match the accounts of a company to group accounts.</summary>
    public const string CanEditFinanceGroupAccountMatches = "CanEditFinanceGroupAccountMatches";
    /// <summary>See the dealings of a company with other companies of its group.</summary>
    public const string CanViewFinanceGroupDealings = "CanViewFinanceGroupDealings";
    /// <summary>Prepare a dealing with another company of the group, or answer a dispute.</summary>
    public const string CanCreateFinanceGroupDealing = "CanCreateFinanceGroupDealing";
    /// <summary>Approve a dealing another person prepared and send it to the other company.</summary>
    public const string CanApproveFinanceGroupDealing = "CanApproveFinanceGroupDealing";
    /// <summary>Accept a dealing from another company, which posts it in both books.</summary>
    public const string CanAcceptFinanceGroupDealing = "CanAcceptFinanceGroupDealing";
    /// <summary>Dispute a dealing from another company with a reason.</summary>
    public const string CanDisputeFinanceGroupDealing = "CanDisputeFinanceGroupDealing";
    /// <summary>Withdraw a dealing the other company has not accepted.</summary>
    public const string CanWithdrawFinanceGroupDealing = "CanWithdrawFinanceGroupDealing";
    /// <summary>Ask the other company to cancel an accepted dealing.</summary>
    public const string CanRequestFinanceGroupDealingCancellation = "CanRequestFinanceGroupDealingCancellation";
    /// <summary>Agree to or refuse the cancellation of a dealing, which takes it back in both books.</summary>
    public const string CanAcceptFinanceGroupDealingCancellation = "CanAcceptFinanceGroupDealingCancellation";
    /// <summary>See what the companies of a group owe each other and that both sides agree.</summary>
    public const string CanViewFinanceGroupBalances = "CanViewFinanceGroupBalances";
    /// <summary>See the goods a company bought from its group and the received batches linked to them.</summary>
    public const string CanViewFinanceGroupGoods = "CanViewFinanceGroupGoods";
    /// <summary>Link a received batch to goods bought from the group.</summary>
    public const string CanLinkFinanceGroupGoods = "CanLinkFinanceGroupGoods";
    /// <summary>Undo a wrong link between a received batch and goods bought from the group.</summary>
    public const string CanUndoFinanceGroupGoodsLink = "CanUndoFinanceGroupGoodsLink";
    /// <summary>See the entries in the own book of a group.</summary>
    public const string CanViewFinanceGroupEntries = "CanViewFinanceGroupEntries";
    /// <summary>Prepare an entry in the own book of a group.</summary>
    public const string CanCreateFinanceGroupEntry = "CanCreateFinanceGroupEntry";
    /// <summary>Approve a group entry another person prepared.</summary>
    public const string CanApproveFinanceGroupEntry = "CanApproveFinanceGroupEntry";
    /// <summary>Refuse a group entry with a reason.</summary>
    public const string CanRejectFinanceGroupEntry = "CanRejectFinanceGroupEntry";
    /// <summary>See the combined statements of a group. It opens no company.</summary>
    public const string CanViewFinanceGroupStatements = "CanViewFinanceGroupStatements";
    /// <summary>Save a version of the combined statements for publishing.</summary>
    public const string CanPrepareFinanceGroupReport = "CanPrepareFinanceGroupReport";
    /// <summary>Publish a version of the combined statements another person prepared.</summary>
    public const string CanPublishFinanceGroupReport = "CanPublishFinanceGroupReport";
    /// <summary>Refuse a prepared version of the combined statements with a reason.</summary>
    public const string CanRejectFinanceGroupReport = "CanRejectFinanceGroupReport";
    /// <summary>Take a copy of the combined statements out of ORYX.</summary>
    public const string CanExportFinanceGroupStatements = "CanExportFinanceGroupStatements";
    /// <summary>See and print credit notes for goods customers returned.</summary>
    public const string CanViewCreditNotes = "CanViewCreditNotes";
    /// <summary>Prepare a credit note from the batches a customer was sent.</summary>
    public const string CanCreateCreditNote = "CanCreateCreditNote";
    /// <summary>Approve a credit note, which signs and numbers it.</summary>
    public const string CanApproveCreditNote = "CanApproveCreditNote";
    /// <summary>Reject a credit note, with a reason.</summary>
    public const string CanRejectCreditNote = "CanRejectCreditNote";
    /// <summary>Cancel a credit note, with a reason.</summary>
    public const string CanCancelCreditNote = "CanCancelCreditNote";
    /// <summary>See the packing lists waiting for Costing and the commercial transactions made from them.</summary>
    public const string CanViewCommercialTransactions = "CanViewCommercialTransactions";
    /// <summary>Consolidate one customer's packing lists into a priced commercial transaction.</summary>
    public const string CanCreateCommercialTransaction = "CanCreateCommercialTransaction";
    /// <summary>Cancel a commercial transaction and return its packing lists to the pending list.</summary>
    public const string CanCancelCommercialTransaction = "CanCancelCommercialTransaction";
    /// <summary>Approve a commercial transaction's PFI, invoice, customer PO and packing lists together.</summary>
    public const string CanApproveCommercialTransaction = "CanApproveCommercialTransaction";
    /// <summary>Reject a commercial transaction's reconciled customer PO, with a reason.</summary>
    public const string CanRejectCommercialTransaction = "CanRejectCommercialTransaction";
    public const string CanViewCustomerQuotations = "ViewCustomerQuotations";
    public const string CanCreateCustomerQuotation = "CreateCustomerQuotation";
    public const string CanApproveCustomerQuotation = "ApproveCustomerQuotation";
    public const string CanConvertCustomerQuotation = "ConvertCustomerQuotation";
    /// <summary>Amend a quotation already made into a customer order and send the amendment for approval.</summary>
    public const string CanAmendCustomerQuotation = "CanAmendCustomerQuotation";
    /// <summary>Delete a draft quotation.</summary>
    public const string CanDeleteCustomerQuotation = "CanDeleteCustomerQuotation";
    /// <summary>Hold and release a quotation, each with a note.</summary>
    public const string CanHoldCustomerQuotation = "CanHoldCustomerQuotation";
    public const string CanViewOrder = "CanViewOrder";
    public const string CanCreateOrders = "CanCreateOrders";
    /// <summary>Change a production order.</summary>
    public const string CanEditOrder = "CanEditOrder";
    /// <summary>Delete a production order.</summary>
    public const string CanDeleteOrder = "CanDeleteOrder";
    /// <summary>Delete a proforma invoice.</summary>
    public const string CanDeleteProformaInvoice = "CanDeleteProformaInvoice";
    /// <summary>Create or change a customer invoice.</summary>
    public const string CanCreateInvoice = "CanCreateInvoice";
    /// <summary>Delete a customer invoice.</summary>
    public const string CanDeleteInvoice = "CanDeleteInvoice";
    /// <summary>Cancel a packing list and release reserved stock after documented unloading.</summary>
    public const string CanCancelFinishedGoodsAllocation = "CanCancelFinishedGoodsAllocation";
    /// <summary>Retire a packing list flagged by a customer order change: void its unpaid invoice and waybills and release its stock.</summary>
    public const string CanReviseFinishedGoodsPackingList = "CanReviseFinishedGoodsPackingList";
    /// <summary>Void an unpaid, undeparted finished goods invoice with a recorded reason.</summary>
    public const string CanVoidFinishedGoodsInvoice = "CanVoidFinishedGoodsInvoice";
    /// <summary>Authorise destruction of recalled stock held on site.</summary>
    public const string CanDisposeRecalledFinishedGoodsStock = "CanDisposeRecalledFinishedGoodsStock";
    /// <summary>Reconcile historical finished goods counts, conversion and evidenced departures.</summary>
    public const string CanReconcileFinishedGoodsStock = "CanReconcileFinishedGoodsStock";
    /// <summary>Post an approved finished goods stock adjustment to the received-stock ledger.</summary>
    public const string CanApplyFinishedGoodsStockAdjustment = "CanApplyFinishedGoodsStockAdjustment";
    /// <summary>Confirm the approved manufacturing cost basis per finished product pack and currency.</summary>
    public const string CanConfirmFinishedGoodsCosting = "CanConfirmFinishedGoodsCosting";
    /// <summary>Record Finance's external credit, refund or replacement resolution for a product recall.</summary>
    public const string CanRecordProductRecallSettlement = "CanRecordProductRecallSettlement";
    /// <summary>Print a finished goods waybill and its verified shipment details.</summary>
    public const string CanPrintFinishedGoodsWaybill = "CanPrintFinishedGoodsWaybill";
    /// <summary>Record the authority classification and notification evidence for an open product recall.</summary>
    public const string CanUpdateProductRecallDecision = "CanUpdateProductRecallDecision";
    /// <summary>Reopen a closed product recall with QA evidence while retaining its closure history.</summary>
    public const string CanReopenProductRecall = "CanReopenProductRecall";
    /// <summary>Verify the customer PO against proforma pack quantities, prices and currency.</summary>
    public const string CanVerifyFinishedGoodsCustomerPo = "CanVerifyFinishedGoodsCustomerPo";
    /// <summary>Confirm invoice payment or credit clearance before finished goods leave.</summary>
    public const string CanClearFinishedGoodsDispatch = "CanClearFinishedGoodsDispatch";
    /// <summary>Authorise finished goods departure and post the warehouse issue.</summary>
    public const string CanDispatchFinishedGoods = "CanDispatchFinishedGoods";
    /// <summary>Place finished goods batches on a quality hold.</summary>
    public const string CanHoldFinishedGoods = "CanHoldFinishedGoods";
    /// <summary>Release a finished goods hold with QA evidence.</summary>
    public const string CanReleaseFinishedGoodsHold = "CanReleaseFinishedGoodsHold";
    /// <summary>View product recall records and batch distribution traceability.</summary>
    public const string CanViewProductRecalls = "CanViewProductRecalls";
    /// <summary>Initiate a product batch recall and block further distribution.</summary>
    public const string CanCreateProductRecall = "CanCreateProductRecall";
    /// <summary>Record recall notifications and recipient acknowledgement.</summary>
    public const string CanNotifyProductRecall = "CanNotifyProductRecall";
    /// <summary>Record recalled products recovered into quarantine.</summary>
    public const string CanRecordProductRecallRecovery = "CanRecordProductRecallRecovery";
    /// <summary>Approve documented destruction of recovered recalled products.</summary>
    public const string CanDisposeProductRecallRecovery = "CanDisposeProductRecallRecovery";
    /// <summary>Close a reconciled product recall with an effectiveness report.</summary>
    public const string CanCloseProductRecall = "CanCloseProductRecall";
    /// <summary>Print product recall and distribution reconciliation records.</summary>
    public const string CanPrintProductRecall = "CanPrintProductRecall";
    /// <summary>Mark an allocation as loaded.</summary>
    public const string CanLoadFinishedGoods = "CanLoadFinishedGoods";
    /// <summary>Unload a vehicle before it is dispatched, with a reason.</summary>
    public const string CanUnloadFinishedGoods = "CanUnloadFinishedGoods";
    /// <summary>View the Loading, Waybills &amp; Delivery page: transactions ready for loading, loading records and waybills.</summary>
    public const string CanViewFinishedGoodsShipping = "CanViewFinishedGoodsShipping";
    /// <summary>View the batch substitution history and the packing lists whose batches can still be swapped.</summary>
    public const string CanViewBatchSubstitutions = "CanViewBatchSubstitutions";
    /// <summary>Record a request to swap packs of a packing list to another eligible batch of the same product and style.</summary>
    public const string CanRequestBatchSubstitution = "CanRequestBatchSubstitution";
    /// <summary>Approve a batch substitution, moving the packs and any loading not yet dispatched to the replacement batch.</summary>
    public const string CanApproveBatchSubstitution = "CanApproveBatchSubstitution";
    /// <summary>Reject a batch substitution with a reason.</summary>
    public const string CanRejectBatchSubstitution = "CanRejectBatchSubstitution";
    /// <summary>Mark an allocation as delivered.</summary>
    public const string CanDeliverFinishedGoods = "CanDeliverFinishedGoods";
    /// <summary>Send a waybill to the customer.</summary>
    public const string CanSendWaybillToCustomer = "CanSendWaybillToCustomer";
    public const string CanGeneratePackingList = "CanGeneratePackingList";
    /// <summary>Edit a draft packing list, or one still waiting for approval, and submit it to Costing.</summary>
    public const string CanEditPackingList = "CanEditPackingList";
    public const string CanViewPackingList = "CanViewPackingList";
    public const string CanGenerateProformaInvoice = "CanGenerateProformaInvoice";
    public const string CanViewProformaInvoice = "CanViewProformaInvoice";
    public const string CanSendProformaInvoice = "CanSendProformaInvoice";
    public const string CanViewInvoice = "CanViewInvoice";
    public const string CanViewWaybillForFgw = "CanViewWaybillForFgw";
    public const string CanCreateWaybillForFgw = "CanCreateWaybillForFgw";
    public const string CanEditWaybillForFgw = "CanEditWaybillForFgw";
    public const string CanDeleteWaybillForFgw = "CanDeleteWaybillForFgw";
    public const string CanViewFgtn = "CanViewFgtn";
    public const string CanApproveFgtn = "CanApproveFgtn";
    /// <summary>"Adjust" a received finished goods transfer: correct its count and dispositions with a reason.</summary>
    public const string CanAdjustFgtnReceipt = "CanAdjustFgtnReceipt";
    /// <summary>Send a whole transfer back to the department unreceived, because it was sent by mistake.</summary>
    public const string CanReturnFgtn = "CanReturnFgtn";
    /// <summary>View the damaged and unlabelled shippers sent back for repackaging. Production sees its own department's.</summary>
    public const string CanViewFinishedGoodsRepackaging = "CanViewFinishedGoodsRepackaging";
    /// <summary>View returns, recalls, rework and other finished goods exceptions, and the history of a batch.</summary>
    public const string CanViewFinishedGoodsExceptions = "CanViewFinishedGoodsExceptions";
    /// <summary>Record a return, recall, rework or other exception. The packs go into restricted stock.</summary>
    public const string CanLogFinishedGoodsException = "CanLogFinishedGoodsException";
    /// <summary>Cancel an exception recorded by mistake, before anything is decided about its packs.</summary>
    public const string CanCancelFinishedGoodsException = "CanCancelFinishedGoodsException";
    /// <summary>Send restricted packs to the department that made them for repackaging.</summary>
    public const string CanSendExceptionForRepackaging = "CanSendExceptionForRepackaging";
    /// <summary>Authorise rework of restricted packs by the department that made them.</summary>
    public const string CanAuthorizeExceptionRework = "CanAuthorizeExceptionRework";
    /// <summary>Record the destruction of restricted packs.</summary>
    public const string CanDestroyExceptionGoods = "CanDestroyExceptionGoods";
    /// <summary>Finish repackaging or rework of a customer's returned packs, so they can be loaded for that customer.</summary>
    public const string CanCompleteReturnRepackaging = "CanCompleteReturnRepackaging";
    /// <summary>View packs customers passed to one another.</summary>
    public const string CanViewCustomerStockTransfers = "CanViewCustomerStockTransfers";
    /// <summary>Record packs one customer passed to another.</summary>
    public const string CanLogCustomerStockTransfer = "CanLogCustomerStockTransfer";
    public const string CanViewApprovedProducts = "CanViewApprovedProducts";
    public const string CanEditApprovedProductPackingStyle = "CanEditApprovedProductPackingStyle";

    // STORES
    public const string CanViewItemsInReagentStore = "CanViewItemsInReagentStore";
    public const string CanCreateNewItemInReagentStore = "CanCreateNewItemInReagentStore";
    public const string CanEditItemInReagentStore = "CanEditItemInReagentStore";
    public const string CanDeleteItemFromReagentStore = "CanDeleteItemFromReagentStore";
    public const string CanViewItemsInEquipmentStore = "CanViewItemsInEquipmentStore";
    public const string CanCreateNewItemInEquipmentStore = "CanCreateNewItemInEquipmentStore";
    public const string CanEditItemInEquipmentStore = "CanEditItemInEquipmentStore";
    public const string CanDeleteItemFromEquipmentStore = "CanDeleteItemFromEquipmentStore";
    public const string CanViewItemsInGeneralStore = "CanViewItemsInGeneralStore";
    public const string CanCreateNewItemInGeneralStore = "CanCreateNewItemInGeneralStore";
    public const string CanEditItemInGeneralStore = "CanEditItemInGeneralStore";
    public const string CanDeleteItemFromGeneralStore = "CanDeleteItemFromGeneralStore";
    public const string CanViewItemsInItStore = "CanViewItemsInItStore";
    public const string CanCreateNewItemInItStore = "CanCreateNewItemInItStore";
    public const string CanEditItemInItStore = "CanEditItemInItStore";
    public const string CanDeleteItemFromItStore = "CanDeleteItemFromItStore";
    public const string CanViewReagentStoreReceivingArea = "CanViewReagentStoreReceivingArea";
    public const string CanApproveReagentStoreReceivingAreaEntry =
        "CanApproveReagentStoreReceivingAreaEntry";
    public const string CanRejectReagentStoreReceivingAreaEntry =
        "CanRejectReagentStoreReceivingAreaEntry";
    public const string CanViewEquipmentStoreReceivingArea = "CanViewEquipmentStoreReceivingArea";
    public const string CanApproveEquipmentStoreReceivingAreaEntry =
        "CanApproveEquipmentStoreReceivingAreaEntry";
    public const string CanRejectEquipmentStoreReceivingAreaEntry =
        "CanRejectEquipmentStoreReceivingAreaEntry";
    public const string CanViewGeneralStoreReceivingArea = "CanViewGeneralStoreReceivingArea";
    public const string CanApproveGeneralStoreReceivingAreaEntry =
        "CanApproveGeneralStoreReceivingAreaEntry";
    public const string CanRejectGeneralStoreReceivingAreaEntry =
        "CanRejectGeneralStoreReceivingAreaEntry";
    public const string CanViewItStoreReceivingArea = "CanViewItStoreReceivingArea";
    public const string CanApproveItStoreReceivingAreaEntry = "CanApproveItStoreReceivingAreaEntry";
    public const string CanRejectItStoreReceivingAreaEntry = "CanRejectItStoreReceivingAreaEntry";
    public const string CanViewReagentStoreAvailableStocks = "CanViewReagentStoreAvailableStocks";
    public const string CanViewEquipmentStoreAvailableStocks =
        "CanViewEquipmentStoreAvailableStocks";
    public const string CanViewGeneralStoreAvailableStocks = "CanViewGeneralStoreAvailableStocks";
    public const string CanViewItStoreAvailableStocks = "CanViewItStoreAvailableStocks";
    public const string CanViewReagentStorePurchaseRequisitions =
        "CanViewReagentStorePurchaseRequisitions";
    public const string CanCreateReagentStorePurchaseRequisition =
        "CanCreateReagentStorePurchaseRequisition";
    public const string CanEditReagentStorePurchaseRequisition =
        "CanEditReagentStorePurchaseRequisition";
    public const string CanDeleteReagentStorePurchaseRequisition =
        "CanDeleteReagentStorePurchaseRequisition";
    public const string CanViewEquipmentStorePurchaseRequisitions =
        "CanViewEquipmentStorePurchaseRequisitions";
    public const string CanCreateEquipmentStorePurchaseRequisition =
        "CanCreateEquipmentStorePurchaseRequisition";
    public const string CanEditEquipmentStorePurchaseRequisition =
        "CanEditEquipmentStorePurchaseRequisition";
    public const string CanDeleteEquipmentStorePurchaseRequisition =
        "CanDeleteEquipmentStorePurchaseRequisition";
    public const string CanViewGeneralStorePurchaseRequisitions =
        "CanViewGeneralStorePurchaseRequisitions";
    public const string CanCreateGeneralStorePurchaseRequisition =
        "CanCreateGeneralStorePurchaseRequisition";
    public const string CanEditGeneralStorePurchaseRequisition =
        "CanEditGeneralStorePurchaseRequisition";
    public const string CanDeleteGeneralStorePurchaseRequisition =
        "CanDeleteGeneralStorePurchaseRequisition";
    public const string CanViewItStorePurchaseRequisitions = "CanViewItStorePurchaseRequisitions";
    public const string CanCreateItStorePurchaseRequisition = "CanCreateItStorePurchaseRequisition";
    public const string CanEditItStorePurchaseRequisition = "CanEditItStorePurchaseRequisition";
    public const string CanDeleteItStorePurchaseRequisition = "CanDeleteItStorePurchaseRequisition";
    public const string CanViewReagentStoreStockRequisitions =
        "CanViewReagentStoreStockRequisitions";
    public const string CanCreateReagentStoreStockRequisition =
        "CanCreateReagentStoreStockRequisition";
    public const string CanViewEquipmentStoreStockRequisitions =
        "CanViewEquipmentStoreStockRequisitions";
    public const string CanCreateEquipmentStoreStockRequisition =
        "CanCreateEquipmentStoreStockRequisition";
    public const string CanViewGeneralStoreStockRequisitions =
        "CanViewGeneralStoreStockRequisitions";
    public const string CanCreateGeneralStoreStockRequisition =
        "CanCreateGeneralStoreStockRequisition";
    public const string CanViewItStoreStockRequisitions = "CanViewItStoreStockRequisitions";
    public const string CanCreateItStoreStockRequisition = "CanCreateItStoreStockRequisition";
    public const string CanViewReagentStoreIssueStocks = "CanViewReagentStoreIssueStocks";
    public const string CanCreateReagentStoreIssueStock = "CanCreateReagentStoreIssueStock";
    public const string CanViewEquipmentStoreIssueStocks = "CanViewEquipmentStoreIssueStocks";
    public const string CanCreateEquipmentStoreIssueStock = "CanCreateEquipmentStoreIssueStock";
    public const string CanViewGeneralStoreIssueStocks = "CanViewGeneralStoreIssueStocks";
    public const string CanCreateGeneralStoreIssueStock = "CanCreateGeneralStoreIssueStock";
    public const string CanViewItStoreIssueStocks = "CanViewItStoreIssueStocks";
    public const string CanCreateItStoreIssueStock = "CanCreateItStoreIssueStock";
    public const string CanViewReagentStoreReturnItems = "CanViewReagentStoreReturnItems";
    public const string CanCreateReagentStoreReturnItem = "CanCreateReagentStoreReturnItem";
    public const string CanEditReagentStoreReturnItem = "CanEditReagentStoreReturnItem";
    public const string CanDeleteReagentStoreReturnItem = "CanDeleteReagentStoreReturnItem";
    public const string CanViewEquipmentStoreReturnItems = "CanViewEquipmentStoreReturnItems";
    public const string CanCreateEquipmentStoreReturnItem = "CanCreateEquipmentStoreReturnItem";
    public const string CanEditEquipmentStoreReturnItem = "CanEditEquipmentStoreReturnItem";
    public const string CanDeleteEquipmentStoreReturnItem = "CanDeleteEquipmentStoreReturnItem";
    public const string CanViewGeneralStoreReturnItems = "CanViewGeneralStoreReturnItems";
    public const string CanCreateGeneralStoreReturnItem = "CanCreateGeneralStoreReturnItem";
    public const string CanEditGeneralStoreReturnItem = "CanEditGeneralStoreReturnItem";
    public const string CanDeleteGeneralStoreReturnItem = "CanDeleteGeneralStoreReturnItem";
    public const string CanViewItStoreReturnItems = "CanViewItStoreReturnItems";
    public const string CanCreateItStoreReturnItem = "CanCreateItStoreReturnItem";
    public const string CanEditItStoreReturnItem = "CanEditItStoreReturnItem";
    public const string CanDeleteItStoreReturnItem = "CanDeleteItStoreReturnItem";
    public const string CanViewReagentStoreDamageMissingItems =
        "CanViewReagentStoreDamageMissingItems";
    public const string CanCreateReagentStoreDamageMissingItemRecord =
        "CanCreateReagentStoreDamageMissingItemRecord";
    public const string CanEditReagentStoreDamageMissingItemRecord =
        "CanEditReagentStoreDamageMissingItemRecord";
    public const string CanDeleteReagentStoreDamageMissingItemRecord =
        "CanDeleteReagentStoreDamageMissingItemRecord";
    public const string CanViewEquipmentStoreDamageMissingItems =
        "CanViewEquipmentStoreDamageMissingItems";
    public const string CanCreateEquipmentStoreDamageMissingItemRecord =
        "CanCreateEquipmentStoreDamageMissingItemRecord";
    public const string CanEditEquipmentStoreDamageMissingItemRecord =
        "CanEditEquipmentStoreDamageMissingItemRecord";
    public const string CanDeleteEquipmentStoreDamageMissingItemRecord =
        "CanDeleteEquipmentStoreDamageMissingItemRecord";
    public const string CanViewGeneralStoreDamageMissingItems =
        "CanViewGeneralStoreDamageMissingItems";
    public const string CanCreateGeneralStoreDamageMissingItemRecord =
        "CanCreateGeneralStoreDamageMissingItemRecord";
    public const string CanEditGeneralStoreDamageMissingItemRecord =
        "CanEditGeneralStoreDamageMissingItemRecord";
    public const string CanDeleteGeneralStoreDamageMissingItemRecord =
        "CanDeleteGeneralStoreDamageMissingItemRecord";
    public const string CanViewItStoreDamageMissingItems = "CanViewItStoreDamageMissingItems";
    public const string CanCreateItStoreDamageMissingItemRecord =
        "CanCreateItStoreDamageMissingItemRecord";
    public const string CanEditItStoreDamageMissingItemRecord =
        "CanEditItStoreDamageMissingItemRecord";
    public const string CanDeleteItStoreDamageMissingItemRecord =
        "CanDeleteItStoreDamageMissingItemRecord";

    // Service and Store Procurement
    public const string CanViewPurchaseRequisitionsSourcing = "CanViewPurchaseRequisitionsSourcing";
    public const string CanSourcePurchaseRequisitionSourcing =
        "CanSourcePurchaseRequisitionSourcing";
    public const string CanViewQuotationRequestsForTrustedVendors =
        "CanViewQuotationRequestsForTrustedVendors";
    public const string CanCreateQuotationRequestForTrustedVendor =
        "CanCreateQuotationRequestForTrustedVendor";
    public const string CanViewQuotationResponsesForTrustedVendors =
        "CanViewQuotationResponsesForTrustedVendors";
    public const string CanSendQuotationResponseForTrustedVendor =
        "CanSendQuotationResponseForTrustedVendor";
    public const string CanViewServicesQuotationResponses = "CanViewServicesQuotationResponses";
    public const string CanSendServicesQuotationResponse = "CanSendServicesQuotationResponse";
    public const string CanViewOpenMarketQuotationSheets = "CanViewOpenMarketQuotationSheets";
    public const string CanCreateOpenMarketQuotationSheet = "CanCreateOpenMarketQuotationSheet";
    public const string CanViewTrustedVendorPricingSelection =
        "CanViewTrustedVendorPricingSelection";
    public const string CanApplyChangesForTrustedVendorPricingSelection =
        "CanApplyChangesForTrustedVendorPricingSelection";
    public const string CanViewOpenMarketPricingSelection = "CanViewOpenMarketPricingSelection";
    public const string CanApplyChangesForOpenMarketPricingSelection =
        "CanApplyChangesForOpenMarketPricingSelection";
    public const string CanViewServicesPricingSelection = "CanViewServicesPricingSelection";
    public const string CanApplyChangesForServicesPricingSelection =
        "CanApplyChangesForServicesPricingSelection";
    public const string CanViewServicesProformaRequests = "CanViewServicesProformaRequests";
    public const string CanSendServicesProformaRequest = "CanSendServicesProformaRequest";
    public const string CanViewServicesProformaResponses = "CanViewServicesProformaResponses";
    public const string CanSendServicesProformaResponse = "CanSendServicesProformaResponse";
    public const string CanApproveServiceProformaInvoice = "CanApproveServiceProformaInvoice";
    public const string CanViewMemoForTrustedVendors = "CanViewMemoForTrustedVendors";
    public const string CanCreateMemoForTrustedVendor = "CanCreateMemoForTrustedVendor";
    public const string CanViewOpenMarketMemo = "CanViewOpenMarketMemo";
    public const string CanCreateOpenMarketMemo = "CanCreateOpenMarketMemo";
    public const string CanViewServicesMemo = "CanViewServicesMemo";
    public const string CanCreateServicesMemo = "CanCreateServicesMemo";
    public const string CanViewPurchaseOrdersForTrustedVendors =
        "CanViewPurchaseOrdersForTrustedVendors";
    public const string CanCreatePurchaseOrderForTrustedVendor =
        "CanCreatePurchaseOrderForTrustedVendor";
    public const string CanViewOpenMarketPurchaseOrders = "CanViewOpenMarketPurchaseOrders";
    public const string CanCreateOpenMarketPurchaseOrder = "CanCreateOpenMarketPurchaseOrder";
    public const string CanViewServicesPurchaseOrders = "CanViewServicesPurchaseOrders";
    public const string CanCreateServicesPurchaseOrder = "CanCreateServicesPurchaseOrder";
    public const string CanViewServices = "CanViewServices";
    public const string CanCreateService = "CanCreateService";
    public const string CanEditService = "CanEditService";
    public const string CanDeleteService = "CanDeleteService";
    public const string CanViewContractors = "CanViewContractors";
    public const string CanCreateContractors = "CanCreateContractors";
    public const string CanEditContractors = "CanEditContractors";
    public const string CanDeleteContractors = "CanDeleteContractors";
    public const string CanViewJobRequests = "CanViewJobRequests";
    public const string CanCreateJobRequest = "CanCreateJobRequest";
    public const string CanEditJobRequest = "CanEditJobRequest";
    public const string CanDeleteJobRequest = "CanDeleteJobRequest";
    public const string CanAcknowledgeJobRequest = "CanAcknowledgeJobRequest";
    public const string CanAssignJobRequest = "CanAssignJobRequest";
    public const string CanStartJobRequest = "CanStartJobRequest";
    public const string CanCompleteJobRequest = "CanCompleteJobRequest";
    public const string CanViewJobOrders = "CanViewJobOrders";
    public const string CanCreateJobOrder = "CanCreateJobOrder";
    public const string CanEditJobOrder = "CanEditJobOrder";
    public const string CanDeleteJobOrder = "CanDeleteJobOrder";

    // Human Resources
    public const string CanViewActiveEmployee = "CanViewActiveEmployee";
    public const string CanViewInactiveEmployee = "CanViewInactiveEmployee";
    public const string CanViewNewEmployee = "CanViewNewEmployee";
    public const string CanRegisterEmployee = "CanRegisterEmployee";
    public const string CanUpdateEmployeeInfo = "CanUpdateEmployeeInfo";
    public const string CanUpdateEmployeeEmail = "CanUpdateEmployeeEmail";
    public const string CanViewEmployeeDetails = "CanViewEmployeeDetails";
    /// <summary>See an employee's birth date, address, marital status, religion and family.</summary>
    public const string CanViewEmployeePrivateDetails = "CanViewEmployeePrivateDetails";
    /// <summary>See an employee's bank account number.</summary>
    public const string CanViewEmployeeBankDetails = "CanViewEmployeeBankDetails";
    /// <summary>Change an employee's bank account number.</summary>
    public const string CanEditEmployeeBankDetails = "CanEditEmployeeBankDetails";
    /// <summary>See an employee's SSNIT and Ghana Card numbers.</summary>
    public const string CanViewEmployeeIdentityNumbers = "CanViewEmployeeIdentityNumbers";
    /// <summary>Change an employee's SSNIT and Ghana Card numbers.</summary>
    public const string CanEditEmployeeIdentityNumbers = "CanEditEmployeeIdentityNumbers";
    public const string CanViewDepartmentEmployee = "CanViewDepartmentEmployee";
    public const string CanExportDepartmentEmployee = "CanExportDepartmentEmployee";
    public const string CanViewDesignation = "CanViewDesignation";
    public const string CanCreateDesignation = "CanCreateDesignation";
    public const string CanEditDesignation = "CanEditDesignation";
    public const string CanDeleteDesignation = "CanDeleteDesignation";
    public const string CanViewStaffRequisition = "CanViewStaffRequisition";
    public const string CanCreateStaffRequisition = "CanCreateStaffRequisition";
    public const string CanEditStaffRequisition = "CanEditStaffRequisition";
    public const string CanDeleteStaffRequisition = "CanDeleteStaffRequisition";
    public const string CanViewLeaveRequests = "CanViewLeaveRequests";
    public const string CanCreateLeaveRequest = "CanCreateLeaveRequest";
    public const string CanEditLeaveRequest = "CanEditLeaveRequest";
    public const string CanRecallLeave = "CanRecallLeave";
    public const string CanCancelLeave = "CanCancelLeave";
    public const string CanViewLeaveType = "CanViewLeaveType";
    public const string CanCreateLeaveType = "CanCreateLeaveType";
    public const string CanEditLeaveType = "CanEditLeaveType";
    public const string CanDeleteLeaveType = "CanDeleteLeaveType";
    public const string CanCreateLeaveEntitlement = "CanCreateLeaveEntitlement";
    public const string CanEditLeaveEntitlement = "CanEditLeaveEntitlement";
    public const string CanDeleteLeaveEntitlement = "CanDeleteLeaveEntitlement";
    public const string CanViewLeaveBalances = "CanViewLeaveBalances";
    public const string CanAdjustLeaveBalance = "CanAdjustLeaveBalance";
    public const string CanSetOpeningLeaveBalances = "CanSetOpeningLeaveBalances";
    public const string CanViewLeaveRules = "CanViewLeaveRules";
    public const string CanManageLeaveRules = "CanManageLeaveRules";
    public const string CanViewOwnLeave = "CanViewOwnLeave";
    public const string CanRequestOwnLeave = "CanRequestOwnLeave";
    /// <summary>See your own details on record and what you asked HR to change.</summary>
    public const string CanViewOwnDetails = "CanViewOwnDetails";
    /// <summary>Ask HR to change your own details, and take the request back.</summary>
    public const string CanRequestOwnDetailChange = "CanRequestOwnDetailChange";
    /// <summary>See what employees asked to change, for the groups of details you may see.</summary>
    public const string CanViewEmployeeDetailChanges = "CanViewEmployeeDetailChanges";
    /// <summary>Approve what an employee asked to change, which updates their record. It also takes the keys to see and change those details.</summary>
    public const string CanApproveEmployeeDetailChange = "CanApproveEmployeeDetailChange";
    /// <summary>Reject what an employee asked to change.</summary>
    public const string CanRejectEmployeeDetailChange = "CanRejectEmployeeDetailChange";
    /// <summary>See your own loans and what is still owed.</summary>
    public const string CanViewOwnLoans = "CanViewOwnLoans";
    /// <summary>Ask for a loan or an advance for yourself, and take the request back.</summary>
    public const string CanRequestOwnLoan = "CanRequestOwnLoan";
    /// <summary>See staff loans and advances, with the amounts.</summary>
    public const string CanViewStaffLoans = "CanViewStaffLoans";
    /// <summary>Enter a loan request for another employee.</summary>
    public const string CanCreateStaffLoan = "CanCreateStaffLoan";
    /// <summary>Approve a loan request.</summary>
    public const string CanApproveStaffLoan = "CanApproveStaffLoan";
    /// <summary>Reject a loan request.</summary>
    public const string CanRejectStaffLoan = "CanRejectStaffLoan";
    /// <summary>Cancel a loan that is not paid out yet.</summary>
    public const string CanCancelStaffLoan = "CanCancelStaffLoan";
    /// <summary>Record that a loan was paid out, which starts the deductions from pay.</summary>
    public const string CanPayOutStaffLoan = "CanPayOutStaffLoan";
    /// <summary>Move what is still owed to other months.</summary>
    public const string CanChangeStaffLoanPlan = "CanChangeStaffLoanPlan";
    /// <summary>Record money paid back outside payroll.</summary>
    public const string CanRecordStaffLoanRepayment = "CanRecordStaffLoanRepayment";
    /// <summary>Remove a repayment entered by mistake.</summary>
    public const string CanDeleteStaffLoanRepayment = "CanDeleteStaffLoanRepayment";
    /// <summary>Close a loan the company will not get back.</summary>
    public const string CanWriteOffStaffLoan = "CanWriteOffStaffLoan";
    /// <summary>See the limits for loans and advances.</summary>
    public const string CanViewStaffLoanRules = "CanViewStaffLoanRules";
    /// <summary>Change the limits for loans and advances.</summary>
    public const string CanManageStaffLoanRules = "CanManageStaffLoanRules";
    /// <summary>See who needs a medical check, and the results.</summary>
    public const string CanViewMedicalChecks = "CanViewMedicalChecks";
    /// <summary>Record the result of a medical check.</summary>
    public const string CanRecordMedicalCheck = "CanRecordMedicalCheck";
    /// <summary>Correct a recorded medical check.</summary>
    public const string CanEditMedicalCheck = "CanEditMedicalCheck";
    /// <summary>Delete a medical check recorded by mistake.</summary>
    public const string CanDeleteMedicalCheck = "CanDeleteMedicalCheck";
    /// <summary>See the kinds of medical check and who needs them.</summary>
    public const string CanViewMedicalCheckTypes = "CanViewMedicalCheckTypes";
    /// <summary>Add a kind of medical check.</summary>
    public const string CanCreateMedicalCheckType = "CanCreateMedicalCheckType";
    /// <summary>Change a kind of medical check.</summary>
    public const string CanEditMedicalCheckType = "CanEditMedicalCheckType";
    /// <summary>Delete a kind of medical check that was never used.</summary>
    public const string CanDeleteMedicalCheckType = "CanDeleteMedicalCheckType";
    /// <summary>Delete a leave request record (not cancel or recall).</summary>
    public const string CanDeleteLeaveRequest = "CanDeleteLeaveRequest";
    /// <summary>Delete an employee record.</summary>
    public const string CanDeleteEmployee = "CanDeleteEmployee";
    public const string CanViewAttendanceReportUpload = "CanViewAttendanceReportUpload";
    public const string CanSubmitAttendanceReportUpload = "CanSubmitAttendanceReportUpload";
    public const string CanCancelAttendanceReportUpload = "CanCancelAttendanceReportUpload";
    /// <summary>See the clock-ins and clock-outs HR entered, and those withdrawn.</summary>
    public const string CanViewAttendanceCorrections = "CanViewAttendanceCorrections";
    /// <summary>Enter a clock-in or clock-out the attendance system missed.</summary>
    public const string CanCreateAttendanceCorrection = "CanCreateAttendanceCorrection";
    /// <summary>Withdraw a clock-in or clock-out HR entered.</summary>
    public const string CanWithdrawAttendanceCorrection = "CanWithdrawAttendanceCorrection";
    /// <summary>See when staff count as late or as leaving early.</summary>
    public const string CanViewAttendanceSettings = "CanViewAttendanceSettings";
    /// <summary>Change when staff count as late or as leaving early.</summary>
    public const string CanManageAttendanceSettings = "CanManageAttendanceSettings";
    public const string CanViewShiftScheduleReportUpload = "CanViewShiftScheduleReportUpload";
    public const string CanSubmitShiftScheduleReportUpload = "CanSubmitShiftScheduleReportUpload";
    public const string CanViewOvertimeManagement = "CanViewOvertimeManagement";
    public const string CanCreateOvertimeManagement = "CanCreateOvertimeManagement";
    public const string CanEditOvertimeManagement = "CanEditOvertimeManagement";
    public const string CanDeleteOvertimeManagement = "CanDeleteOvertimeManagement";
    public const string CanViewCompensation = "CanViewCompensation";
    /// <summary>View salary and allowance defaults for designations.</summary>
    public const string CanViewDesignationPay = "CanViewDesignationPay";
    /// <summary>Set designation defaults and apply them to staff without pay records.</summary>
    public const string CanSetDesignationPay = "CanSetDesignationPay";
    public const string CanManageCompensation = "CanManageCompensation";
    public const string CanViewPayrollConfiguration = "CanViewPayrollConfiguration";
    public const string CanManagePayrollConfiguration = "CanManagePayrollConfiguration";
    public const string CanViewPayrollRuns = "CanViewPayrollRuns";
    public const string CanCreatePayrollRun = "CanCreatePayrollRun";
    public const string CanApprovePayrollRun = "CanApprovePayrollRun";
    public const string CanCancelPayrollRun = "CanCancelPayrollRun";
    public const string CanViewPayslip = "CanViewPayslip";
    public const string CanViewOwnPayslip = "CanViewOwnPayslip";
    public const string CanExportBankAdvice = "CanExportBankAdvice";
    public const string CanExportPayrollRegister = "CanExportPayrollRegister";
    /// <summary>Exports the monthly PAYE schedule for GRA.</summary>
    public const string CanExportPayeReturn = "CanExportPayeReturn";
    /// <summary>Exports the yearly PAYE schedule for GRA.</summary>
    public const string CanExportAnnualPayeReturn = "CanExportAnnualPayeReturn";
    /// <summary>Exports the monthly SSNIT contributions.</summary>
    public const string CanExportSsnitReturn = "CanExportSsnitReturn";
    /// <summary>Exports the monthly Tier 2 and Tier 3 contributions.</summary>
    public const string CanExportTier2Return = "CanExportTier2Return";
    public const string CanViewPerformanceCycles = "CanViewPerformanceCycles";
    public const string CanManagePerformanceCycles = "CanManagePerformanceCycles";
    public const string CanViewOwnGoals = "CanViewOwnGoals";
    public const string CanViewTeamGoals = "CanViewTeamGoals";
    public const string CanCreateGoal = "CanCreateGoal";
    public const string CanEditGoal = "CanEditGoal";
    public const string CanDeleteGoal = "CanDeleteGoal";
    public const string CanViewPerformanceReviews = "CanViewPerformanceReviews";
    public const string CanSubmitSelfAssessment = "CanSubmitSelfAssessment";
    /// <summary>Records a self-assessment for another employee, with or without an account.</summary>
    public const string CanRecordSelfAssessment = "CanRecordSelfAssessment";
    public const string CanSubmitManagerReview = "CanSubmitManagerReview";
    public const string CanApprovePerformanceReview = "CanApprovePerformanceReview";

    // IT SUPPORT
    public const string CanViewActiveUser = "CanViewActiveUser";
    public const string CanCreateUser = "CanCreateUser";
    public const string CanEditUser = "CanEditUser";
    public const string CanBlockUser = "CanBlockUser";
    public const string CanViewInactiveUser = "CanViewInactiveUser";
    public const string CanUnblockUser = "CanUnblockUser";
    /// <summary>Change which role a user has. Only roles whose permissions the actor holds can be given.</summary>
    public const string CanAssignUserRole = "CanAssignUserRole";
    public const string CanDeleteUser = "CanDeleteUser";
    /// <summary>Lets a user move their own account to another production department.</summary>
    public const string CanSwitchDepartment = "CanSwitchDepartment";
    public const string CanViewAuditTrail = "CanViewAuditTrail";
    public const string CanViewRoles = "CanViewRoles";
    public const string CanCreateRole = "CanCreateRole";
    public const string CanEditRole = "CanEditRole";
    public const string CanDeleteRole = "CanDeleteRole";
    public const string CanViewPermissions = "CanViewPermissions";
    public const string CanUpdateExistingPermission = "CanUpdateExistingPermission";
    public const string CanResetPermission = "CanResetPermission";

    // Settings
    public const string CanViewProductCategories = "CanViewProductCategories";
    public const string CanCreateProductCategory = "CanCreateProductCategory";
    public const string CanEditProductCategory = "CanEditProductCategory";
    public const string CanDeleteProductCategory = "CanDeleteProductCategory";
    public const string CanViewRawCategories = "CanViewRawCategories";
    public const string CanCreateRawCategory = "CanCreateRawCategory";
    public const string CanEditRawCategory = "CanEditRawCategory";
    public const string CanDeleteRawCategory = "CanDeleteRawCategory";
    public const string CanViewPackageCategories = "CanViewPackageCategories";
    public const string CanCreatePackageCategory = "CanCreatePackageCategory";
    public const string CanEditPackageCategory = "CanEditPackageCategory";
    public const string CanDeletePackageCategory = "CanDeletePackageCategory";
    public const string CanViewItemCategory = "CanViewItemCategory";
    public const string CanCreateItemCategory = "CanCreateItemCategory";
    public const string CanEditItemCategory = "CanEditItemCategory";
    public const string CanDeleteItemCategory = "CanDeleteItemCategory";
    public const string CanViewEquipmentCategory = "CanViewEquipmentCategory";
    public const string CanCreateEquipmentCategory = "CanCreateEquipmentCategory";
    public const string CanEditEquipmentCategory = "CanEditEquipmentCategory";
    public const string CanDeleteEquipmentCategory = "CanDeleteEquipmentCategory";
    public const string CanViewMaterialTypes = "CanViewMaterialTypes";
    public const string CanCreateMaterialType = "CanCreateMaterialType";
    public const string CanEditMaterialType = "CanEditMaterialType";
    public const string CanDeleteMaterialType = "CanDeleteMaterialType";
    public const string CanViewUomStyle = "CanViewUomStyle";
    public const string CanCreateUomStyle = "CanCreateUomStyle";
    public const string CanEditUomStyle = "CanEditUomStyle";
    public const string CanDeleteUomStyle = "CanDeleteUomStyle";
    public const string CanViewPackageStyle = "CanViewPackageStyle";
    public const string CanCreatePackageStyle = "CanCreatePackageStyle";
    public const string CanEditPackageStyle = "CanEditPackageStyle";
    public const string CanDeletePackageStyle = "CanDeletePackageStyle";
    public const string CanViewProductState = "CanViewProductState";
    public const string CanCreateProductState = "CanCreateProductState";
    public const string CanEditProductState = "CanEditProductState";
    public const string CanDeleteProductState = "CanDeleteProductState";
    public const string CanViewResources = "CanViewResources";
    public const string CanCreateResource = "CanCreateResource";
    public const string CanEditResource = "CanEditResource";
    public const string CanDeleteResource = "CanDeleteResource";
    public const string CanViewOperations = "CanViewOperations";
    /// <summary>View the linked operations and saved production-board order for a department.</summary>
    public const string CanViewDepartmentProductionBoardOrder = "CanViewDepartmentProductionBoardOrder";
    /// <summary>Reorder a department's production-board columns without changing recorded batch procedures.</summary>
    public const string CanReorderDepartmentProductionBoard = "CanReorderDepartmentProductionBoard";
    public const string CanCreateOperation = "CanCreateOperation";
    public const string CanEditOperation = "CanEditOperation";
    public const string CanDeleteOperation = "CanDeleteOperation";
    /// <summary>Link an operation to the production department that uses it.</summary>
    public const string CanLinkOperationDepartment = "CanLinkOperationDepartment";
    /// <summary>Unlink an operation from its production department.</summary>
    public const string CanUnlinkOperationDepartment = "CanUnlinkOperationDepartment";
    public const string CanViewWorkCenters = "CanViewWorkCenters";
    public const string CanCreateWorkCenter = "CanCreateWorkCenter";
    public const string CanEditWorkCenter = "CanEditWorkCenter";
    public const string CanDeleteWorkCenter = "CanDeleteWorkCenter";
    public const string CanViewSite = "CanViewSite";
    public const string CanCreateSite = "CanCreateSite";
    public const string CanEditWorkSite = "CanEditWorkSite";
    public const string CanDeleteSite = "CanDeleteSite";
    public const string CanViewCountries = "CanViewCountries";
    public const string CanCreateCountries = "CanCreateCountries";
    public const string CanEditCountries = "CanEditCountries";
    public const string CanDeleteCountries = "CanDeleteCountries";
    public const string CanViewPaymentTerms = "CanViewPaymentTerms";
    public const string CanCreatePaymentTerm = "CanCreatePaymentTerm";
    public const string CanEditPaymentTerm = "CanEditPaymentTerm";
    public const string CanDeletePaymentTerm = "CanDeletePaymentTerm";
    public const string CanViewDeliveryModes = "CanViewDeliveryModes";
    public const string CanCreateDeliveryMode = "CanCreateDeliveryMode";
    public const string CanEditDeliveryMode = "CanEditDeliveryMode";
    public const string CanDeleteDeliveryMode = "CanDeleteDeliveryMode";
    public const string CanViewCharges = "CanViewCharges";
    public const string CanCreateCharges = "CanCreateCharges";
    public const string CanEditCharges = "CanEditCharges";
    public const string CanDeleteCharges = "CanDeleteCharges";
    public const string CanViewThreshold = "CanViewThreshold";
    public const string CanCreateThreshold = "CanCreateThreshold";
    public const string CanEditThreshold = "CanEditThreshold";
    public const string CanDeleteThreshold = "CanDeleteThreshold";
    public const string CanViewCodeSettings = "CanViewCodeSettings";
    public const string CanCreateNewCodes = "CanCreateNewCodes";
    public const string CanEditCodeSettings = "CanEditCodeSettings";
    public const string CanDeleteCodeSettings = "CanDeleteCodeSettings";
    public const string CanViewQuestions = "CanViewQuestions";
    public const string CanCreateQuestions = "CanCreateQuestions";
    public const string CanEditQuestions = "CanEditQuestions";
    public const string CanRepairQuestionFormula = "CanRepairQuestionFormula";
    public const string CanRepairTestFormula = "CanRepairTestFormula";
    /// <summary>Recalculate repaired Percentage formula results that were stored as fractions, with a recorded reason.</summary>
    public const string CanRecalculatePercentageFormulaResults = "CanRecalculatePercentageFormulaResults";
    /// <summary>See which open tests of a worksheet template miss fields added after assignment, and preview the template repair.</summary>
    public const string CanViewTemplateRepair = "CanViewTemplateRepair";
    /// <summary>Apply a reviewed template repair: give fields added to a template to analysts already on its open tests.</summary>
    public const string CanApplyTemplateRepair = "CanApplyTemplateRepair";
    public const string CanDeleteQuestions = "CanDeleteQuestions";
    public const string CanApplyFormulaMigration = "CanApplyFormulaMigration";
    public const string CanViewReviewFormulaRevision = "CanViewReviewFormulaRevision";
    public const string CanReviewFormulaRevision = "CanReviewFormulaRevision";
    public const string CanViewApproveFormulaRevision = "CanViewApproveFormulaRevision";
    public const string CanApproveFormulaRevision = "CanApproveFormulaRevision";
    /// <summary>Return a formula revision in review to draft, with a comment, for its author to correct.</summary>
    public const string CanReturnFormulaRevision = "CanReturnFormulaRevision";
    public const string CanExecuteFormulaResponse = "CanExecuteFormulaResponse";
    public const string CanReviewFormRevision = "CanReviewFormRevision";
    public const string CanApproveFormRevision = "CanApproveFormRevision";
    public const string CanViewTemplate = "CanViewTemplate";
    public const string CanCreateTemplate = "CanCreateTemplate";
    public const string CanEditTemplate = "CanEditTemplate";
    public const string CanDeleteTemplate = "CanDeleteTemplate";
    /// <summary>View the acceptance limits of a template's tests.</summary>
    public const string CanViewTemplateLimits = "CanViewTemplateLimits";
    /// <summary>Set or change the acceptance limits of a template's tests. Specifications that use the template need approval again.</summary>
    public const string CanEditTemplateLimits = "CanEditTemplateLimits";
    public const string CanViewAlerts = "CanViewAlerts";
    public const string CanCreateNewAlerts = "CanCreateNewAlerts";
    public const string CanEditAlerts = "CanEditAlerts";
    public const string CanEnableDisableAlerts = "CanEnableDisableAlerts";
    public const string CanDeleteAlerts = "CanDeleteAlerts";
    public const string CanViewApprovals = "CanViewApprovals";
    public const string CanCreateNewApproval = "CanCreateNewApproval";
    public const string CanEditApprovalWorkflow = "CanEditApprovalWorkflow";
    public const string CanDeleteApprovals = "CanDeleteApprovals";
    /// <summary>See which roles and users review each document type.</summary>
    public const string CanViewDocumentReviewSettings = "CanViewDocumentReviewSettings";
    /// <summary>Create or change who reviews a document type.</summary>
    public const string CanEditDocumentReviewSettings = "CanEditDocumentReviewSettings";
    /// <summary>Remove a document type's review step.</summary>
    public const string CanDeleteDocumentReviewSettings = "CanDeleteDocumentReviewSettings";
    /// <summary>See the records waiting for your review or returned to you.</summary>
    public const string CanViewPendingReviews = "CanViewPendingReviews";
    /// <summary>Return a foreign purchase order awaiting check to its preparer for correction.</summary>
    public const string CanReturnForeignPurchaseOrderCheck = "CanReturnForeignPurchaseOrderCheck";
    /// <summary>Return a local purchase order awaiting check to its preparer for correction.</summary>
    public const string CanReturnLocalPurchaseOrderCheck = "CanReturnLocalPurchaseOrderCheck";
    /// <summary>Correct a raw material purchase requisition while it is in review, and send it back for review.</summary>
    public const string CanEditRawMaterialPurchaseRequisition = "CanEditRawMaterialPurchaseRequisition";
    /// <summary>Correct a packaging material purchase requisition while it is in review, and send it back for review.</summary>
    public const string CanEditPackageMaterialPurchaseRequisition = "CanEditPackageMaterialPurchaseRequisition";
    /// <summary>Confirm the review of a raw material purchase requisition, which sends it for approval.</summary>
    public const string CanReviewRawMaterialPurchaseRequisition = "CanReviewRawMaterialPurchaseRequisition";
    /// <summary>Confirm the review of a packaging material purchase requisition, which sends it for approval.</summary>
    public const string CanReviewPackageMaterialPurchaseRequisition = "CanReviewPackageMaterialPurchaseRequisition";
    /// <summary>Return a raw material purchase requisition in review to its preparer for correction.</summary>
    public const string CanReturnRawMaterialPurchaseRequisition = "CanReturnRawMaterialPurchaseRequisition";
    /// <summary>Return a packaging material purchase requisition in review to its preparer for correction.</summary>
    public const string CanReturnPackageMaterialPurchaseRequisition = "CanReturnPackageMaterialPurchaseRequisition";
    /// <summary>Confirm the review of a raw material stock requisition, which sends it for approval.</summary>
    public const string CanReviewRawMaterialStockRequisition = "CanReviewRawMaterialStockRequisition";
    /// <summary>Confirm the review of a packaging material stock requisition, which sends it for approval.</summary>
    public const string CanReviewPackageMaterialStockRequisition = "CanReviewPackageMaterialStockRequisition";
    /// <summary>Return a raw material stock requisition in review to its preparer for correction.</summary>
    public const string CanReturnRawMaterialStockRequisition = "CanReturnRawMaterialStockRequisition";
    /// <summary>Return a packaging material stock requisition in review to its preparer for correction.</summary>
    public const string CanReturnPackageMaterialStockRequisition = "CanReturnPackageMaterialStockRequisition";
    /// <summary>Confirm the review of a billing sheet, which sends it for approval.</summary>
    public const string CanReviewBillingSheet = "CanReviewBillingSheet";
    /// <summary>Return a billing sheet in review to its preparer for correction.</summary>
    public const string CanReturnBillingSheet = "CanReturnBillingSheet";
    /// <summary>Confirm the review of a staff requisition, which sends it for approval.</summary>
    public const string CanReviewStaffRequisition = "CanReviewStaffRequisition";
    /// <summary>Return a staff requisition in review to its preparer for correction.</summary>
    public const string CanReturnStaffRequisition = "CanReturnStaffRequisition";
    /// <summary>Confirm the review of an overtime request, which sends it for approval.</summary>
    public const string CanReviewOvertimeRequest = "CanReviewOvertimeRequest";
    /// <summary>Return an overtime request in review to its preparer for correction.</summary>
    public const string CanReturnOvertimeRequest = "CanReturnOvertimeRequest";
    /// <summary>Confirm the review of a leave request, which sends it for approval.</summary>
    public const string CanReviewLeaveRequest = "CanReviewLeaveRequest";
    /// <summary>Return a leave request in review to its preparer for correction.</summary>
    public const string CanReturnLeaveRequest = "CanReturnLeaveRequest";
    /// <summary>Confirm the review of a job request, which sends it for approval.</summary>
    public const string CanReviewJobRequest = "CanReviewJobRequest";
    /// <summary>Return a job request in review to its preparer for correction.</summary>
    public const string CanReturnJobRequest = "CanReturnJobRequest";
    /// <summary>Confirm the review of a packing list, which sends it for approval.</summary>
    public const string CanReviewPackingList = "CanReviewPackingList";
    /// <summary>Return a packing list in review to its preparer for correction.</summary>
    public const string CanReturnPackingList = "CanReturnPackingList";
    /// <summary>Check issued raw material: confirm the issue's review, signed on the voucher as "Checked by".</summary>
    public const string CanCheckRawMaterialIssue = "CanCheckRawMaterialIssue";
    /// <summary>Check issued packaging material: confirm the issue's review, signed on the voucher as "Checked by".</summary>
    public const string CanCheckPackagingMaterialIssue = "CanCheckPackagingMaterialIssue";
    /// <summary>Return a raw material issue to the store for correction through the issued-material repair.</summary>
    public const string CanReturnRawMaterialIssue = "CanReturnRawMaterialIssue";
    /// <summary>Return a packaging material issue to the store for correction through the issued-material repair.</summary>
    public const string CanReturnPackagingMaterialIssue = "CanReturnPackagingMaterialIssue";
    public const string CanViewSignatureSettings = "CanViewSignatureSettings";
    public const string CanCreateSignatureSettings = "CanCreateSignatureSettings";
    public const string CanViewChangePassword = "CanViewChangePassword";
    public const string CanChangePassword = "CanChangePassword";

    // Inventory Management
    public const string CanViewManufacturers = "CanViewManufacturers";
    public const string CanCreateManufacturer = "CanCreateManufacturer";
    public const string CanUpdateManufacturerDetails = "CanUpdateManufacturerDetails";
    public const string CanDeleteManufacturer = "CanDeleteManufacturer";
    public const string CanViewVendors = "CanViewVendors";
    public const string CanCreateVendor = "CanCreateVendor";
    public const string CanUpdateVendorDetails = "CanUpdateVendorDetails";
    public const string CanDeleteVendor = "CanDeleteVendor";
    public const string CanViewSupplierCertifications = "CanViewSupplierCertifications";
    public const string CanManageSupplierCertifications = "CanManageSupplierCertifications";
    public const string CanViewSupplierPerformance = "CanViewSupplierPerformance";
    public const string CanManageSupplierContracts = "CanManageSupplierContracts";
    public const string CanViewSupplierSpend = "CanViewSupplierSpend";
    public const string CanViewWarehouses = "CanViewWarehouses";
    /// <summary>Create a warehouse. New in the permissions audit (phase 3); granted to nobody until assigned.</summary>
    public const string CanCreateWarehouse = "CanCreateWarehouse";
    public const string CanEditWarehouse = "CanEditWarehouse";
    public const string CanDeleteWarehouse = "CanDeleteWarehouse";
    public const string CanViewLocations = "CanViewLocations";
    public const string CanAddNewLocation = "CanAddNewLocation";
    public const string CanEditLocation = "CanEditLocation";
    public const string CanDeleteLocation = "CanDeleteLocation";
    public const string CanViewRacks = "CanViewRacks";
    public const string CanAddNewRack = "CanAddNewRack";
    public const string CanEditRack = "CanEditRack";
    public const string CanDeleteRack = "CanDeleteRack";
    public const string CanViewShelves = "CanViewShelves";
    public const string CanAddNewShelf = "CanAddNewShelf";
    public const string CanEditShelf = "CanEditShelf";
    public const string CanDeleteShelf = "CanDeleteShelf";
    public const string CanViewEquipment = "CanViewEquipment";
    public const string CanCreateEquipment = "CanCreateEquipment";
    public const string CanEditEquipmentDetails = "CanEditEquipmentDetails";
    public const string CanDeleteEquipment = "CanDeleteEquipment";
    public const string CanViewQcEquipment = "CanViewQcEquipment";
    public const string CanCreateQcEquipment = "CanCreateQcEquipment";
    public const string CanEditQcEquipmentDetails = "CanEditQcEquipmentDetails";
    public const string CanDeleteQcEquipment = "CanDeleteQcEquipment";
    public const string CanViewQcEquipmentCalibration = "CanViewQcEquipmentCalibration";
    public const string CanUpdateQcEquipmentCalibration = "CanUpdateQcEquipmentCalibration";
    public const string CanViewInstrumentCalibration = "CanViewInstrumentCalibration";
    public const string CanUpdateInstrumentCalibration = "CanUpdateInstrumentCalibration";
    public const string CanViewUnitOfMeasure = "CanViewUnitOfMeasure";
    public const string CanCreateUnitOfMeasure = "CanCreateUnitOfMeasure";
    public const string CanEditUnitOfMeasure = "CanEditUnitOfMeasure";
    public const string CanDeleteUnitOfMeasure = "CanDeleteUnitOfMeasure";

    // Organizational Structure
    public const string CanViewDepartments = "CanViewDepartments";
    public const string CanCreateNewDepartment = "CanCreateNewDepartment";
    public const string CanEditDepartment = "CanEditDepartment";
    public const string CanDeleteDepartment = "CanDeleteDepartment";
    public const string CanViewWorkingDays = "CanViewWorkingDays";
    public const string CanCreateWorkingDays = "CanCreateWorkingDays";
    public const string CanResetWorkingDays = "CanResetWorkingDays";
    public const string CanViewHolidays = "CanViewHolidays";
    public const string CanCreateHoliday = "CanCreateHoliday";
    public const string CanEditHoliday = "CanEditHoliday";
    public const string CanDeleteHoliday = "CanDeleteHoliday";
    public const string CanViewShiftTypes = "CanViewShiftTypes";
    public const string CanCreateShiftType = "CanCreateShiftType";
    public const string CanEditShiftType = "CanEditShiftType";
    public const string CanDeleteShiftType = "CanDeleteShiftType";
    public const string CanViewShiftSchedule = "CanViewShiftSchedule";
    public const string CanCreateShiftSchedule = "CanCreateShiftSchedule";
    public const string CanEditShiftSchedule = "CanEditShiftSchedule";
    public const string CanDeleteShiftSchedule = "CanDeleteShiftSchedule";
    public const string CanViewShiftCategories = "CanViewShiftCategories";
    public const string CanCreateShiftCategory = "CanCreateShiftCategory";
    public const string CanEditShiftCategory = "CanEditShiftCategory";
    public const string CanDeleteShiftCategory = "CanDeleteShiftCategory";
    public const string CanViewWorkingHoursPolicy = "CanViewWorkingHoursPolicy";
    public const string CanManageWorkingHoursPolicy = "CanManageWorkingHoursPolicy";
    public const string CanViewShiftCrews = "CanViewShiftCrews";
    public const string CanCreateShiftCrew = "CanCreateShiftCrew";
    public const string CanEditShiftCrew = "CanEditShiftCrew";
    public const string CanDeleteShiftCrew = "CanDeleteShiftCrew";
    public const string CanViewShiftPatterns = "CanViewShiftPatterns";
    public const string CanCreateShiftPattern = "CanCreateShiftPattern";
    public const string CanEditShiftPattern = "CanEditShiftPattern";
    public const string CanDeleteShiftPattern = "CanDeleteShiftPattern";
    public const string CanSubmitShiftRoster = "CanSubmitShiftRoster";
    public const string CanApproveShiftRoster = "CanApproveShiftRoster";
    public const string CanChangePublishedShiftRoster = "CanChangePublishedShiftRoster";
    public const string CanPlanAllDepartmentShifts = "CanPlanAllDepartmentShifts";
    public const string CanViewShiftRosterRules = "CanViewShiftRosterRules";
    public const string CanManageShiftRosterRules = "CanManageShiftRosterRules";
    public const string CanViewShiftSwapRequests = "CanViewShiftSwapRequests";
    public const string CanApproveShiftSwap = "CanApproveShiftSwap";
    public const string CanViewOwnShifts = "CanViewOwnShifts";
    public const string CanRequestShiftSwap = "CanRequestShiftSwap";
    public const string CanViewSkills = "CanViewSkills";
    public const string CanCreateSkill = "CanCreateSkill";
    public const string CanEditSkill = "CanEditSkill";
    public const string CanDeleteSkill = "CanDeleteSkill";
    public const string CanViewTrainingRecords = "CanViewTrainingRecords";
    public const string CanCreateTrainingRecord = "CanCreateTrainingRecord";
    public const string CanWithdrawTrainingRecord = "CanWithdrawTrainingRecord";
    public const string CanViewStaffingNeeds = "CanViewStaffingNeeds";
    public const string CanCreateStaffingNeed = "CanCreateStaffingNeed";
    public const string CanEditStaffingNeed = "CanEditStaffingNeed";
    public const string CanDeleteStaffingNeed = "CanDeleteStaffingNeed";
    public const string CanViewShiftHandovers = "CanViewShiftHandovers";
    public const string CanWriteShiftHandover = "CanWriteShiftHandover";
    public const string CanReceiveShiftHandover = "CanReceiveShiftHandover";
    public const string CanViewStepSigningRules = "CanViewStepSigningRules";
    public const string CanManageStepSigningRules = "CanManageStepSigningRules";
    public const string CanViewStepExceptions = "CanViewStepExceptions";
    public const string CanApproveStepException = "CanApproveStepException";
    public const string CanViewEmploymentContracts = "CanViewEmploymentContracts";
    public const string CanCreateEmploymentContract = "CanCreateEmploymentContract";
    public const string CanEditEmploymentContract = "CanEditEmploymentContract";
    public const string CanConfirmProbation = "CanConfirmProbation";
    public const string CanViewEmploymentRules = "CanViewEmploymentRules";
    public const string CanManageEmploymentRules = "CanManageEmploymentRules";
    public const string CanViewLeavers = "CanViewLeavers";
    public const string CanCreateLeaver = "CanCreateLeaver";
    public const string CanEditLeaver = "CanEditLeaver";
    public const string CanClearLeaverItem = "CanClearLeaverItem";
    public const string CanCompleteLeaver = "CanCompleteLeaver";
    public const string CanViewLeaverChecklist = "CanViewLeaverChecklist";
    public const string CanManageLeaverChecklist = "CanManageLeaverChecklist";
    public const string CanViewVacancies = "CanViewVacancies";
    public const string CanCreateVacancy = "CanCreateVacancy";
    public const string CanEditVacancy = "CanEditVacancy";
    public const string CanViewCandidates = "CanViewCandidates";
    public const string CanCreateCandidate = "CanCreateCandidate";
    public const string CanEditCandidate = "CanEditCandidate";
    public const string CanRecordInterview = "CanRecordInterview";
    public const string CanMakeJobOffer = "CanMakeJobOffer";
    public const string CanHireCandidate = "CanHireCandidate";
    public const string CanDeleteCandidate = "CanDeleteCandidate";
    public const string CanViewStaffCases = "CanViewStaffCases";
    public const string CanCreateStaffCase = "CanCreateStaffCase";
    public const string CanEditStaffCase = "CanEditStaffCase";
    public const string CanDecideStaffCase = "CanDecideStaffCase";

    // Reports
    public const string CanViewHumanResourcesReport = "CanViewHumanResourcesReport";
    public const string CanViewInventoryReport = "CanViewInventoryReport";
    public const string CanViewQcAndQaReport = "CanViewQcAndQaReport";
    public const string CanViewWarehouseReport = "CanViewWarehouseReport";
    public const string CanViewStoreAndInventoryReport = "CanViewStoreAndInventoryReport";
    public const string CanViewProcurementReport = "CanViewProcurementReport";
    public const string CanViewFgtnReport = "CanViewFgtnReport";

    // One key per report (reports hub). The group keys above still guard the older register reports.
    /// <summary>Run and print the approved manufacturer list for raw and packaging materials.</summary>
    public const string CanViewApprovedManufacturerListReport = "CanViewApprovedManufacturerListReport";
    /// <summary>Run and print the supplier directory report.</summary>
    public const string CanViewSupplierDirectoryReport = "CanViewSupplierDirectoryReport";
    /// <summary>Run and print the manufacturer directory report.</summary>
    public const string CanViewManufacturerDirectoryReport = "CanViewManufacturerDirectoryReport";
    /// <summary>Run and print the supplier and manufacturer mapping, summary.</summary>
    public const string CanViewSupplierMappingSummaryReport = "CanViewSupplierMappingSummaryReport";
    /// <summary>Run and print the supplier and manufacturer mapping, detail.</summary>
    public const string CanViewSupplierMappingDetailReport = "CanViewSupplierMappingDetailReport";
    /// <summary>Run and print the purchase orders report.</summary>
    public const string CanViewPurchaseOrdersReport = "CanViewPurchaseOrdersReport";
    /// <summary>Run and print the invoiced purchase orders report.</summary>
    public const string CanViewInvoicedPurchaseOrdersReport = "CanViewInvoicedPurchaseOrdersReport";
    /// <summary>Run and print the shipments report.</summary>
    public const string CanViewShipmentsReport = "CanViewShipmentsReport";
    /// <summary>Run and print the material list report.</summary>
    public const string CanViewMaterialListReport = "CanViewMaterialListReport";
    /// <summary>Run and print the materials per department report.</summary>
    public const string CanViewMaterialsPerDepartmentReport = "CanViewMaterialsPerDepartmentReport";
    /// <summary>Run and print the material stock report, summary.</summary>
    public const string CanViewMaterialStockSummaryReport = "CanViewMaterialStockSummaryReport";
    /// <summary>Run and print the material stock report, detail by batch.</summary>
    public const string CanViewMaterialStockDetailReport = "CanViewMaterialStockDetailReport";
    /// <summary>Run and print the stock count sheet.</summary>
    public const string CanViewStockCountSheetReport = "CanViewStockCountSheetReport";
    /// <summary>Run and print the expired stock report.</summary>
    public const string CanViewExpiredStockReport = "CanViewExpiredStockReport";
    /// <summary>Run, print and export the expiry risk report: stock that expires, what will probably be left of it, and its cost.</summary>
    public const string CanViewExpiryRiskReport = "CanViewExpiryRiskReport";
    /// <summary>Run and print the inventory valuation report.</summary>
    public const string CanViewInventoryValuationReport = "CanViewInventoryValuationReport";
    /// <summary>Run and print the monthly production schedule report.</summary>
    public const string CanViewMonthlyProductionScheduleReport = "CanViewMonthlyProductionScheduleReport";
    /// <summary>Run and print the daily production schedule report.</summary>
    public const string CanViewDailyProductionScheduleReport = "CanViewDailyProductionScheduleReport";
    /// <summary>Run and print the product readiness report.</summary>
    public const string CanViewProductReadinessReport = "CanViewProductReadinessReport";
    /// <summary>Run and print the BMR issued report.</summary>
    public const string CanViewBmrIssuedReport = "CanViewBmrIssuedReport";
    /// <summary>Run and print the list of BMRs issued for one product.</summary>
    public const string CanViewBmrIssuedByProductReport = "CanViewBmrIssuedByProductReport";
    /// <summary>Run and print the stock issued to production batches.</summary>
    public const string CanViewStockIssuedReport = "CanViewStockIssuedReport";
    /// <summary>Run and print the production monthly report, one row per batch.</summary>
    public const string CanViewProductionMonthlyReport = "CanViewProductionMonthlyReport";
    /// <summary>Run and print the monthly production schedule summary by product and market.</summary>
    public const string CanViewProductionScheduleSummaryReport = "CanViewProductionScheduleSummaryReport";
    /// <summary>Run and print the batch value report: packing style, unit price, expected and actual quantity.</summary>
    public const string CanViewProductionBatchValueReport = "CanViewProductionBatchValueReport";
    /// <summary>Run, print and export the batch yield report: what packed batches gave against their expected yield, and where the difference arose.</summary>
    public const string CanViewBatchYieldReport = "CanViewBatchYieldReport";
    /// <summary>Run, print and export the planned output report: batches planned to end in a period, what was packed, and what is late or missing.</summary>
    public const string CanViewPlannedOutputReport = "CanViewPlannedOutputReport";
    /// <summary>Run, print and export the packaging use report: packaging material received for packed batches and what became of it.</summary>
    public const string CanViewPackagingUseReport = "CanViewPackagingUseReport";
    /// <summary>Run, print and export the batch time report: how long batches took, step by step, and where they wait.</summary>
    public const string CanViewBatchTimeReport = "CanViewBatchTimeReport";
    /// <summary>Run and print the product list report.</summary>
    public const string CanViewProductListReport = "CanViewProductListReport";
    /// <summary>Run and print the department product list report.</summary>
    public const string CanViewDepartmentProductListReport = "CanViewDepartmentProductListReport";
    /// <summary>Run and print the product stock report, summary.</summary>
    public const string CanViewProductStockSummaryReport = "CanViewProductStockSummaryReport";
    /// <summary>Run and print the product stock report, detail by batch.</summary>
    public const string CanViewProductStockDetailReport = "CanViewProductStockDetailReport";
    /// <summary>Run and print the finished goods transfer report, summary.</summary>
    public const string CanViewFinishedGoodsTransferSummaryReport = "CanViewFinishedGoodsTransferSummaryReport";
    /// <summary>Run and print the finished goods transfer report, detail.</summary>
    public const string CanViewFinishedGoodsTransferDetailReport = "CanViewFinishedGoodsTransferDetailReport";
    /// <summary>Run and print the month's finished goods transfers by department.</summary>
    public const string CanViewFinishedGoodsTransferByDepartmentReport = "CanViewFinishedGoodsTransferByDepartmentReport";
    /// <summary>Run and print the invoiced products report.</summary>
    public const string CanViewInvoicedProductsReport = "CanViewInvoicedProductsReport";
    /// <summary>Run and print a customer's invoices for a year or a month.</summary>
    public const string CanViewCustomerInvoicesReport = "CanViewCustomerInvoicesReport";
    /// <summary>Run and print the store items report.</summary>
    public const string CanViewStoreItemsReport = "CanViewStoreItemsReport";
    /// <summary>Run and print the store stock report.</summary>
    public const string CanViewStoreStockReport = "CanViewStoreStockReport";
    /// <summary>Run and print the vendor item mapping, summary.</summary>
    public const string CanViewVendorItemMappingSummaryReport = "CanViewVendorItemMappingSummaryReport";
    /// <summary>Run and print the vendor item mapping, detail.</summary>
    public const string CanViewVendorItemMappingDetailReport = "CanViewVendorItemMappingDetailReport";
    /// <summary>Run and print the employee master list.</summary>
    public const string CanViewEmployeeMasterListReport = "CanViewEmployeeMasterListReport";
    /// <summary>Run and print the staff count by grade report.</summary>
    public const string CanViewStaffGradeReport = "CanViewStaffGradeReport";
    /// <summary>Run and print the staff total report.</summary>
    public const string CanViewStaffTotalReport = "CanViewStaffTotalReport";
    /// <summary>Run and print the staff gender ratio report.</summary>
    public const string CanViewStaffGenderRatioReport = "CanViewStaffGenderRatioReport";
    /// <summary>Run and print the new hires and exits report.</summary>
    public const string CanViewNewHiresAndExitsReport = "CanViewNewHiresAndExitsReport";
    /// <summary>Run and print the staff turnover report.</summary>
    public const string CanViewStaffTurnoverReport = "CanViewStaffTurnoverReport";
    /// <summary>Run and print the leave overview report.</summary>
    public const string CanViewLeaveOverviewReport = "CanViewLeaveOverviewReport";
    /// <summary>Run and print the daily attendance report.</summary>
    public const string CanViewDailyAttendanceReport = "CanViewDailyAttendanceReport";
    /// <summary>Run and print the department attendance report.</summary>
    public const string CanViewDepartmentAttendanceReport = "CanViewDepartmentAttendanceReport";
    /// <summary>Run and print the report on lateness, absence, missing punches and work outside the shift.</summary>
    public const string CanViewAttendanceExceptionsReport = "CanViewAttendanceExceptionsReport";
    /// <summary>Run and print the report on planned and worked hours.</summary>
    public const string CanViewAttendanceHoursReport = "CanViewAttendanceHoursReport";
    /// <summary>Run and print the report on attendance trend by department.</summary>
    public const string CanViewAttendanceTrendReport = "CanViewAttendanceTrendReport";
    /// <summary>See the financial KPI report of a company one is a member of.</summary>
    public const string CanViewFinancialKpiReport = "CanViewFinancialKpiReport";
    /// <summary>See the EHS KPI report: injury rates, prevention and compliance as totals, never names.</summary>
    public const string CanViewEhsKpiReport = "CanViewEhsKpiReport";
    /// <summary>See the global KPI report: quality, production, supply and people. Its finance and EHS parts also need their own keys.</summary>
    public const string CanViewGlobalKpiReport = "CanViewGlobalKpiReport";
    /// <summary>See what each product of a finance company earned, with its prices, costs and customers. Membership of the company is needed too.</summary>
    public const string CanViewProductProfitabilityReport = "CanViewProductProfitabilityReport";

    // IT Support Tickets
    public const string CanCreateTicket = "CanCreateTicket";
    public const string CanViewAllTickets = "CanViewAllTickets";
    public const string CanAssignTicket = "CanAssignTicket";
    public const string CanCloseTicket = "CanCloseTicket";
    public const string CanCommentOnTicket = "CanCommentOnTicket";
}

public static class PermissionUtils
{
    public static IEnumerable<PermissionDto> GeneratePermissions()
    {
        string GenerateDisplayName(string key) => Regex.Replace(key, "(\\B[A-Z])", " $1");
        string CreateDescription(string name) => $"Allows the user to {name[3..].ToLower()}.";
        var permissions = new List<PermissionDto>();

        Action<string, string, string> addPermission = (module, submodule, key) =>
        {
            var name = GenerateDisplayName(key);
            permissions.Add(
                new PermissionDto(module, submodule, key, name, CreateDescription(name))
            );
        };

        addPermission(PermissionModules.Warehouse, "Expired Materials", PermissionKeys.CanUpdateMigrationRetestDate);
        addPermission(PermissionModules.Warehouse, "Expired Materials", PermissionKeys.CanUpdateMigrationBatchDetails);
        addPermission(PermissionModules.Procurement, "Store Item GRNs", PermissionKeys.CanCreateItemGrn);
        addPermission(PermissionModules.Procurement, "Store Item GRNs", PermissionKeys.CanEditItemGrn);
        addPermission(PermissionModules.Procurement, "Store Item GRNs", PermissionKeys.CanDeleteItemGrn);
        addPermission(PermissionModules.Settings, "Products", PermissionKeys.CanManageOtherCollectionTypes);
        addPermission(PermissionModules.Production, "Equipment", PermissionKeys.CanUploadEquipment);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanUploadProductStock);
        addPermission(PermissionModules.Procurement, "Purchase Order Invoices", PermissionKeys.CanCreatePurchaseOrderInvoice);
        addPermission(PermissionModules.Procurement, "Purchase Order Invoices", PermissionKeys.CanDeletePurchaseOrderInvoice);
        addPermission(PermissionModules.Production, "Work Orders", PermissionKeys.CanCreateWorkOrder);
        addPermission(PermissionModules.Production, "Work Orders", PermissionKeys.CanEditWorkOrder);
        addPermission(PermissionModules.Production, "Work Orders", PermissionKeys.CanDeleteWorkOrder);
        addPermission(PermissionModules.Warehouse, "Arrival Locations", PermissionKeys.CanCreateArrivalLocation);
        addPermission(PermissionModules.Warehouse, "Arrival Locations", PermissionKeys.CanEditArrivalLocation);
        addPermission(PermissionModules.Warehouse, "Arrival Locations", PermissionKeys.CanConfirmMaterialArrival);
        addPermission(PermissionModules.Warehouse, "Material Batches", PermissionKeys.CanCreateMaterialBatch);
        addPermission(PermissionModules.Warehouse, "Material Batches", PermissionKeys.CanImportMaterialBatches);
        addPermission(PermissionModules.Warehouse, "Material Batches", PermissionKeys.CanMoveMaterialBatch);
        addPermission(PermissionModules.Warehouse, "Material Batches", PermissionKeys.CanConsumeMaterialAtLocation);
        addPermission(PermissionModules.Warehouse, "Material Batches", PermissionKeys.CanChangeMaterialBatchStatus);
        addPermission(PermissionModules.Warehouse, "Material Batches", PermissionKeys.CanRequestMaterialBatchRetest);
        addPermission(PermissionModules.Warehouse, "Material Batches", PermissionKeys.CanCompleteMaterialBatchRetest);
        addPermission(PermissionModules.Warehouse, "Material Batches", PermissionKeys.CanFixStockInconsistencies);
        addPermission(PermissionModules.Procurement, "Purchase Requisition Sourcing", PermissionKeys.CanEditSourceRequisition);
        addPermission(PermissionModules.Procurement, "Purchase Requisition Sourcing", PermissionKeys.CanDeleteSourceRequisition);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewHrDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewHrExecutiveSummary);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewProductionHealthDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewFgtnDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewWarehouseDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewInventoryCommandCenter);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewLogisticsDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewProcurementDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewQcDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewQaDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewServicesDashboard);
        addPermission(PermissionModules.Reports, "Dashboards", PermissionKeys.CanViewStoresDashboard);
        // Products (audit phase 2): Production authors, QA maintains, the FG warehouse lists.
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProducts);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanImportProductionProducts);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanExportProductionProducts);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductInfo);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanCreateProductionProduct);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanEditProductionProductInfo);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanDeleteProductionProduct);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductBom);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanAddProductionProductBom);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanEditProductionProductBom);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanDeleteProductionProductBom);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanArchiveProductionProductBom);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanImportProductionProductBom);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductPackingMaterials);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanAddProductionProductPackingMaterials);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanEditProductionProductPackingMaterials);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanDeleteProductionProductPackingMaterials);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanImportProductionProductPackingMaterials);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductPackingStyles);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanAddProductionProductPackingStyles);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanEditProductionProductPackingStyles);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductPackingStyleHistory);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanDeleteProductionProductPackingStyles);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductPackingOrder);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanEditProductionProductPackingOrder);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductProcedure);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanAddProductionProductProcedure);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanEditProductionProductProcedure);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanDeleteProductionProductProcedure);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductSpecifications);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductStps);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanViewProductionProductArds);
        addPermission(PermissionModules.Production, "Products", PermissionKeys.CanPrintProductionProduct);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanViewApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanCreateApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanEditApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanEditApprovedVendorListDraft);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanSubmitApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanDeleteApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanReviseApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanReviewApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanReturnApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanApproveApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanRejectApprovedVendorList);
        addPermission(PermissionModules.QualityAssurance, "Approved Vendor List", PermissionKeys.CanPrintApprovedVendorList);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanViewRawMaterialStpRevisions);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanCreateRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanImportRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanEditRawMaterialStpRevisionDraft);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanSubmitRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanEditRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanReviseRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanReviewRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanReturnRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanApproveRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanRejectRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanDeleteRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanViewPackagingMaterialStpRevisions);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanCreatePackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanImportPackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanEditPackagingMaterialStpRevisionDraft);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanSubmitPackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanEditPackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanRevisePackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanReviewPackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanReturnPackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanApprovePackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanRejectPackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanDeletePackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanViewProductStpRevisions);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanCreateProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanImportProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanEditProductStpRevisionDraft);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanSubmitProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanEditProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanReviseProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanReviewProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanReturnProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanApproveProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanRejectProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanDeleteProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanExportRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanPrintRawMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanExportPackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialStp, PermissionKeys.CanPrintPackagingMaterialStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanExportProductStpRevision);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductStp, PermissionKeys.CanPrintProductStpRevision);
        addPermission(PermissionModules.Procurement, "Approved Vendor List", PermissionKeys.CanViewApprovedVendorEligibility);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProducts);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductInfo);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanEditQaProductInfo);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductBom);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanAddQaProductBom);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanEditQaProductBom);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanDeleteQaProductBom);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanArchiveQaProductBom);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductPackingMaterials);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanAddQaProductPackingMaterials);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanEditQaProductPackingMaterials);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanDeleteQaProductPackingMaterials);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductPackingStyles);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanAddQaProductPackingStyles);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanEditQaProductPackingStyles);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductPackingStyleHistory);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanDeleteQaProductPackingStyles);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewProductReleaseTests);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanEditProductReleaseTests);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductPackingOrder);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanEditQaProductPackingOrder);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductProcedure);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanAddQaProductProcedure);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanEditQaProductProcedure);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanDeleteQaProductProcedure);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductSpecifications);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductArds);
        addPermission(PermissionModules.QualityAssurance, "Products", PermissionKeys.CanViewQaProductStps);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanVerifyFinishedGoodsCustomerPo);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanClearFinishedGoodsDispatch);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanDispatchFinishedGoods);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanViewFinishedGoodsShipping);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanViewBatchSubstitutions);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanRequestBatchSubstitution);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanApproveBatchSubstitution);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanRejectBatchSubstitution);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanHoldFinishedGoods);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanReleaseFinishedGoodsHold);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanViewProductRecalls);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanCreateProductRecall);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanNotifyProductRecall);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanRecordProductRecallRecovery);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanDisposeProductRecallRecovery);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanCloseProductRecall);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanPrintProductRecall);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanCancelFinishedGoodsAllocation);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanReviseFinishedGoodsPackingList);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Allocations", PermissionKeys.CanVoidFinishedGoodsInvoice);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanDisposeRecalledFinishedGoodsStock);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Products", PermissionKeys.CanReconcileFinishedGoodsStock);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Products", PermissionKeys.CanApplyFinishedGoodsStockAdjustment);
        addPermission(PermissionModules.Finance, "Costing", PermissionKeys.CanConfirmFinishedGoodsCosting);
        addPermission(PermissionModules.Finance, "Product Recall Settlements", PermissionKeys.CanRecordProductRecallSettlement);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Waybill, PermissionKeys.CanPrintFinishedGoodsWaybill);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanReopenProductRecall);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Product Recalls", PermissionKeys.CanUpdateProductRecallDecision);
        addPermission(PermissionModules.FinishedGoodsWarehouse, "Products", PermissionKeys.CanViewFgProducts);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.GoodsReceiptNote, PermissionKeys.CanApproveMaterialBatch);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.AnalyticalTestRequestProducts, PermissionKeys.CanRequestRetestProductTest);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.AnalyticalTestRequestProducts, PermissionKeys.CanCompleteRetestProductTest);
        addPermission(PermissionModules.Warehouse, "Production Material Forecast", PermissionKeys.CanViewProductionScheduleMaterialForecast);

        // Opening-balance drafts and posting are separately permissioned.
        addPermission(PermissionModules.Settings, "Opening Balances", PermissionKeys.CanViewOpeningBalances);
        addPermission(PermissionModules.Settings, "Opening Balances", PermissionKeys.CanUploadOpeningBalances);
        addPermission(PermissionModules.Settings, "Opening Balances", PermissionKeys.CanCorrectOpeningBalances);
        addPermission(PermissionModules.Settings, "Opening Balances", PermissionKeys.CanApproveOpeningBalances);
        addPermission(PermissionModules.Settings, "Opening Balances", PermissionKeys.CanConsolidateRawMaterialTopUps);
        addPermission(PermissionModules.Settings, "Opening Balances", PermissionKeys.CanConsolidatePackagingMaterialTopUps);

        // Procurement
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseRequisition,
            PermissionKeys.CanViewPurchaseRequisitions
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseRequisition,
            PermissionKeys.CanSourcePurchaseRequisition
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.QuotationsRequest,
            PermissionKeys.CanViewForeignQuotation
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.QuotationsRequest,
            PermissionKeys.CanSendForeignQuotationRequest
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.QuotationsRequest,
            PermissionKeys.CanViewLocalQuotation
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.QuotationsRequest,
            PermissionKeys.CanSendLocalQuotationRequest
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.QuotationsResponses,
            PermissionKeys.CanViewForeignQuotationResponse
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.QuotationsResponses,
            PermissionKeys.CanSendForeignQuotationResponse
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.QuotationsResponses,
            PermissionKeys.CanViewLocalQuotationResponse
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.QuotationsResponses,
            PermissionKeys.CanSendLocalQuotationResponse
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PriceComparison,
            PermissionKeys.CanViewForeignVendorPricing
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PriceComparison,
            PermissionKeys.CanApplyChangesForForeignVendorPricingSelection
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PriceComparison,
            PermissionKeys.CanViewLocalVendorPricing
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PriceComparison,
            PermissionKeys.CanApplyChangesForLocalVendorPricingSelection
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ProformaRequest,
            PermissionKeys.CanViewForeignProformaRequest
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ProformaRequest,
            PermissionKeys.CanSendForeignProformaRequest
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ProformaRequest,
            PermissionKeys.CanViewLocalProformaRequest
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ProformaRequest,
            PermissionKeys.CanSendLocalProformaRequest
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ProformaResponses,
            PermissionKeys.CanViewForeignProformaInvoiceSubmissions
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ProformaResponses,
            PermissionKeys.CanSendForeignProformaInvoice
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ProformaResponses,
            PermissionKeys.CanViewLocalProformaInvoiceSubmissions
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ProformaResponses,
            PermissionKeys.CanSendLocalProformaInvoice
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CreatePurchaseOrdersPage,
            PermissionKeys.CanViewForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CreatePurchaseOrdersPage,
            PermissionKeys.CanViewApprovedForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CreatePurchaseOrdersPage,
            PermissionKeys.CanCreateForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CreatePurchaseOrdersPage,
            PermissionKeys.CanViewLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CreatePurchaseOrdersPage,
            PermissionKeys.CanViewApprovedLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CreatePurchaseOrdersPage,
            PermissionKeys.CanCreateLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CheckPurchaseOrderPage,
            PermissionKeys.CanViewForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CheckPurchaseOrderPage,
            PermissionKeys.CanViewApprovedForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CheckPurchaseOrderPage,
            PermissionKeys.CanCheckForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CheckPurchaseOrderPage,
            PermissionKeys.CanViewLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CheckPurchaseOrderPage,
            PermissionKeys.CanViewApprovedLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CheckPurchaseOrderPage,
            PermissionKeys.CanCheckLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ApprovePurchaseOrderPage,
            PermissionKeys.CanViewForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ApprovePurchaseOrderPage,
            PermissionKeys.CanViewApprovedForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ApprovePurchaseOrderPage,
            PermissionKeys.CanSendForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ApprovePurchaseOrderPage,
            PermissionKeys.CanSendApprovedForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ApprovePurchaseOrderPage,
            PermissionKeys.CanViewLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ApprovePurchaseOrderPage,
            PermissionKeys.CanViewApprovedLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ApprovePurchaseOrderPage,
            PermissionKeys.CanSendLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.ApprovePurchaseOrderPage,
            PermissionKeys.CanSendApprovedLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanViewForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanCreateForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanReviseForeignPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanDeleteForeignPurchaseOrderItem
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanReAssignForeignPurchaseOrderItem
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanChangeSupplySourceForeignPurchaseOrderItem
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanViewLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanViewApprovedLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanCreateLocalPurchaseOrder
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanReviseLocalPurchaseOrder
        );
        addPermission(PermissionModules.Procurement, PermissionSubmodules.PurchaseOrderListPage, PermissionKeys.CanCancelForeignPurchaseOrder);
        addPermission(PermissionModules.Procurement, PermissionSubmodules.PurchaseOrderListPage, PermissionKeys.CanCancelLocalPurchaseOrder);
        addPermission(PermissionModules.Procurement, PermissionSubmodules.PurchaseOrderListPage, PermissionKeys.CanDeleteForeignPurchaseOrder);
        addPermission(PermissionModules.Procurement, PermissionSubmodules.PurchaseOrderListPage, PermissionKeys.CanDeleteLocalPurchaseOrder);
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanDeleteLocalPurchaseOrderItem
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanReAssignLocalPurchaseOrderItem
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.PurchaseOrderListPage,
            PermissionKeys.CanChangeSupplySourceLocalPurchaseOrderItem
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.MaterialDistribution,
            PermissionKeys.CanViewMaterialDistribution
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.MaterialDistribution,
            PermissionKeys.CanDistributeMaterial
        );

        // Logistics
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentInvoice,
            PermissionKeys.CanCreateShipmentInvoice
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentInvoice,
            PermissionKeys.CanViewShipmentInvoice
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentInvoice,
            PermissionKeys.CanEditShipmentInvoice
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentInvoice,
            PermissionKeys.CanDeleteShipmentInvoice
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.Waybill,
            PermissionKeys.CanCreateWaybill
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.Waybill,
            PermissionKeys.CanViewWaybill
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.Waybill,
            PermissionKeys.CanChangeWaybillStatus
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.Waybill,
            PermissionKeys.CanEditWaybill
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.Waybill,
            PermissionKeys.CanDeleteWaybill
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanCreateShipmentDocument
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanViewShipmentDocument
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanChangeShipmentDocumentStatus
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanEditShipmentDocument
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanDeleteShipmentDocument
        );
        addPermission(PermissionModules.Logistics, PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanViewShipmentDiscrepancy);
        addPermission(PermissionModules.Logistics, PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanRecordShipmentDiscrepancy);
        addPermission(PermissionModules.Logistics, PermissionSubmodules.ShipmentInvoice,
            PermissionKeys.CanCreateShortageMakeUpInvoice);
        addPermission(PermissionModules.Logistics, PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanApproveShipmentDiscrepancy);
        addPermission(PermissionModules.Logistics, PermissionSubmodules.ShipmentDocument,
            PermissionKeys.CanRejectShipmentDiscrepancy);
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.BillingSheet,
            PermissionKeys.CanCreateBillingSheet
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.BillingSheet,
            PermissionKeys.CanViewBillingSheet
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.BillingSheet,
            PermissionKeys.CanEditBillingSheet
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.BillingSheet,
            PermissionKeys.CanDeleteBillingSheet
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.AvailableStock,
            PermissionKeys.CanViewRawMaterialStock
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.AvailableStock,
            PermissionKeys.CanViewPackingMaterialStock
        );
        // Finance. Grants are stored by key, so moving these keys here from Logistics and
        // Reports keeps every role's existing access.
        addPermission(
            PermissionModules.Finance,
            PermissionSubmodules.Payments,
            PermissionKeys.CanViewPayments
        );
        addPermission(
            PermissionModules.Finance,
            PermissionSubmodules.Payments,
            PermissionKeys.CanRecordPayment
        );
        addPermission(
            PermissionModules.Finance,
            PermissionSubmodules.Payments,
            PermissionKeys.CanApprovePayment
        );
        addPermission(
            PermissionModules.Finance,
            PermissionSubmodules.CashflowReports,
            PermissionKeys.CanViewCashflowReports
        );
        addPermission(
            PermissionModules.Finance,
            PermissionSubmodules.Costing,
            PermissionKeys.CanManageCosting
        );
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanViewCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanCreateCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanEditCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanDeleteCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanCorrectCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanReviseCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanSubmitCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanReviewCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanReturnCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanApproveCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanRejectCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanReturnCostingPriceListApproval);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanPrintCostingPriceList);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanViewLandedCosts);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanPostLandedCost);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanPostLandedCostTopUp);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanCancelLandedCost);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanViewMaterialBatchCosts);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanSetFreeZonesRate);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanViewMaterialCostSchedule);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanViewProductCostingSchedule);
        addPermission(PermissionModules.Finance, "Ledger Companies", PermissionKeys.CanViewFinanceCompanies);
        addPermission(PermissionModules.Finance, "Ledger Companies", PermissionKeys.CanCreateFinanceCompany);
        addPermission(PermissionModules.Finance, "Ledger Companies", PermissionKeys.CanEditFinanceCompanySettings);
        addPermission(PermissionModules.Finance, "Ledger Companies", PermissionKeys.CanAssignFinanceCompanyAccess);
        addPermission(PermissionModules.Finance, "Ledger Accounts", PermissionKeys.CanViewFinanceAccounts);
        addPermission(PermissionModules.Finance, "Ledger Accounts", PermissionKeys.CanCreateFinanceAccount);
        addPermission(PermissionModules.Finance, "Ledger Accounts", PermissionKeys.CanEditFinanceAccount);
        addPermission(PermissionModules.Finance, "Ledger Accounts", PermissionKeys.CanCloseFinanceAccount);
        addPermission(PermissionModules.Finance, "Ledger Accounts", PermissionKeys.CanEditFinanceAccountRoles);
        addPermission(PermissionModules.Finance, "Ledger Exchange Rates", PermissionKeys.CanViewFinanceRates);
        addPermission(PermissionModules.Finance, "Ledger Exchange Rates", PermissionKeys.CanCreateFinanceRate);
        addPermission(PermissionModules.Finance, "Ledger Exchange Rates", PermissionKeys.CanApproveFinanceRate);
        addPermission(PermissionModules.Finance, "Ledger Exchange Rates", PermissionKeys.CanRejectFinanceRate);
        addPermission(PermissionModules.Finance, "Ledger Entries", PermissionKeys.CanViewFinanceEntries);
        addPermission(PermissionModules.Finance, "Ledger Entries", PermissionKeys.CanCreateFinanceEntry);
        addPermission(PermissionModules.Finance, "Ledger Entries", PermissionKeys.CanApproveFinanceEntry);
        addPermission(PermissionModules.Finance, "Ledger Entries", PermissionKeys.CanRejectFinanceEntry);
        addPermission(PermissionModules.Finance, "Ledger Entries", PermissionKeys.CanReverseFinanceEntry);
        addPermission(PermissionModules.Finance, "Ledger Statements", PermissionKeys.CanViewFinanceStatements);
        addPermission(PermissionModules.Finance, "Ledger Statements", PermissionKeys.CanExportFinanceStatements);
        addPermission(PermissionModules.Finance, "Ledger Open Items", PermissionKeys.CanViewFinancePayableItems);
        addPermission(PermissionModules.Finance, "Ledger Open Items", PermissionKeys.CanViewFinanceReceivableItems);
        addPermission(PermissionModules.Finance, "Ledger Open Items", PermissionKeys.CanAllocateFinancePayment);
        addPermission(PermissionModules.Finance, "Ledger Open Items", PermissionKeys.CanReverseFinanceAllocation);
        addPermission(PermissionModules.Finance, "Ledger Customers and Suppliers", PermissionKeys.CanViewFinanceParties);
        addPermission(PermissionModules.Finance, "Ledger Customers and Suppliers", PermissionKeys.CanCreateFinanceParty);
        addPermission(PermissionModules.Finance, "Ledger Customers and Suppliers", PermissionKeys.CanEditFinanceParty);
        addPermission(PermissionModules.Finance, "Ledger Stock Value", PermissionKeys.CanViewFinanceStockValue);
        addPermission(PermissionModules.Finance, "Ledger Daily Work", PermissionKeys.CanViewFinanceDailyWork);
        addPermission(PermissionModules.Finance, "Ledger Daily Work", PermissionKeys.CanSwitchFinanceDailyWork);
        addPermission(PermissionModules.Finance, "Ledger Daily Work", PermissionKeys.CanRunFinanceDailyCheck);
        addPermission(PermissionModules.Finance, "Ledger Daily Work", PermissionKeys.CanRecordMissingFinanceFact);
        addPermission(PermissionModules.Finance, "Ledger Daily Work", PermissionKeys.CanSettleFinanceDailyFact);
        addPermission(PermissionModules.Finance, "Ledger Batch Hours", PermissionKeys.CanViewFinanceBatchHours);
        addPermission(PermissionModules.Finance, "Ledger Batch Hours", PermissionKeys.CanCreateFinanceBatchHours);
        addPermission(PermissionModules.Finance, "Ledger Batch Hours", PermissionKeys.CanApproveFinanceBatchHours);
        addPermission(PermissionModules.Finance, "Ledger Batch Hours", PermissionKeys.CanRejectFinanceBatchHours);
        addPermission(PermissionModules.Finance, "Ledger Trace", PermissionKeys.CanViewFinanceTrace);
        addPermission(PermissionModules.Finance, "Ledger Trace", PermissionKeys.CanViewFinanceRecallValue);
        addPermission(PermissionModules.Finance, "Ledger Trace", PermissionKeys.CanViewFinanceBatchProfit);
        addPermission(PermissionModules.Finance, "Ledger Production Rates", PermissionKeys.CanViewFinanceProductionRates);
        addPermission(PermissionModules.Finance, "Ledger Production Rates", PermissionKeys.CanCreateFinanceProductionRate);
        addPermission(PermissionModules.Finance, "Ledger Production Rates", PermissionKeys.CanApproveFinanceProductionRate);
        addPermission(PermissionModules.Finance, "Ledger Production Rates", PermissionKeys.CanRejectFinanceProductionRate);
        addPermission(PermissionModules.Finance, "Ledger Cost Centres", PermissionKeys.CanViewFinanceCostCentres);
        addPermission(PermissionModules.Finance, "Ledger Cost Centres", PermissionKeys.CanCreateFinanceCostCentre);
        addPermission(PermissionModules.Finance, "Ledger Cost Centres", PermissionKeys.CanEditFinanceCostCentre);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanViewFinanceBudgets);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanViewFinanceOwnBudget);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanCreateFinanceBudget);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanEditFinanceBudget);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanImportFinanceBudget);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanExportFinanceBudget);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanSubmitFinanceBudget);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanApproveFinanceBudget);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanRejectFinanceBudget);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanCreateFinanceBudgetTransfer);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanApproveFinanceBudgetTransfer);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanRejectFinanceBudgetTransfer);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanCreateFinanceForecast);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanEditFinanceForecast);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanSubmitFinanceForecast);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanApproveFinanceForecast);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanRejectFinanceForecast);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanEditFinanceBudgetRules);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanApproveFinanceBudgetRules);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanRejectFinanceBudgetRules);
        addPermission(PermissionModules.Finance, "Ledger Budgets", PermissionKeys.CanApproveFinanceOverBudget);
        addPermission(PermissionModules.Finance, "Ledger Settings", PermissionKeys.CanViewFinanceSettings);
        addPermission(PermissionModules.Finance, "Ledger Settings", PermissionKeys.CanChangeFinanceSettings);
        addPermission(PermissionModules.Finance, "Ledger Settings", PermissionKeys.CanApproveFinanceSettings);
        addPermission(PermissionModules.Finance, "Ledger Settings", PermissionKeys.CanRejectFinanceSettings);
        addPermission(PermissionModules.Finance, "Ledger Month Close", PermissionKeys.CanViewFinanceClose);
        addPermission(PermissionModules.Finance, "Ledger Month Close", PermissionKeys.CanSignFinanceCloseTask);
        addPermission(PermissionModules.Finance, "Ledger Month Close", PermissionKeys.CanPostFinanceRevaluation);
        addPermission(PermissionModules.Finance, "Ledger Month Close", PermissionKeys.CanCloseFinancePeriod);
        addPermission(PermissionModules.Finance, "Ledger Month Close", PermissionKeys.CanRequestFinancePeriodReopening);
        addPermission(PermissionModules.Finance, "Ledger Month Close", PermissionKeys.CanApproveFinancePeriodReopening);
        addPermission(PermissionModules.Finance, "Ledger Month Close", PermissionKeys.CanRejectFinancePeriodReopening);
        addPermission(PermissionModules.Finance, "Ledger Year End", PermissionKeys.CanOpenFinanceYear);
        addPermission(PermissionModules.Finance, "Ledger Year End", PermissionKeys.CanPrepareFinanceYearTransfer);
        addPermission(PermissionModules.Finance, "Ledger Tax Codes", PermissionKeys.CanViewFinanceTaxCodes);
        addPermission(PermissionModules.Finance, "Ledger Tax Codes", PermissionKeys.CanCreateFinanceTaxCode);
        addPermission(PermissionModules.Finance, "Ledger Tax Codes", PermissionKeys.CanApproveFinanceTaxCode);
        addPermission(PermissionModules.Finance, "Ledger Tax Codes", PermissionKeys.CanRejectFinanceTaxCode);
        addPermission(PermissionModules.Finance, "Ledger Tax Reports", PermissionKeys.CanViewFinanceTaxReports);
        addPermission(PermissionModules.Finance, "Ledger Tax Reports", PermissionKeys.CanCreateFinanceTaxDocument);
        addPermission(PermissionModules.Finance, "Ledger Tax Reports", PermissionKeys.CanEditFinanceTaxEvidence);
        addPermission(PermissionModules.Finance, "Ledger Tax Reports", PermissionKeys.CanIssueFinanceTaxCertificate);
        addPermission(PermissionModules.Finance, "Ledger Tax Parties", PermissionKeys.CanViewFinanceTaxParties);
        addPermission(PermissionModules.Finance, "Ledger Tax Parties", PermissionKeys.CanEditFinanceTaxParty);
        addPermission(PermissionModules.Finance, "Ledger Tax Returns", PermissionKeys.CanViewFinanceTaxReturns);
        addPermission(PermissionModules.Finance, "Ledger Tax Returns", PermissionKeys.CanCreateFinanceTaxReturn);
        addPermission(PermissionModules.Finance, "Ledger Tax Returns", PermissionKeys.CanApproveFinanceTaxReturn);
        addPermission(PermissionModules.Finance, "Ledger Tax Returns", PermissionKeys.CanRejectFinanceTaxReturn);
        addPermission(PermissionModules.Finance, "Ledger Tax Returns", PermissionKeys.CanRecordFinanceTaxFiling);
        addPermission(PermissionModules.Finance, "Ledger Tax Returns", PermissionKeys.CanCreateFinanceTaxPayment);
        addPermission(PermissionModules.Finance, "Ledger Income Tax", PermissionKeys.CanViewFinanceIncomeTax);
        addPermission(PermissionModules.Finance, "Ledger Income Tax", PermissionKeys.CanCreateFinanceIncomeTax);
        addPermission(PermissionModules.Finance, "Ledger Income Tax", PermissionKeys.CanApproveFinanceIncomeTax);
        addPermission(PermissionModules.Finance, "Ledger Income Tax", PermissionKeys.CanRejectFinanceIncomeTax);
        addPermission(PermissionModules.Finance, "Ledger Income Tax", PermissionKeys.CanEditFinanceTaxAccountLabels);
        addPermission(PermissionModules.Finance, "Ledger Bank Accounts", PermissionKeys.CanViewFinanceBankAccounts);
        addPermission(PermissionModules.Finance, "Ledger Bank Accounts", PermissionKeys.CanCreateFinanceBankAccount);
        addPermission(PermissionModules.Finance, "Ledger Bank Accounts", PermissionKeys.CanEditFinanceBankAccountLimits);
        addPermission(PermissionModules.Finance, "Ledger Bank Accounts", PermissionKeys.CanApproveFinanceBankAccount);
        addPermission(PermissionModules.Finance, "Ledger Bank Accounts", PermissionKeys.CanRejectFinanceBankAccount);
        addPermission(PermissionModules.Finance, "Ledger Bank Accounts", PermissionKeys.CanCloseFinanceBankAccount);
        addPermission(PermissionModules.Finance, "Ledger Bank Accounts", PermissionKeys.CanViewFinanceBankNumbers);
        addPermission(PermissionModules.Finance, "Ledger Supplier Bank Details", PermissionKeys.CanViewFinancePartyBankDetails);
        addPermission(PermissionModules.Finance, "Ledger Supplier Bank Details", PermissionKeys.CanCreateFinancePartyBankDetail);
        addPermission(PermissionModules.Finance, "Ledger Supplier Bank Details", PermissionKeys.CanApproveFinancePartyBankDetail);
        addPermission(PermissionModules.Finance, "Ledger Supplier Bank Details", PermissionKeys.CanRejectFinancePartyBankDetail);
        addPermission(PermissionModules.Finance, "Ledger Supplier Bank Details", PermissionKeys.CanEndFinancePartyBankDetail);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanViewFinancePaymentRuns);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanCreateFinancePaymentRun);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanApproveFinancePaymentRun);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanRejectFinancePaymentRun);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanExportFinancePaymentFile);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanSendFinancePayment);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanConfirmFinancePaymentPaid);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanRecordFinancePaymentFailure);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanRecordFinancePaymentReturn);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanViewFinancePaymentHolds);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanHoldFinancePayment);
        addPermission(PermissionModules.Finance, "Ledger Payments", PermissionKeys.CanReleaseFinancePaymentHold);
        addPermission(PermissionModules.Finance, "Ledger Receipts", PermissionKeys.CanViewFinanceReceipts);
        addPermission(PermissionModules.Finance, "Ledger Receipts", PermissionKeys.CanRecordFinanceReceipt);
        addPermission(PermissionModules.Finance, "Ledger Receipts", PermissionKeys.CanRecordFinanceReceiptReturn);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanViewFinanceBankReconciliation);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanImportFinanceBankStatement);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanMatchFinanceBankLine);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanUndoFinanceBankMatch);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanPostFinanceBankCharge);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanExplainFinanceBankLine);
        addPermission(PermissionModules.Finance, "Ledger Bank Transfers", PermissionKeys.CanViewFinanceBankTransfers);
        addPermission(PermissionModules.Finance, "Ledger Bank Transfers", PermissionKeys.CanRecordFinanceBankTransfer);
        addPermission(PermissionModules.Finance, "Ledger Payment Settings", PermissionKeys.CanViewFinancePaymentSettings);
        addPermission(PermissionModules.Finance, "Ledger Payment Settings", PermissionKeys.CanEditFinancePaymentSettings);
        addPermission(PermissionModules.Finance, "Ledger Payment Settings", PermissionKeys.CanApproveFinancePaymentSettings);
        addPermission(PermissionModules.Finance, "Ledger Payment Settings", PermissionKeys.CanRejectFinancePaymentSettings);
        addPermission(PermissionModules.Finance, "Ledger Payment Files", PermissionKeys.CanViewFinancePaymentFileSetups);
        addPermission(PermissionModules.Finance, "Ledger Payment Files", PermissionKeys.CanEditFinancePaymentFileSetup);
        addPermission(PermissionModules.Finance, "Ledger Payment Files", PermissionKeys.CanApproveFinancePaymentFileSetup);
        addPermission(PermissionModules.Finance, "Ledger Payment Files", PermissionKeys.CanRejectFinancePaymentFileSetup);
        addPermission(PermissionModules.Finance, "Ledger Receipts", PermissionKeys.CanViewWaitingFinanceReceipts);
        addPermission(PermissionModules.Finance, "Ledger Receipts", PermissionKeys.CanApproveFinanceReceipt);
        addPermission(PermissionModules.Finance, "Ledger Receipts", PermissionKeys.CanRejectFinanceReceipt);
        addPermission(PermissionModules.Finance, "Ledger Bank Transfers", PermissionKeys.CanViewWaitingFinanceBankTransfers);
        addPermission(PermissionModules.Finance, "Ledger Bank Transfers", PermissionKeys.CanApproveFinanceBankTransfer);
        addPermission(PermissionModules.Finance, "Ledger Bank Transfers", PermissionKeys.CanRejectFinanceBankTransfer);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanPrepareFinanceBankReconciliation);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanApproveFinanceBankReconciliation);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanRejectFinanceBankReconciliation);
        addPermission(PermissionModules.Finance, "Ledger Bank Reconciliation", PermissionKeys.CanReopenFinanceBankReconciliation);
        addPermission(PermissionModules.Finance, "Ledger Cash Position", PermissionKeys.CanViewFinanceCashPosition);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanViewFinanceAssets);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanCreateFinanceAsset);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanTakeOnFinanceAsset);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanEditFinanceAssetDetails);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanAddFinanceAssetCost);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanPutFinanceAssetInUse);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanChangeFinanceAssetLife);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanRevalueFinanceAsset);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanImpairFinanceAsset);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanRestoreFinanceAssetValue);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanDisposeFinanceAsset);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanMoveFinanceAsset);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanApproveFinanceAssetChange);
        addPermission(PermissionModules.Finance, "Ledger Assets", PermissionKeys.CanRejectFinanceAssetChange);
        addPermission(PermissionModules.Finance, "Ledger Asset Classes", PermissionKeys.CanViewFinanceAssetClasses);
        addPermission(PermissionModules.Finance, "Ledger Asset Classes", PermissionKeys.CanCreateFinanceAssetClass);
        addPermission(PermissionModules.Finance, "Ledger Asset Classes", PermissionKeys.CanEditFinanceAssetClass);
        addPermission(PermissionModules.Finance, "Ledger Asset Classes", PermissionKeys.CanChangeFinanceAssetClassRules);
        addPermission(PermissionModules.Finance, "Ledger Asset Classes", PermissionKeys.CanApproveFinanceAssetClassRules);
        addPermission(PermissionModules.Finance, "Ledger Asset Classes", PermissionKeys.CanRejectFinanceAssetClassRules);
        addPermission(PermissionModules.Finance, "Ledger Asset Reports", PermissionKeys.CanViewFinanceAssetReport);
        addPermission(PermissionModules.Finance, "Ledger Depreciation", PermissionKeys.CanViewFinanceDepreciation);
        addPermission(PermissionModules.Finance, "Ledger Depreciation", PermissionKeys.CanPrepareFinanceDepreciation);
        addPermission(PermissionModules.Finance, "Ledger Depreciation", PermissionKeys.CanApproveFinanceDepreciation);
        addPermission(PermissionModules.Finance, "Ledger Depreciation", PermissionKeys.CanRejectFinanceDepreciation);
        addPermission(PermissionModules.Finance, "Ledger Asset Tax Book", PermissionKeys.CanViewFinanceAssetTaxBook);
        addPermission(PermissionModules.Finance, "Ledger Asset Tax Book", PermissionKeys.CanAddFinanceAssetTaxOpening);
        addPermission(PermissionModules.Finance, "Ledger Asset Tax Book", PermissionKeys.CanRemoveFinanceAssetTaxOpening);
        addPermission(PermissionModules.Finance, "Ledger Asset Tax Book", PermissionKeys.CanPrepareFinanceAssetTaxYear);
        addPermission(PermissionModules.Finance, "Ledger Asset Tax Book", PermissionKeys.CanApproveFinanceAssetTaxYear);
        addPermission(PermissionModules.Finance, "Ledger Asset Tax Book", PermissionKeys.CanRejectFinanceAssetTaxYear);
        addPermission(PermissionModules.Finance, "Ledger Asset Counts", PermissionKeys.CanViewFinanceAssetCounts);
        addPermission(PermissionModules.Finance, "Ledger Asset Counts", PermissionKeys.CanStartFinanceAssetCount);
        addPermission(PermissionModules.Finance, "Ledger Asset Counts", PermissionKeys.CanCountFinanceAssets);
        addPermission(PermissionModules.Finance, "Ledger Asset Counts", PermissionKeys.CanApproveFinanceAssetCount);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanViewFinanceLeases);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanCreateFinanceLease);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanApproveFinanceLease);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanRejectFinanceLease);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanRecordFinanceLeasePayment);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanChangeFinanceLease);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanEndFinanceLease);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanViewFinanceLeaseRules);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanChangeFinanceLeaseRules);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanApproveFinanceLeaseRules);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanRejectFinanceLeaseRules);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanApproveFinanceLeaseChange);
        addPermission(PermissionModules.Finance, "Ledger Leases", PermissionKeys.CanRejectFinanceLeaseChange);
        addPermission(PermissionModules.Finance, "Ledger Lease Interest", PermissionKeys.CanViewFinanceLeaseInterest);
        addPermission(PermissionModules.Finance, "Ledger Lease Interest", PermissionKeys.CanPrepareFinanceLeaseInterest);
        addPermission(PermissionModules.Finance, "Ledger Lease Interest", PermissionKeys.CanApproveFinanceLeaseInterest);
        addPermission(PermissionModules.Finance, "Ledger Lease Interest", PermissionKeys.CanRejectFinanceLeaseInterest);
        addPermission(PermissionModules.Finance, "Ledger Lease Reports", PermissionKeys.CanViewFinanceLeaseReport);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanViewFinancePayroll);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanImportFinancePayrollRun);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanUploadFinancePayrollSheet);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanApproveFinancePayroll);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanRejectFinancePayroll);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanViewFinancePayrollDebts);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanViewFinancePayrollMapping);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanEditFinancePayrollMapping);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanEditFinancePayrollPrivacy);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanApproveFinancePayrollPrivacy);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanRejectFinancePayrollPrivacy);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanViewFinanceStaffProvisions);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanCreateFinanceStaffProvision);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanApproveFinanceStaffProvision);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanRejectFinanceStaffProvision);
        addPermission(PermissionModules.Finance, "Ledger Payroll", PermissionKeys.CanViewFinanceLabourCost);
        addPermission(PermissionModules.Finance, "Ledger Bank Facilities", PermissionKeys.CanViewFinanceFacilities);
        addPermission(PermissionModules.Finance, "Ledger Bank Facilities", PermissionKeys.CanCreateFinanceFacility);
        addPermission(PermissionModules.Finance, "Ledger Bank Facilities", PermissionKeys.CanEditFinanceFacilityLimit);
        addPermission(PermissionModules.Finance, "Ledger Bank Facilities", PermissionKeys.CanApproveFinanceFacilityLimit);
        addPermission(PermissionModules.Finance, "Ledger Bank Facilities", PermissionKeys.CanRejectFinanceFacilityLimit);
        addPermission(PermissionModules.Finance, "Ledger Bank Facilities", PermissionKeys.CanCloseFinanceFacility);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanViewFinanceLoans);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanCreateFinanceLoan);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanApproveFinanceLoan);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanRejectFinanceLoan);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanEditFinanceLoanTerms);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanApproveFinanceLoanTerms);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanRejectFinanceLoanTerms);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanCloseFinanceLoan);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanRecordFinanceLoanDrawing);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanCreateFinanceLoanRepayment);
        addPermission(PermissionModules.Finance, "Ledger Loans", PermissionKeys.CanPostFinanceLoanInterest);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanViewFinanceTradeCredits);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanCreateFinanceTradeCredit);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanApproveFinanceTradeCredit);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanRejectFinanceTradeCredit);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanEditFinanceTradeCreditTerms);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanApproveFinanceTradeCreditTerms);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanRejectFinanceTradeCreditTerms);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanCloseFinanceTradeCredit);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanRecordFinanceTradeCreditBankStep);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanReceiveFinanceTradeDocuments);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanAcceptFinanceTradeDocuments);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanAcceptFinanceTradeDocumentDifferences);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanRefuseFinanceTradeDocuments);
        addPermission(PermissionModules.Finance, "Ledger Trade Credit", PermissionKeys.CanCreateFinanceTradeDocumentPayment);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanViewFinanceGuarantees);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanCreateFinanceGuarantee);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanApproveFinanceGuarantee);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanRejectFinanceGuarantee);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanEditFinanceGuaranteeTerms);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanApproveFinanceGuaranteeTerms);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanRejectFinanceGuaranteeTerms);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanCloseFinanceGuarantee);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanRecordFinanceGuaranteeBankStep);
        addPermission(PermissionModules.Finance, "Ledger Guarantees", PermissionKeys.CanCreateFinanceGuaranteeCall);
        addPermission(PermissionModules.Finance, "Ledger Funding Payments", PermissionKeys.CanCreateFinanceBankFee);
        addPermission(PermissionModules.Finance, "Ledger Funding Payments", PermissionKeys.CanCreateFinanceMarginPayment);
        addPermission(PermissionModules.Finance, "Ledger Funding Payments", PermissionKeys.CanRecordFinanceMarginReturn);
        addPermission(PermissionModules.Finance, "Ledger Funding Payments", PermissionKeys.CanViewFinanceFundingPayments);
        addPermission(PermissionModules.Finance, "Ledger Funding Payments", PermissionKeys.CanApproveFinanceFundingPayment);
        addPermission(PermissionModules.Finance, "Ledger Funding Payments", PermissionKeys.CanRejectFinanceFundingPayment);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanViewFinanceFundingDue);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanViewFinanceFundingProof);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanViewFinanceCovenants);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanCreateFinanceCovenant);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanConfirmFinanceCovenantTest);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanEndFinanceCovenant);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanViewFinanceFundingSettings);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanEditFinanceFundingSettings);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanApproveFinanceFundingSettings);
        addPermission(PermissionModules.Finance, "Ledger Funding Control", PermissionKeys.CanRejectFinanceFundingSettings);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanViewFinanceRebates);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanCreateFinanceRebateAgreement);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanApproveFinanceRebateAgreement);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanRejectFinanceRebateAgreement);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanEndFinanceRebateAgreement);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanCreateFinanceRebateAccrual);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanApproveFinanceRebateAccrual);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanRejectFinanceRebateAccrual);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanCreateFinanceRebateClaim);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanCreateFinanceRebateCredit);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanCreateFinanceRebateDifference);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanApproveFinanceRebateDifference);
        addPermission(PermissionModules.Finance, "Ledger Supplier Rebates", PermissionKeys.CanRejectFinanceRebateDifference);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanViewFinanceCredit);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanCreateFinanceCreditLimit);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanApproveFinanceCreditLimit);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanRejectFinanceCreditLimit);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanViewFinanceCreditRule);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanEditFinanceCreditRule);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanApproveFinanceCreditRule);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanRejectFinanceCreditRule);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanCreateFinanceCreditRelease);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanApproveFinanceCreditRelease);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanRejectFinanceCreditRelease);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanEndFinanceCreditRelease);
        addPermission(PermissionModules.Finance, "Ledger Credit Limits", PermissionKeys.CanViewFinanceDeliveryCredit);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanViewFinanceCollections);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanCreateFinanceCollectionNote);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanCreateFinancePromise);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanCancelFinancePromise);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanEditFinanceReminderLevels);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanCreateFinanceReminder);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanConfirmFinanceReminder);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanCancelFinanceReminder);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanViewFinanceCustomerStatement);
        addPermission(PermissionModules.Finance, "Ledger Collections", PermissionKeys.CanExportFinanceCustomerStatement);
        addPermission(PermissionModules.Finance, "Ledger Disputes", PermissionKeys.CanViewFinanceDisputes);
        addPermission(PermissionModules.Finance, "Ledger Disputes", PermissionKeys.CanCreateFinanceDispute);
        addPermission(PermissionModules.Finance, "Ledger Disputes", PermissionKeys.CanAssignFinanceDispute);
        addPermission(PermissionModules.Finance, "Ledger Disputes", PermissionKeys.CanSettleFinanceDispute);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanViewFinanceExpectedLosses);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanEditFinanceLossRates);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanApproveFinanceLossRates);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanRejectFinanceLossRates);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanCreateFinanceExpectedLoss);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanApproveFinanceExpectedLoss);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanRejectFinanceExpectedLoss);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanViewFinanceWriteOffs);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanCreateFinanceWriteOff);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanApproveFinanceWriteOff);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanRejectFinanceWriteOff);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanCreateFinanceWriteOffRecovery);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanApproveFinanceWriteOffRecovery);
        addPermission(PermissionModules.Finance, "Ledger Customer Losses", PermissionKeys.CanRejectFinanceWriteOffRecovery);
        addPermission(PermissionModules.Finance, "Ledger Companies", PermissionKeys.CanLoadFinanceSampleData);
        addPermission(PermissionModules.Finance, "Ledger Companies", PermissionKeys.CanResetFinancePracticeCompany);
        addPermission(PermissionModules.Finance, "Ledger Posting Rules", PermissionKeys.CanViewFinancePostingRules);
        addPermission(PermissionModules.Finance, "Ledger Posting Rules", PermissionKeys.CanCreateFinancePostingRule);
        addPermission(PermissionModules.Finance, "Ledger Posting Rules", PermissionKeys.CanApproveFinancePostingRule);
        addPermission(PermissionModules.Finance, "Ledger Posting Rules", PermissionKeys.CanRejectFinancePostingRule);
        addPermission(PermissionModules.Finance, "Ledger Facts", PermissionKeys.CanViewFinanceWaitingEvents);
        addPermission(PermissionModules.Finance, "Ledger Facts", PermissionKeys.CanRetryFinanceWaitingEvent);
        addPermission(PermissionModules.Finance, "Ledger Facts", PermissionKeys.CanDismissFinanceWaitingEvent);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanViewOwnFinanceExpenses);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanViewFinanceExpenseClaims);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanCreateFinanceExpenseClaim);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanEditFinanceExpenseClaim);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanSubmitFinanceExpenseClaim);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanEnterFinanceExpensesForOthers);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanWithdrawFinanceExpenseDocument);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanApproveFinanceExpenseClaim);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanRejectFinanceExpenseClaim);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanApproveFinanceExpenseException);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanUploadFinanceExpenseReceipt);
        addPermission(PermissionModules.Finance, "Ledger Expense Claims", PermissionKeys.CanViewFinanceExpenseReceipt);
        addPermission(PermissionModules.Finance, "Ledger Staff Advances", PermissionKeys.CanViewFinanceStaffAdvances);
        addPermission(PermissionModules.Finance, "Ledger Staff Advances", PermissionKeys.CanCreateFinanceStaffAdvance);
        addPermission(PermissionModules.Finance, "Ledger Staff Advances", PermissionKeys.CanApproveFinanceStaffAdvance);
        addPermission(PermissionModules.Finance, "Ledger Staff Advances", PermissionKeys.CanRejectFinanceStaffAdvance);
        addPermission(PermissionModules.Finance, "Ledger Staff Advances", PermissionKeys.CanPayFinanceStaffAdvance);
        addPermission(PermissionModules.Finance, "Ledger Staff Advances", PermissionKeys.CanCreateFinanceAdvanceReturn);
        addPermission(PermissionModules.Finance, "Ledger Staff Advances", PermissionKeys.CanApproveFinanceAdvanceReturn);
        addPermission(PermissionModules.Finance, "Ledger Staff Advances", PermissionKeys.CanRejectFinanceAdvanceReturn);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanViewFinancePettyCash);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanCreateFinancePettyCashBox);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanEditFinancePettyCashBox);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanCreateFinancePettyCashVoucher);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanApproveFinancePettyCashVoucher);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanRejectFinancePettyCashVoucher);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanCreateFinancePettyCashTransfer);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanApproveFinancePettyCashTransfer);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanRejectFinancePettyCashTransfer);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanCreateFinancePettyCashCount);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanApproveFinancePettyCashCount);
        addPermission(PermissionModules.Finance, "Ledger Petty Cash", PermissionKeys.CanRejectFinancePettyCashCount);
        addPermission(PermissionModules.Finance, "Ledger Service Bills", PermissionKeys.CanViewFinanceServiceBills);
        addPermission(PermissionModules.Finance, "Ledger Service Bills", PermissionKeys.CanCreateFinanceServiceBill);
        addPermission(PermissionModules.Finance, "Ledger Service Bills", PermissionKeys.CanApproveFinanceServiceBill);
        addPermission(PermissionModules.Finance, "Ledger Service Bills", PermissionKeys.CanRejectFinanceServiceBill);
        addPermission(PermissionModules.Finance, "Ledger Prepaid Costs", PermissionKeys.CanViewFinancePrepaidCosts);
        addPermission(PermissionModules.Finance, "Ledger Prepaid Costs", PermissionKeys.CanCreateFinancePrepaidEnd);
        addPermission(PermissionModules.Finance, "Ledger Prepaid Costs", PermissionKeys.CanApproveFinancePrepaidEnd);
        addPermission(PermissionModules.Finance, "Ledger Prepaid Costs", PermissionKeys.CanRejectFinancePrepaidEnd);
        addPermission(PermissionModules.Finance, "Ledger Projects", PermissionKeys.CanViewFinanceProjects);
        addPermission(PermissionModules.Finance, "Ledger Projects", PermissionKeys.CanCreateFinanceProject);
        addPermission(PermissionModules.Finance, "Ledger Projects", PermissionKeys.CanEditFinanceProject);
        addPermission(PermissionModules.Finance, "Ledger Projects", PermissionKeys.CanCreateFinanceProjectTreatment);
        addPermission(PermissionModules.Finance, "Ledger Projects", PermissionKeys.CanApproveFinanceProjectTreatment);
        addPermission(PermissionModules.Finance, "Ledger Projects", PermissionKeys.CanRejectFinanceProjectTreatment);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanViewFinanceExpenseSetup);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanCreateFinanceExpenseCategory);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanEditFinanceExpenseCategory);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanEditFinanceExpenseSettings);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanApproveFinanceExpenseSettings);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanRejectFinanceExpenseSettings);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanCreateFinanceTravelAllowance);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanApproveFinanceTravelAllowance);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanRejectFinanceTravelAllowance);
        addPermission(PermissionModules.Finance, "Ledger Expense Setup", PermissionKeys.CanViewFinanceExpenseBalances);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanViewFinanceGroups);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanCreateFinanceGroup);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanEditFinanceGroupSettings);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanAssignFinanceGroupAccess);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanAddFinanceGroupCompany);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanDeleteFinancePracticeGroup);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanCreateFinanceGroupOwnership);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanApproveFinanceGroupOwnership);
        addPermission(PermissionModules.Finance, "Ledger Groups", PermissionKeys.CanRejectFinanceGroupOwnership);
        addPermission(PermissionModules.Finance, "Ledger Group Rates", PermissionKeys.CanViewFinanceGroupRates);
        addPermission(PermissionModules.Finance, "Ledger Group Rates", PermissionKeys.CanCreateFinanceGroupRate);
        addPermission(PermissionModules.Finance, "Ledger Group Rates", PermissionKeys.CanApproveFinanceGroupRate);
        addPermission(PermissionModules.Finance, "Ledger Group Rates", PermissionKeys.CanRejectFinanceGroupRate);
        addPermission(PermissionModules.Finance, "Ledger Group Rates", PermissionKeys.CanDecideFinanceGroupInflation);
        addPermission(PermissionModules.Finance, "Ledger Group Accounts", PermissionKeys.CanViewFinanceGroupAccounts);
        addPermission(PermissionModules.Finance, "Ledger Group Accounts", PermissionKeys.CanCreateFinanceGroupAccount);
        addPermission(PermissionModules.Finance, "Ledger Group Accounts", PermissionKeys.CanEditFinanceGroupAccount);
        addPermission(PermissionModules.Finance, "Ledger Group Accounts", PermissionKeys.CanEditFinanceGroupAccountMatches);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanViewFinanceGroupDealings);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanCreateFinanceGroupDealing);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanApproveFinanceGroupDealing);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanAcceptFinanceGroupDealing);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanDisputeFinanceGroupDealing);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanWithdrawFinanceGroupDealing);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanRequestFinanceGroupDealingCancellation);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanAcceptFinanceGroupDealingCancellation);
        addPermission(PermissionModules.Finance, "Ledger Group Dealings", PermissionKeys.CanViewFinanceGroupBalances);
        addPermission(PermissionModules.Finance, "Ledger Group Goods", PermissionKeys.CanViewFinanceGroupGoods);
        addPermission(PermissionModules.Finance, "Ledger Group Goods", PermissionKeys.CanLinkFinanceGroupGoods);
        addPermission(PermissionModules.Finance, "Ledger Group Goods", PermissionKeys.CanUndoFinanceGroupGoodsLink);
        addPermission(PermissionModules.Finance, "Ledger Group Entries", PermissionKeys.CanViewFinanceGroupEntries);
        addPermission(PermissionModules.Finance, "Ledger Group Entries", PermissionKeys.CanCreateFinanceGroupEntry);
        addPermission(PermissionModules.Finance, "Ledger Group Entries", PermissionKeys.CanApproveFinanceGroupEntry);
        addPermission(PermissionModules.Finance, "Ledger Group Entries", PermissionKeys.CanRejectFinanceGroupEntry);
        addPermission(PermissionModules.Finance, "Ledger Group Statements", PermissionKeys.CanViewFinanceGroupStatements);
        addPermission(PermissionModules.Finance, "Ledger Group Statements", PermissionKeys.CanPrepareFinanceGroupReport);
        addPermission(PermissionModules.Finance, "Ledger Group Statements", PermissionKeys.CanPublishFinanceGroupReport);
        addPermission(PermissionModules.Finance, "Ledger Group Statements", PermissionKeys.CanRejectFinanceGroupReport);
        addPermission(PermissionModules.Finance, "Ledger Group Statements", PermissionKeys.CanExportFinanceGroupStatements);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanViewCreditNotes);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanCreateCreditNote);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanApproveCreditNote);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanRejectCreditNote);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanCancelCreditNote);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanViewCommercialTransactions);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanCreateCommercialTransaction);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanCancelCommercialTransaction);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanApproveCommercialTransaction);
        addPermission(PermissionModules.Finance, PermissionSubmodules.Costing, PermissionKeys.CanRejectCommercialTransaction);

        // Warehouse
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ReceivingArea,
            PermissionKeys.CanViewRawMaterialsItems
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ReceivingArea,
            PermissionKeys.CanViewRawMaterialsReceivedList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ReceivingArea,
            PermissionKeys.CanCreatePreSamplingChecklist
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ReceivingArea,
            PermissionKeys.CanCreateChecklistForRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ReceivingArea,
            PermissionKeys.CanCreateGrnForRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ReceivingArea,
            PermissionKeys.CanViewPackagingMaterialsItems
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ReceivingArea,
            PermissionKeys.CanCreateChecklistForPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ReceivingArea,
            PermissionKeys.CanCreateGrnForPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.QuarantineAreaGrn,
            PermissionKeys.CanViewRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.QuarantineAreaGrn,
            PermissionKeys.CanViewQuarantineRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.QuarantineAreaGrn,
            PermissionKeys.CanDistributeRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.QuarantineAreaGrn,
            PermissionKeys.CanViewDistributedRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.QuarantineAreaGrn,
            PermissionKeys.CanViewPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.QuarantineAreaGrn,
            PermissionKeys.CanViewDistributedPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.QuarantineAreaGrn,
            PermissionKeys.CanViewQuarantinePackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.QuarantineAreaGrn,
            PermissionKeys.CanDistributePackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.DistributedArea,
            PermissionKeys.CanViewRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.DistributedArea,
            PermissionKeys.CanAssignRawMaterialsStockToShelves
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.DistributedArea,
            PermissionKeys.CanViewPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.DistributedArea,
            PermissionKeys.CanAssignPackagingMaterialsStockToShelves
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ApprovedMaterials,
            PermissionKeys.CanViewApprovedRawMaterials
        );
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.ApprovedMaterials, PermissionKeys.CanRepairUnstartRawMaterialReservations);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.ApprovedMaterials, PermissionKeys.CanRepairUnstartPackagingMaterialReservations);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.ApprovedMaterials, PermissionKeys.CanViewMaterialBinCard);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.ApprovedMaterials, PermissionKeys.CanViewRawMaterialStockTrace);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.ApprovedMaterials, PermissionKeys.CanViewPackagingMaterialStockTrace);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.ApprovedMaterials, PermissionKeys.CanPrintRawMaterialStockTrace);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.ApprovedMaterials, PermissionKeys.CanPrintPackagingMaterialStockTrace);
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ApprovedMaterials,
            PermissionKeys.CanViewApprovedPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.LinkedMaterials,
            PermissionKeys.CanViewLinkedRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.LinkedMaterials,
            PermissionKeys.CanEditLinkedRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.LinkedMaterials,
            PermissionKeys.CanUnlinkRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.LinkedMaterials,
            PermissionKeys.CanViewLinkedPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.LinkedMaterials,
            PermissionKeys.CanUnlinkPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.UnlinkedMaterials,
            PermissionKeys.CanViewUnlinkedRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.UnlinkedMaterials,
            PermissionKeys.CanLinkRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.UnlinkedMaterials,
            PermissionKeys.CanViewUnlinkedPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.UnlinkedMaterials,
            PermissionKeys.CanLinkPackagingMaterials
        );
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.LinkedMaterials, PermissionKeys.CanEditRawMaterialDensity);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.LinkedMaterials, PermissionKeys.CanEditPackagingMaterialDensity);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.LinkedMaterials, PermissionKeys.CanChangeRawMaterialCountingUnit);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.LinkedMaterials, PermissionKeys.CanChangePackagingMaterialCountingUnit);
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanViewRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanCreateNewRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanEditRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanDeleteRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanViewPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanViewPackagingMaterialsReceivedList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanCreateNewPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanEditPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.Materials,
            PermissionKeys.CanDeletePackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.RejectedMaterials,
            PermissionKeys.CanViewRejectedRawMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.RejectedMaterials,
            PermissionKeys.CanViewRejectedPackagingMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanViewRawMaterialRequisitions
        );
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.IssueStockRequisitions, PermissionKeys.CanRepairUnstartRawMaterialRequisitions);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.IssueStockRequisitions, PermissionKeys.CanRepairUnstartPackagingMaterialRequisitions);
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanIssueRawMaterialRequisitions
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanSwapRawMaterialRequisitions
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanChooseRawMaterialRequisitionSubstitute
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanChoosePackagingMaterialRequisitionSubstitute
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanViewPackagingMaterialRequisitions
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanIssuePackagingMaterialRequisitions
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanAdjustPackagingMaterialIssueQuantity
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanSwapPackagingMaterialRequisitions
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ExtraPackagingRequisitions,
            PermissionKeys.CanIssuePackagingMaterialRequisitions
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialReturnNote,
            PermissionKeys.CanViewMaterialsReturnNote
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialReturnNote,
            PermissionKeys.CanCompleteMaterialReturnNote
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialReturnNote,
            PermissionKeys.CanAssignPackagingMaterialsStockToShelves
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ExpiredMaterials,
            PermissionKeys.CanViewExpiredMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ExpiredMaterials,
            PermissionKeys.CanViewAboutToExpireMaterials
        );
        addPermission(
            PermissionModules.Warehouse,
            "Upcoming Batch Issues",
            PermissionKeys.CanViewUpcomingBatchIssues
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.ExpiredMaterials,
            PermissionKeys.CanViewExpiryAcrossDepartments
        );
        foreach (var key in new[]
        {
            PermissionKeys.CanViewRawMaterialDisposal,
            PermissionKeys.CanViewPackagingMaterialDisposal,
            PermissionKeys.CanRequestRawMaterialDisposal,
            PermissionKeys.CanRequestPackagingMaterialDisposal,
            PermissionKeys.CanApproveRawMaterialDisposal,
            PermissionKeys.CanApprovePackagingMaterialDisposal,
            PermissionKeys.CanRejectRawMaterialDisposal,
            PermissionKeys.CanRejectPackagingMaterialDisposal,
            PermissionKeys.CanCompleteRawMaterialDisposal,
            PermissionKeys.CanCompletePackagingMaterialDisposal,
        })
            addPermission(PermissionModules.Warehouse, "Expired Material Disposal", key);
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialLocation,
            PermissionKeys.CanViewRawMaterialLocationChartList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialLocation,
            PermissionKeys.CanReassignRawMaterialStock
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialLocation,
            PermissionKeys.CanViewRawMaterialLocationList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialLocation,
            PermissionKeys.CanViewPackagingMaterialLocationChartList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialLocation,
            PermissionKeys.CanReassignPackagingMaterialStock
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.MaterialLocation,
            PermissionKeys.CanViewPackagingMaterialLocationList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockAdjustment,
            PermissionKeys.CanViewMaterialStockAdjustment
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockAdjustment,
            PermissionKeys.CanCreateMaterialStockAdjustment
        );
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.StockAdjustment,
            PermissionKeys.CanViewStockDiscrepancy);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.StockAdjustment,
            PermissionKeys.CanRecordStockDiscrepancy);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.StockAdjustment,
            PermissionKeys.CanApproveStockDiscrepancy);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.StockAdjustment,
            PermissionKeys.CanRejectStockDiscrepancy);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.StockAdjustment,
            PermissionKeys.CanReconcileStockDiscrepancy);
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockTransferIssues,
            PermissionKeys.CanViewRawMaterialTransferList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockTransferIssues,
            PermissionKeys.CanIssueRawMaterialStockTransfers
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockTransferIssues,
            PermissionKeys.CanViewPackagingMaterialTransferList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockTransferIssues,
            PermissionKeys.CanIssuePackagingMaterialStockTransfers
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockTransferredAllocated,
            PermissionKeys.CanViewRawMaterialTransferList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockTransferredAllocated,
            PermissionKeys.CanAssignRawMaterialStockTransfers
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockTransferredAllocated,
            PermissionKeys.CanViewPackagingMaterialTransferList
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.StockTransferredAllocated,
            PermissionKeys.CanAssignPackagingMaterialStockTransfers
        );

        // Production
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Requisitions,
            PermissionKeys.CanViewRawMaterialRequisitionsForProduction
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Requisitions,
            PermissionKeys.CanViewPackagingMaterialRequisitionsForProduction
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Requisitions,
            PermissionKeys.CanCreateInternalStockTransfer
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.CreatePurchaseRequisitions,
            PermissionKeys.CanViewRawMaterialRequisitionsForCreation
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.CreatePurchaseRequisitions,
            PermissionKeys.CanCreateRawMaterialRequisitions
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.CreatePurchaseRequisitions,
            PermissionKeys.CanViewPackageMaterialRequisitionsForCreation
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.CreatePurchaseRequisitions,
            PermissionKeys.CanCreatePackageMaterialRequisitions
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewPlannedProducts
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanRequestExtraPacking
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreateFgtn
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanRecordFinalPacking
        );
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanRecordRawMaterialReconciliation);
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanConfirmRawMaterialReconciliation);
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanSendBackRawMaterialReconciliation);
        addPermission(PermissionModules.Production, "Packing deviations", PermissionKeys.CanViewPackingDeviationStatus);
        addPermission(PermissionModules.QualityAssurance, "Packing deviations", PermissionKeys.CanViewQaPackingDeviations);
        addPermission(PermissionModules.QualityAssurance, "Packing deviations", PermissionKeys.CanApproveQaPackingDeviation);
        addPermission(PermissionModules.QualityAssurance, "Packing deviations", PermissionKeys.CanRejectQaPackingDeviation);
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanReturnProductionMaterials
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanUpdateProductionStep
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreateNewProductionPlan
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditProductionPlan
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.Products,
            PermissionKeys.CanRepairProcedure
        );
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanRepairIssuedBom);
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanRepairIssuedPackaging);
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanUnstartProduction);
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanRepairStockReservations);
        addPermission(PermissionModules.Production, PermissionSubmodules.WhitePlacebo, PermissionKeys.CanViewWhitePlacebo);
        addPermission(PermissionModules.Production, PermissionSubmodules.WhitePlacebo, PermissionKeys.CanEditWhitePlaceboRecipe);
        addPermission(PermissionModules.Production, PermissionSubmodules.WhitePlacebo, PermissionKeys.CanRequestWhitePlaceboIngredients);
        addPermission(PermissionModules.Production, PermissionSubmodules.WhitePlacebo, PermissionKeys.CanRecordWhitePlaceboOutput);
        addPermission(PermissionModules.Warehouse, PermissionSubmodules.IssueStockRequisitions, PermissionKeys.CanIssueWhitePlaceboIngredients);
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanRepairBom);
        addPermission(PermissionModules.Production, PermissionSubmodules.Products, PermissionKeys.CanRepairPackaging);
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.ProductSchedule,
            PermissionKeys.CanViewProductSchedules
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.ProductSchedule,
            PermissionKeys.CanCreateProductSchedule
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.ProductSchedule,
            PermissionKeys.CanEditProductSchedule
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.ProductSchedule,
            PermissionKeys.CanAddProductsToProductSchedule
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.ProductSchedule,
            PermissionKeys.CanRemoveProductsFromProductSchedule
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.ProductSchedule,
            PermissionKeys.CanStartProduction
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.ProductSchedule,
            PermissionKeys.CanDeleteProductSchedule
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.StockTransferRequests,
            PermissionKeys.CanViewIncomingStockTransferRequests
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.StockTransferRequests,
            PermissionKeys.CanApproveIncomingStockTransferRequest
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.StockTransferRequests,
            PermissionKeys.CanRejectIncomingStockTransferRequest
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.StockTransferRequests,
            PermissionKeys.CanViewOutgoingStockTransferRequests
        );

        // Quality Control
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanViewRawMaterialGoodsReceiptNotes
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanTakeRawMaterialSample
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanAssignRawMaterialTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.Testing,
            PermissionKeys.CanStartRawMaterialTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanCheckRawMaterialTestResult
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanCreateUniformityOfWeight
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanEditUniformityOfWeight
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanDeleteUniformityOfWeight
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanSubmitUniformityOfWeight
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanReassignRawMaterialTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanViewPackagingMaterialGoodsReceiptNotes
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanTakePackagingMaterialSample
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanAssignPackagingMaterialTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.Testing,
            PermissionKeys.CanStartPackagingMaterialTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanCheckPackagingMaterialTestResult
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.GoodsReceiptNote,
            PermissionKeys.CanReassignPackagingMaterialTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanViewProductAnalyticalTestRequests
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanViewProductAnalyticalTestRequestsForAnalysing
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanAcknowledgeSampleTaken
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanAssignProductTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanEditAnalyticalTestRequest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanChangeAnalyticalTestRequestStatus
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanDeleteAnalyticalTestRequest
        );
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.AnalyticalTestRequestProducts, PermissionKeys.CanReturnProductTestForCorrection);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.AnalyticalTestRequestProducts, PermissionKeys.CanViewProductTestCorrectionHistory);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.GoodsReceiptNote, PermissionKeys.CanReturnRawMaterialTestForCorrection);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.GoodsReceiptNote, PermissionKeys.CanViewRawMaterialTestCorrectionHistory);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.GoodsReceiptNote, PermissionKeys.CanReturnPackagingMaterialTestForCorrection);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.GoodsReceiptNote, PermissionKeys.CanViewPackagingMaterialTestCorrectionHistory);
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanReassignProductTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.Testing,
            PermissionKeys.CanStartProductTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanCheckProductTest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanPrintProductAnalyticalTestRequest
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.AnalyticalTestRequestProducts,
            PermissionKeys.CanPrintProductCertificateOfAnalysis
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialStp,
            PermissionKeys.CanViewRawMaterialStps
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialStp,
            PermissionKeys.CanCreateRawMaterialStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialStp,
            PermissionKeys.CanEditRawMaterialStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialStp,
            PermissionKeys.CanDeleteRawMaterialStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialStp,
            PermissionKeys.CanViewPackagingMaterialStps
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialStp,
            PermissionKeys.CanCreatePackagingMaterialStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialStp,
            PermissionKeys.CanEditPackagingMaterialStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialStp,
            PermissionKeys.CanDeletePackagingMaterialStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanViewRawMaterialSpecifications
        );
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanExportRawMaterialSpecification);
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanCreateRawMaterialSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanEditRawMaterialSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanDeleteRawMaterialSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanViewPackagingMaterialSpecifications
        );
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanExportPackagingMaterialSpecification);
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanCreatePackagingMaterialSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanEditPackagingMaterialSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialSpecification,
            PermissionKeys.CanDeletePackagingMaterialSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialArd,
            PermissionKeys.CanViewRawMaterialArds
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialArd,
            PermissionKeys.CanCreateRawMaterialArd
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialArd,
            PermissionKeys.CanEditRawMaterialArd
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialArd,
            PermissionKeys.CanDeleteRawMaterialArd
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialArd,
            PermissionKeys.CanViewPackagingMaterialArds
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialArd,
            PermissionKeys.CanCreatePackagingMaterialArd
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialArd,
            PermissionKeys.CanEditPackagingMaterialArd
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.MaterialArd,
            PermissionKeys.CanDeletePackagingMaterialArd
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductStp,
            PermissionKeys.CanViewProductStps
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductStp,
            PermissionKeys.CanCreateProductStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductStp,
            PermissionKeys.CanEditProductStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductStp,
            PermissionKeys.CanDeleteProductStp
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductSpecification,
            PermissionKeys.CanViewProductSpecifications
        );
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification,
            PermissionKeys.CanExportProductSpecification);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification, PermissionKeys.CanViewProductAssayReporting);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification, PermissionKeys.CanEditProductAssayReporting);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification, PermissionKeys.CanViewProductMicrobialLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification, PermissionKeys.CanEditProductMicrobialLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification, PermissionKeys.CanViewProductCoaReportedTests);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification, PermissionKeys.CanEditProductCoaReportedTests);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanViewRawMaterialCoaReportedTests);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanEditRawMaterialCoaReportedTests);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanViewPackagingMaterialCoaReportedTests);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanEditPackagingMaterialCoaReportedTests);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification, PermissionKeys.CanViewProductAcceptanceLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.ProductSpecification, PermissionKeys.CanEditProductAcceptanceLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanViewRawMaterialAcceptanceLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanEditRawMaterialAcceptanceLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanViewPackagingMaterialAcceptanceLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanEditPackagingMaterialAcceptanceLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanViewRawMaterialMicrobialLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanEditRawMaterialMicrobialLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanViewPackagingMaterialMicrobialLimits);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MaterialSpecification, PermissionKeys.CanEditPackagingMaterialMicrobialLimits);
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductSpecification,
            PermissionKeys.CanCreateProductSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductSpecification,
            PermissionKeys.CanEditProductSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductSpecification,
            PermissionKeys.CanDeleteProductSpecification
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductArd,
            PermissionKeys.CanViewProductArds
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductArd,
            PermissionKeys.CanCreateProductArd
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductArd,
            PermissionKeys.CanEditProductArd
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.ProductArd,
            PermissionKeys.CanDeleteProductArd
        );
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.RoutineTests, PermissionKeys.CanViewRoutineTests);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.RoutineTests, PermissionKeys.CanCreateRoutineTest);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.RoutineTests, PermissionKeys.CanAssignRoutineTest);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.RoutineTests, PermissionKeys.CanPerformRoutineTest);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.RoutineTests, PermissionKeys.CanCheckRoutineTest);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.RoutineTests, PermissionKeys.CanApproveRoutineTest);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.RoutineSetup, PermissionKeys.CanViewRoutineSetup);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.RoutineSetup, PermissionKeys.CanManageRoutineSetup);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.MicrobialRequirements, PermissionKeys.CanManageMicrobialRequirements);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.WaterQuality, PermissionKeys.CanViewWaterQuality);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.WaterQuality, PermissionKeys.CanManageWaterQuality);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.QualityCertificates, PermissionKeys.CanViewQualityCertificates);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.QualityCertificates, PermissionKeys.CanGenerateQualityCertificate);

        // Quality Assurance
        foreach (var key in new[] { PermissionKeys.CanViewIssuedBmrRecords, PermissionKeys.CanViewIssuedBmrRecordsAcrossDepartments, PermissionKeys.CanCorrectIssuedBmrBatchNumber,
                     PermissionKeys.CanRequestIssuedBmrRevision, PermissionKeys.CanApproveIssuedBmrRevision, PermissionKeys.CanPrintIssuedBmrRecords })
            addPermission(PermissionModules.QualityAssurance, "Issued BMR Records", key);
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.IssueBmr,
            PermissionKeys.CanViewIssuedBmrBprs
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.IssueBmr,
            PermissionKeys.CanIssueBmr
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.IssueBmr,
            PermissionKeys.CanIssueBpr
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.AnalyticalTestRequests,
            PermissionKeys.CanViewAnalyticalTestRequests
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.AnalyticalTestRequests,
            PermissionKeys.CanViewAnalyticalTestRequestsForSampling
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.AnalyticalTestRequests,
            PermissionKeys.CanTakeSamples
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.Verification,
            PermissionKeys.CanVerifyProduct
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.Verification,
            PermissionKeys.CanVerifyRawMaterialSpecification
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.Verification,
            PermissionKeys.CanVerifyPackagingMaterialSpecification
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.Verification,
            PermissionKeys.CanVerifyProductSpecification
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.Verification,
            PermissionKeys.CanVerifyRawMaterialArd
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.Verification,
            PermissionKeys.CanVerifyPackagingMaterialArd
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.Verification,
            PermissionKeys.CanVerifyProductArd
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.PendingApprovals,
            PermissionKeys.CanViewPendingApprovals
        );
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanViewOwnApprovalRouting);
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.PendingApprovals,
            PermissionKeys.CanApprovePendingApproval
        );
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.AnalyticalTestRequestProducts, PermissionKeys.CanEditProductCertificateOfAnalysis);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanRequestProductCertificateReview);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanRequestProductCertificateCorrection);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanReturnProductCertificateToWorksheet);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.GoodsReceiptNote, PermissionKeys.CanEditRawMaterialCertificateOfAnalysis);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanRequestRawMaterialCertificateReview);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanRequestRawMaterialCertificateCorrection);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanReturnRawMaterialCertificateToWorksheet);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.GoodsReceiptNote, PermissionKeys.CanEditPackagingMaterialCertificateOfAnalysis);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanRequestPackagingMaterialCertificateReview);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanRequestPackagingMaterialCertificateCorrection);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanReturnPackagingMaterialCertificateToWorksheet);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanRejectRawMaterialStockRequisition);
        addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.PendingApprovals, PermissionKeys.CanRejectPackagingMaterialStockRequisition);
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.PendingApprovals,
            PermissionKeys.CanRejectPendingApproval
        );
        addPermission(PermissionModules.QualityAssurance,
            PermissionSubmodules.PendingApprovals, PermissionKeys.CanApproveResponse);
        addPermission(PermissionModules.QualityAssurance,
            PermissionSubmodules.PendingApprovals, PermissionKeys.CanRejectResponse);
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.TransferApprovalRights,
            PermissionKeys.CanTransferApprovalRights
        );
        addPermission(PermissionModules.ItSupport, "Approval Rights Transfer", PermissionKeys.CanTransferAnyApprovalRights);

        foreach (var key in new[] { PermissionKeys.CanInitiateOosInvestigation, PermissionKeys.CanViewOosInvestigations,
                     PermissionKeys.CanSubmitOosInvestigation, PermissionKeys.CanReviewOosInvestigation })
            addPermission(PermissionModules.QualityAssurance, PermissionSubmodules.OosInvestigations, key);

        // Finished Goods Warehouse
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanViewCustomers
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanCreateCustomer
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanEditCustomer
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanDeleteCustomer
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanViewCustomerCreditStatus
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanManageCustomerContracts
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanViewCustomerQuotations
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanCreateCustomerQuotation
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanApproveCustomerQuotation
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanConvertCustomerQuotation
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.CustomerManagement,
            PermissionKeys.CanAmendCustomerQuotation
        );
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.CustomerManagement, PermissionKeys.CanDeleteCustomerQuotation);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.CustomerManagement, PermissionKeys.CanHoldCustomerQuotation);
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProductionOrders,
            PermissionKeys.CanViewOrder
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProductionOrders,
            PermissionKeys.CanCreateOrders
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProductionOrders,
            PermissionKeys.CanEditOrder
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProductionOrders,
            PermissionKeys.CanDeleteOrder
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProductionOrders,
            PermissionKeys.CanGeneratePackingList
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProductionOrders,
            PermissionKeys.CanEditPackingList
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.PackingList,
            PermissionKeys.CanViewPackingList
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProformaInvoice,
            PermissionKeys.CanGenerateProformaInvoice
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProformaInvoice,
            PermissionKeys.CanViewProformaInvoice
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProformaInvoice,
            PermissionKeys.CanSendProformaInvoice
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProformaInvoice,
            PermissionKeys.CanDeleteProformaInvoice
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProformaInvoice,
            PermissionKeys.CanCreateInvoice
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProformaInvoice,
            PermissionKeys.CanDeleteInvoice
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.Invoice,
            PermissionKeys.CanViewInvoice
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.Allocations,
            PermissionKeys.CanViewWaybillForFgw
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.Allocations,
            PermissionKeys.CanCreateWaybillForFgw
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.Allocations,
            PermissionKeys.CanLoadFinishedGoods
        );
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanUnloadFinishedGoods);
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.Allocations,
            PermissionKeys.CanDeliverFinishedGoods
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.Allocations,
            PermissionKeys.CanSendWaybillToCustomer
        );
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanEditWaybillForFgw);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanDeleteWaybillForFgw);
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.FinishedGoodsTransferNote,
            PermissionKeys.CanViewFgtn
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.FinishedGoodsTransferNote,
            PermissionKeys.CanApproveFgtn
        );
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.FinishedGoodsTransferNote, PermissionKeys.CanAdjustFgtnReceipt);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.FinishedGoodsTransferNote, PermissionKeys.CanReturnFgtn);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.FinishedGoodsTransferNote, PermissionKeys.CanViewFinishedGoodsRepackaging);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanViewFinishedGoodsExceptions);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanLogFinishedGoodsException);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanCancelFinishedGoodsException);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanSendExceptionForRepackaging);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanAuthorizeExceptionRework);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanDestroyExceptionGoods);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.FinishedGoodsTransferNote, PermissionKeys.CanCompleteReturnRepackaging);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanViewCustomerStockTransfers);
        addPermission(PermissionModules.FinishedGoodsWarehouse, PermissionSubmodules.Allocations, PermissionKeys.CanLogCustomerStockTransfer);
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ApprovedProducts,
            PermissionKeys.CanViewApprovedProducts
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ApprovedProducts,
            PermissionKeys.CanEditApprovedProductPackingStyle
        );

        // STORES
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanViewItemsInReagentStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanCreateNewItemInReagentStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanEditItemInReagentStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanDeleteItemFromReagentStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanViewItemsInEquipmentStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanCreateNewItemInEquipmentStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanEditItemInEquipmentStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanDeleteItemFromEquipmentStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanViewItemsInGeneralStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanCreateNewItemInGeneralStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanEditItemInGeneralStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanDeleteItemFromGeneralStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanViewItemsInItStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanCreateNewItemInItStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanEditItemInItStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.GeneralInventory,
            PermissionKeys.CanDeleteItemFromItStore
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanViewReagentStoreReceivingArea
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanApproveReagentStoreReceivingAreaEntry
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanRejectReagentStoreReceivingAreaEntry
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanViewEquipmentStoreReceivingArea
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanApproveEquipmentStoreReceivingAreaEntry
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanRejectEquipmentStoreReceivingAreaEntry
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanViewGeneralStoreReceivingArea
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanApproveGeneralStoreReceivingAreaEntry
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanRejectGeneralStoreReceivingAreaEntry
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanViewItStoreReceivingArea
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanApproveItStoreReceivingAreaEntry
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReceivingArea,
            PermissionKeys.CanRejectItStoreReceivingAreaEntry
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresAvailableStocks,
            PermissionKeys.CanViewReagentStoreAvailableStocks
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresAvailableStocks,
            PermissionKeys.CanViewEquipmentStoreAvailableStocks
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresAvailableStocks,
            PermissionKeys.CanViewGeneralStoreAvailableStocks
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresAvailableStocks,
            PermissionKeys.CanViewItStoreAvailableStocks
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanViewReagentStorePurchaseRequisitions
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanCreateReagentStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanEditReagentStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanDeleteReagentStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanViewEquipmentStorePurchaseRequisitions
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanCreateEquipmentStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanEditEquipmentStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanDeleteEquipmentStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanViewGeneralStorePurchaseRequisitions
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanCreateGeneralStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanEditGeneralStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanDeleteGeneralStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanViewItStorePurchaseRequisitions
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanCreateItStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanEditItStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresPurchaseRequisition,
            PermissionKeys.CanDeleteItStorePurchaseRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresStockRequisition,
            PermissionKeys.CanViewReagentStoreStockRequisitions
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresStockRequisition,
            PermissionKeys.CanCreateReagentStoreStockRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresStockRequisition,
            PermissionKeys.CanViewEquipmentStoreStockRequisitions
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresStockRequisition,
            PermissionKeys.CanCreateEquipmentStoreStockRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresStockRequisition,
            PermissionKeys.CanViewGeneralStoreStockRequisitions
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresStockRequisition,
            PermissionKeys.CanCreateGeneralStoreStockRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresStockRequisition,
            PermissionKeys.CanViewItStoreStockRequisitions
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresStockRequisition,
            PermissionKeys.CanCreateItStoreStockRequisition
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresIssueStockRequisition,
            PermissionKeys.CanViewReagentStoreIssueStocks
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresIssueStockRequisition,
            PermissionKeys.CanCreateReagentStoreIssueStock
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresIssueStockRequisition,
            PermissionKeys.CanViewEquipmentStoreIssueStocks
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresIssueStockRequisition,
            PermissionKeys.CanCreateEquipmentStoreIssueStock
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresIssueStockRequisition,
            PermissionKeys.CanViewGeneralStoreIssueStocks
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresIssueStockRequisition,
            PermissionKeys.CanCreateGeneralStoreIssueStock
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresIssueStockRequisition,
            PermissionKeys.CanViewItStoreIssueStocks
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresIssueStockRequisition,
            PermissionKeys.CanCreateItStoreIssueStock
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanViewReagentStoreReturnItems
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanCreateReagentStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanEditReagentStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanDeleteReagentStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanViewEquipmentStoreReturnItems
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanCreateEquipmentStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanEditEquipmentStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanDeleteEquipmentStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanViewGeneralStoreReturnItems
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanCreateGeneralStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanEditGeneralStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanDeleteGeneralStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanViewItStoreReturnItems
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanCreateItStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanEditItStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.StoresReturnMaterials,
            PermissionKeys.CanDeleteItStoreReturnItem
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanViewReagentStoreDamageMissingItems
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanCreateReagentStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanEditReagentStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanDeleteReagentStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanViewEquipmentStoreDamageMissingItems
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanCreateEquipmentStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanEditEquipmentStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanDeleteEquipmentStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanViewGeneralStoreDamageMissingItems
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanCreateGeneralStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanEditGeneralStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanDeleteGeneralStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanViewItStoreDamageMissingItems
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanCreateItStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanEditItStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.DamageMissingItems,
            PermissionKeys.CanDeleteItStoreDamageMissingItemRecord
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.VendorManagement,
            PermissionKeys.CanViewVendors
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.VendorManagement,
            PermissionKeys.CanCreateVendor
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.VendorManagement,
            PermissionKeys.CanUpdateVendorDetails
        );
        addPermission(
            PermissionModules.Stores,
            PermissionSubmodules.VendorManagement,
            PermissionKeys.CanDeleteVendor
        );

        // Service and Store Procurement
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.PurchaseRequisitionSourcing,
            PermissionKeys.CanViewPurchaseRequisitionsSourcing
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.PurchaseRequisitionSourcing,
            PermissionKeys.CanSourcePurchaseRequisitionSourcing
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceQuotationRequests,
            PermissionKeys.CanViewQuotationRequestsForTrustedVendors
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceQuotationRequests,
            PermissionKeys.CanCreateQuotationRequestForTrustedVendor
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceQuotationResponses,
            PermissionKeys.CanViewQuotationResponsesForTrustedVendors
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceQuotationResponses,
            PermissionKeys.CanSendQuotationResponseForTrustedVendor
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceQuotationResponses,
            PermissionKeys.CanViewServicesQuotationResponses
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceQuotationResponses,
            PermissionKeys.CanSendServicesQuotationResponse
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.OpenMarketQuotationSheet,
            PermissionKeys.CanViewOpenMarketQuotationSheets
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.OpenMarketQuotationSheet,
            PermissionKeys.CanCreateOpenMarketQuotationSheet
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePriceComparison,
            PermissionKeys.CanViewTrustedVendorPricingSelection
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePriceComparison,
            PermissionKeys.CanApplyChangesForTrustedVendorPricingSelection
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePriceComparison,
            PermissionKeys.CanViewOpenMarketPricingSelection
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePriceComparison,
            PermissionKeys.CanApplyChangesForOpenMarketPricingSelection
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePriceComparison,
            PermissionKeys.CanViewServicesPricingSelection
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePriceComparison,
            PermissionKeys.CanApplyChangesForServicesPricingSelection
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceProformaRequests,
            PermissionKeys.CanViewServicesProformaRequests
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceProformaRequests,
            PermissionKeys.CanSendServicesProformaRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceProformaResponses,
            PermissionKeys.CanViewServicesProformaResponses
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceProformaResponses,
            PermissionKeys.CanSendServicesProformaResponse
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceProformaResponses,
            PermissionKeys.CanApproveServiceProformaInvoice
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.Memos,
            PermissionKeys.CanViewMemoForTrustedVendors
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.Memos,
            PermissionKeys.CanCreateMemoForTrustedVendor
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.Memos,
            PermissionKeys.CanViewOpenMarketMemo
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.Memos,
            PermissionKeys.CanCreateOpenMarketMemo
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.Memos,
            PermissionKeys.CanViewServicesMemo
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.Memos,
            PermissionKeys.CanCreateServicesMemo
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePurchaseOrders,
            PermissionKeys.CanViewPurchaseOrdersForTrustedVendors
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePurchaseOrders,
            PermissionKeys.CanCreatePurchaseOrderForTrustedVendor
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePurchaseOrders,
            PermissionKeys.CanViewOpenMarketPurchaseOrders
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePurchaseOrders,
            PermissionKeys.CanCreateOpenMarketPurchaseOrder
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePurchaseOrders,
            PermissionKeys.CanViewServicesPurchaseOrders
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServicePurchaseOrders,
            PermissionKeys.CanCreateServicesPurchaseOrder
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceManagement,
            PermissionKeys.CanViewServices
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceManagement,
            PermissionKeys.CanCreateService
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceManagement,
            PermissionKeys.CanEditService
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceManagement,
            PermissionKeys.CanDeleteService
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceManagement,
            PermissionKeys.CanViewContractors
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceManagement,
            PermissionKeys.CanCreateContractors
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceManagement,
            PermissionKeys.CanEditContractors
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.ServiceManagement,
            PermissionKeys.CanDeleteContractors
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanViewJobRequests
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanCreateJobRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanEditJobRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanDeleteJobRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanAcknowledgeJobRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanAssignJobRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanStartJobRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanCompleteJobRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobOrders,
            PermissionKeys.CanViewJobOrders
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobOrders,
            PermissionKeys.CanCreateJobOrder
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobOrders,
            PermissionKeys.CanEditJobOrder
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobOrders,
            PermissionKeys.CanDeleteJobOrder
        );

        // Human Resources
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanViewActiveEmployee
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanViewInactiveEmployee
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanViewNewEmployee
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanRegisterEmployee
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanUpdateEmployeeInfo
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanUpdateEmployeeEmail
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanDeleteEmployee
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanViewEmployeeDetails
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeManagement,
            PermissionKeys.CanViewEmployeePrivateDetails
        );
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeManagement, PermissionKeys.CanViewEmployeeBankDetails);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeManagement, PermissionKeys.CanEditEmployeeBankDetails);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeManagement, PermissionKeys.CanViewEmployeeIdentityNumbers);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeManagement, PermissionKeys.CanEditEmployeeIdentityNumbers);
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.DepartmentEmployeeExport,
            PermissionKeys.CanViewDepartmentEmployee
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.DepartmentEmployeeExport,
            PermissionKeys.CanExportDepartmentEmployee
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.DesignationManagement,
            PermissionKeys.CanViewDesignation
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.DesignationManagement,
            PermissionKeys.CanCreateDesignation
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.DesignationManagement,
            PermissionKeys.CanEditDesignation
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.DesignationManagement,
            PermissionKeys.CanDeleteDesignation
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.StaffRequisition,
            PermissionKeys.CanViewStaffRequisition
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.StaffRequisition,
            PermissionKeys.CanCreateStaffRequisition
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.StaffRequisition,
            PermissionKeys.CanEditStaffRequisition
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.StaffRequisition,
            PermissionKeys.CanDeleteStaffRequisition
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveManagement,
            PermissionKeys.CanViewLeaveRequests
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveManagement,
            PermissionKeys.CanCreateLeaveRequest
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveManagement,
            PermissionKeys.CanEditLeaveRequest
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveManagement,
            PermissionKeys.CanRecallLeave
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveManagement,
            PermissionKeys.CanCancelLeave
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveManagement,
            PermissionKeys.CanDeleteLeaveRequest
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveTypeConfiguration,
            PermissionKeys.CanViewLeaveType
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveTypeConfiguration,
            PermissionKeys.CanCreateLeaveType
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveTypeConfiguration,
            PermissionKeys.CanEditLeaveType
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveTypeConfiguration,
            PermissionKeys.CanDeleteLeaveType
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveTypeConfiguration,
            PermissionKeys.CanCreateLeaveEntitlement
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveTypeConfiguration,
            PermissionKeys.CanEditLeaveEntitlement
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveTypeConfiguration,
            PermissionKeys.CanDeleteLeaveEntitlement
        );
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.LeaveBalances, PermissionKeys.CanViewLeaveBalances);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.LeaveBalances, PermissionKeys.CanAdjustLeaveBalance);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.LeaveBalances, PermissionKeys.CanSetOpeningLeaveBalances);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.LeaveBalances, PermissionKeys.CanViewLeaveRules);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.LeaveBalances, PermissionKeys.CanManageLeaveRules);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MyLeave, PermissionKeys.CanViewOwnLeave);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MyLeave, PermissionKeys.CanRequestOwnLeave);
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.AttendanceReportUpload,
            PermissionKeys.CanViewAttendanceReportUpload
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.AttendanceReportUpload,
            PermissionKeys.CanSubmitAttendanceReportUpload
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.AttendanceReportUpload,
            PermissionKeys.CanCancelAttendanceReportUpload
        );
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MyDetails, PermissionKeys.CanViewOwnDetails);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MyDetails, PermissionKeys.CanRequestOwnDetailChange);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeDetailChanges, PermissionKeys.CanViewEmployeeDetailChanges);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeDetailChanges, PermissionKeys.CanApproveEmployeeDetailChange);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeDetailChanges, PermissionKeys.CanRejectEmployeeDetailChange);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MyLoans, PermissionKeys.CanViewOwnLoans);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MyLoans, PermissionKeys.CanRequestOwnLoan);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanViewStaffLoans);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanCreateStaffLoan);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanApproveStaffLoan);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanRejectStaffLoan);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanCancelStaffLoan);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanPayOutStaffLoan);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanChangeStaffLoanPlan);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanRecordStaffLoanRepayment);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanDeleteStaffLoanRepayment);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoans, PermissionKeys.CanWriteOffStaffLoan);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoanRules, PermissionKeys.CanViewStaffLoanRules);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffLoanRules, PermissionKeys.CanManageStaffLoanRules);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MedicalChecks, PermissionKeys.CanViewMedicalChecks);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MedicalChecks, PermissionKeys.CanRecordMedicalCheck);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MedicalChecks, PermissionKeys.CanEditMedicalCheck);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MedicalChecks, PermissionKeys.CanDeleteMedicalCheck);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MedicalCheckTypes, PermissionKeys.CanViewMedicalCheckTypes);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MedicalCheckTypes, PermissionKeys.CanCreateMedicalCheckType);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MedicalCheckTypes, PermissionKeys.CanEditMedicalCheckType);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.MedicalCheckTypes, PermissionKeys.CanDeleteMedicalCheckType);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.AttendanceCorrections, PermissionKeys.CanViewAttendanceCorrections);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.AttendanceCorrections, PermissionKeys.CanCreateAttendanceCorrection);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.AttendanceCorrections, PermissionKeys.CanWithdrawAttendanceCorrection);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.AttendanceSettings, PermissionKeys.CanViewAttendanceSettings);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.AttendanceSettings, PermissionKeys.CanManageAttendanceSettings);
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.ShiftScheduleReportUpload,
            PermissionKeys.CanViewShiftScheduleReportUpload
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.ShiftScheduleReportUpload,
            PermissionKeys.CanSubmitShiftScheduleReportUpload
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.OvertimeManagement,
            PermissionKeys.CanViewOvertimeManagement
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.OvertimeManagement,
            PermissionKeys.CanCreateOvertimeManagement
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.OvertimeManagement,
            PermissionKeys.CanEditOvertimeManagement
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.OvertimeManagement,
            PermissionKeys.CanDeleteOvertimeManagement
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeCompensation,
            PermissionKeys.CanViewCompensation
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.EmployeeCompensation,
            PermissionKeys.CanManageCompensation
        );
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeCompensation, PermissionKeys.CanViewDesignationPay);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmployeeCompensation, PermissionKeys.CanSetDesignationPay);
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollConfiguration,
            PermissionKeys.CanViewPayrollConfiguration
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollConfiguration,
            PermissionKeys.CanManagePayrollConfiguration
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanViewPayrollRuns
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanCreatePayrollRun
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanApprovePayrollRun
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanCancelPayrollRun
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanViewPayslip
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanViewOwnPayslip
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanExportBankAdvice
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanExportPayrollRegister
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanExportPayeReturn
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanExportAnnualPayeReturn
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanExportSsnitReturn
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PayrollManagement,
            PermissionKeys.CanExportTier2Return
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PerformanceCycleManagement,
            PermissionKeys.CanViewPerformanceCycles
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PerformanceCycleManagement,
            PermissionKeys.CanManagePerformanceCycles
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.GoalManagement,
            PermissionKeys.CanViewOwnGoals
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.GoalManagement,
            PermissionKeys.CanViewTeamGoals
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.GoalManagement,
            PermissionKeys.CanCreateGoal
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.GoalManagement,
            PermissionKeys.CanEditGoal
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.GoalManagement,
            PermissionKeys.CanDeleteGoal
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PerformanceReviewManagement,
            PermissionKeys.CanViewPerformanceReviews
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PerformanceReviewManagement,
            PermissionKeys.CanSubmitSelfAssessment
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PerformanceReviewManagement,
            PermissionKeys.CanRecordSelfAssessment
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PerformanceReviewManagement,
            PermissionKeys.CanSubmitManagerReview
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.PerformanceReviewManagement,
            PermissionKeys.CanApprovePerformanceReview
        );

        // IT Support
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.UserManagement,
            PermissionKeys.CanViewActiveUser
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.UserManagement,
            PermissionKeys.CanCreateUser
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.UserManagement,
            PermissionKeys.CanEditUser
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.UserManagement,
            PermissionKeys.CanBlockUser
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.UserManagement,
            PermissionKeys.CanViewInactiveUser
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.UserManagement,
            PermissionKeys.CanUnblockUser
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.UserManagement,
            PermissionKeys.CanSwitchDepartment
        );
        addPermission(PermissionModules.ItSupport, PermissionSubmodules.UserManagement, PermissionKeys.CanAssignUserRole);
        addPermission(PermissionModules.ItSupport, PermissionSubmodules.UserManagement, PermissionKeys.CanDeleteUser);
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.AuditTrail,
            PermissionKeys.CanViewAuditTrail
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.ManageRoles,
            PermissionKeys.CanViewRoles
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.ManageRoles,
            PermissionKeys.CanCreateRole
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.ManageRoles,
            PermissionKeys.CanEditRole
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.ManageRoles,
            PermissionKeys.CanDeleteRole
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.ManagePermissions,
            PermissionKeys.CanViewPermissions
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.ManagePermissions,
            PermissionKeys.CanUpdateExistingPermission
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.ManagePermissions,
            PermissionKeys.CanResetPermission
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.SupportTickets,
            PermissionKeys.CanCreateTicket
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.SupportTickets,
            PermissionKeys.CanViewAllTickets
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.SupportTickets,
            PermissionKeys.CanAssignTicket
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.SupportTickets,
            PermissionKeys.CanCloseTicket
        );
        addPermission(
            PermissionModules.ItSupport,
            PermissionSubmodules.SupportTickets,
            PermissionKeys.CanCommentOnTicket
        );

        // Settings
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.ProductsCategory,
            PermissionKeys.CanViewProductCategories
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.ProductsCategory,
            PermissionKeys.CanCreateProductCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.ProductsCategory,
            PermissionKeys.CanEditProductCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.ProductsCategory,
            PermissionKeys.CanDeleteProductCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewRawCategories
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreateRawCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditRawCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanDeleteRawCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewPackageCategories
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreatePackageCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditPackageCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanDeletePackageCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewItemCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreateItemCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditItemCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanDeleteItemCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewEquipmentCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreateEquipmentCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditEquipmentCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanDeleteEquipmentCategory
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewMaterialTypes
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreateMaterialType
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditMaterialType
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanDeleteMaterialType
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewUomStyle
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreateUomStyle
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditUomStyle
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanDeleteUomStyle
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewPackageStyle
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreatePackageStyle
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditPackageStyle
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanDeletePackageStyle
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanViewProductState
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanCreateProductState
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanEditProductState
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Products,
            PermissionKeys.CanDeleteProductState
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanViewResources
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanCreateResource
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanEditResource
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanDeleteResource
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanViewOperations
        );
        addPermission(PermissionModules.Settings, PermissionSubmodules.Procedures, PermissionKeys.CanViewDepartmentProductionBoardOrder);
        addPermission(PermissionModules.Settings, PermissionSubmodules.Procedures, PermissionKeys.CanReorderDepartmentProductionBoard);
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanCreateOperation
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanEditOperation
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanDeleteOperation
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanLinkOperationDepartment
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanUnlinkOperationDepartment
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanViewWorkCenters
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanCreateWorkCenter
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanEditWorkCenter
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Procedures,
            PermissionKeys.CanDeleteWorkCenter
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Site,
            PermissionKeys.CanViewSite
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Site,
            PermissionKeys.CanCreateSite
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Site,
            PermissionKeys.CanEditWorkSite
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Site,
            PermissionKeys.CanDeleteSite
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.CountryAddress,
            PermissionKeys.CanViewCountries
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.CountryAddress,
            PermissionKeys.CanCreateCountries
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.CountryAddress,
            PermissionKeys.CanEditCountries
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.CountryAddress,
            PermissionKeys.CanDeleteCountries
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.TermsOfPayment,
            PermissionKeys.CanViewPaymentTerms
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.TermsOfPayment,
            PermissionKeys.CanCreatePaymentTerm
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.TermsOfPayment,
            PermissionKeys.CanEditPaymentTerm
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.TermsOfPayment,
            PermissionKeys.CanDeletePaymentTerm
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.DeliveryMode,
            PermissionKeys.CanViewDeliveryModes
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.DeliveryMode,
            PermissionKeys.CanCreateDeliveryMode
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.DeliveryMode,
            PermissionKeys.CanEditDeliveryMode
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.DeliveryMode,
            PermissionKeys.CanDeleteDeliveryMode
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Charges,
            PermissionKeys.CanViewCharges
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Charges,
            PermissionKeys.CanCreateCharges
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Charges,
            PermissionKeys.CanEditCharges
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Charges,
            PermissionKeys.CanDeleteCharges
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Threshold,
            PermissionKeys.CanViewThreshold
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Threshold,
            PermissionKeys.CanCreateThreshold
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Threshold,
            PermissionKeys.CanEditThreshold
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Threshold,
            PermissionKeys.CanDeleteThreshold
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.CodeSettings,
            PermissionKeys.CanViewCodeSettings
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.CodeSettings,
            PermissionKeys.CanCreateNewCodes
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.CodeSettings,
            PermissionKeys.CanEditCodeSettings
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.CodeSettings,
            PermissionKeys.CanDeleteCodeSettings
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanViewQuestions
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanCreateQuestions
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanEditQuestions
        );
        addPermission(PermissionModules.Settings, PermissionSubmodules.WorkflowBuilder, PermissionKeys.CanRepairQuestionFormula);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.Testing, PermissionKeys.CanRepairTestFormula);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.Testing, PermissionKeys.CanRecalculatePercentageFormulaResults);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.Testing, PermissionKeys.CanViewTemplateRepair);
        addPermission(PermissionModules.QualityControl, PermissionSubmodules.Testing, PermissionKeys.CanApplyTemplateRepair);
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanDeleteQuestions
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanApplyFormulaMigration
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanViewReviewFormulaRevision
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanReviewFormulaRevision
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanViewApproveFormulaRevision
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanApproveFormulaRevision
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanReturnFormulaRevision
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.Testing,
            PermissionKeys.CanExecuteFormulaResponse
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanReviewFormRevision
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanApproveFormRevision
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanViewTemplate
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanCreateTemplate
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanEditTemplate
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.WorkflowBuilder,
            PermissionKeys.CanDeleteTemplate
        );
        addPermission(PermissionModules.Settings, PermissionSubmodules.WorkflowBuilder, PermissionKeys.CanViewTemplateLimits);
        addPermission(PermissionModules.Settings, PermissionSubmodules.WorkflowBuilder, PermissionKeys.CanEditTemplateLimits);
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.AlertsNotifications,
            PermissionKeys.CanViewAlerts
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.AlertsNotifications,
            PermissionKeys.CanCreateNewAlerts
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.AlertsNotifications,
            PermissionKeys.CanEditAlerts
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.AlertsNotifications,
            PermissionKeys.CanEnableDisableAlerts
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.AlertsNotifications,
            PermissionKeys.CanDeleteAlerts
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Approvals,
            PermissionKeys.CanViewApprovals
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Approvals,
            PermissionKeys.CanCreateNewApproval
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Approvals,
            PermissionKeys.CanEditApprovalWorkflow
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.Approvals,
            PermissionKeys.CanDeleteApprovals
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.SignatureSettings,
            PermissionKeys.CanViewSignatureSettings
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.SignatureSettings,
            PermissionKeys.CanCreateSignatureSettings
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.ChangePassword,
            PermissionKeys.CanViewChangePassword
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.ChangePassword,
            PermissionKeys.CanChangePassword
        );

        // Inventory Management
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Manufacturers,
            PermissionKeys.CanViewManufacturers
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Manufacturers,
            PermissionKeys.CanCreateManufacturer
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Manufacturers,
            PermissionKeys.CanUpdateManufacturerDetails
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Manufacturers,
            PermissionKeys.CanDeleteManufacturer
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanViewVendors
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanCreateVendor
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanUpdateVendorDetails
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanDeleteVendor
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanViewSupplierCertifications
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanManageSupplierCertifications
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanViewSupplierPerformance
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanManageSupplierContracts
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Suppliers,
            PermissionKeys.CanViewSupplierSpend
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Warehouses,
            PermissionKeys.CanViewWarehouses
        );
        addPermission(PermissionModules.InventoryManagement, PermissionSubmodules.Warehouses, PermissionKeys.CanCreateWarehouse);
        addPermission(PermissionModules.InventoryManagement, PermissionSubmodules.Warehouses, PermissionKeys.CanEditWarehouse);
        addPermission(PermissionModules.InventoryManagement, PermissionSubmodules.Warehouses, PermissionKeys.CanDeleteWarehouse);
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Locations,
            PermissionKeys.CanViewLocations
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Locations,
            PermissionKeys.CanAddNewLocation
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Locations,
            PermissionKeys.CanEditLocation
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Locations,
            PermissionKeys.CanDeleteLocation
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Racks,
            PermissionKeys.CanViewRacks
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Racks,
            PermissionKeys.CanAddNewRack
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Racks,
            PermissionKeys.CanEditRack
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Racks,
            PermissionKeys.CanDeleteRack
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Shelves,
            PermissionKeys.CanViewShelves
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Shelves,
            PermissionKeys.CanAddNewShelf
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Shelves,
            PermissionKeys.CanEditShelf
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Shelves,
            PermissionKeys.CanDeleteShelf
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Equipment,
            PermissionKeys.CanViewEquipment
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Equipment,
            PermissionKeys.CanCreateEquipment
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Equipment,
            PermissionKeys.CanEditEquipmentDetails
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.Equipment,
            PermissionKeys.CanDeleteEquipment
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.QcEquipment,
            PermissionKeys.CanViewQcEquipment
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.QcEquipment,
            PermissionKeys.CanCreateQcEquipment
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.QcEquipment,
            PermissionKeys.CanEditQcEquipmentDetails
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.QcEquipment,
            PermissionKeys.CanDeleteQcEquipment
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.QcEquipment,
            PermissionKeys.CanViewQcEquipmentCalibration
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.QcEquipment,
            PermissionKeys.CanUpdateQcEquipmentCalibration
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.InstrumentCalibration,
            PermissionKeys.CanViewInstrumentCalibration
        );
        addPermission(
            PermissionModules.QualityControl,
            PermissionSubmodules.InstrumentCalibration,
            PermissionKeys.CanUpdateInstrumentCalibration
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.UnitOfMeasure,
            PermissionKeys.CanViewUnitOfMeasure
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.UnitOfMeasure,
            PermissionKeys.CanCreateUnitOfMeasure
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.UnitOfMeasure,
            PermissionKeys.CanEditUnitOfMeasure
        );
        addPermission(
            PermissionModules.InventoryManagement,
            PermissionSubmodules.UnitOfMeasure,
            PermissionKeys.CanDeleteUnitOfMeasure
        );

        // Organizational Structure
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.Departments,
            PermissionKeys.CanViewDepartments
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.Departments,
            PermissionKeys.CanCreateNewDepartment
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.Departments,
            PermissionKeys.CanEditDepartment
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.Departments,
            PermissionKeys.CanDeleteDepartment
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.WorkingDays,
            PermissionKeys.CanViewWorkingDays
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.WorkingDays,
            PermissionKeys.CanCreateWorkingDays
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.WorkingDays,
            PermissionKeys.CanResetWorkingDays
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.Holidays,
            PermissionKeys.CanViewHolidays
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.Holidays,
            PermissionKeys.CanCreateHoliday
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.Holidays,
            PermissionKeys.CanEditHoliday
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.Holidays,
            PermissionKeys.CanDeleteHoliday
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftsType,
            PermissionKeys.CanViewShiftTypes
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftsType,
            PermissionKeys.CanCreateShiftType
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftsType,
            PermissionKeys.CanEditShiftType
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftsType,
            PermissionKeys.CanDeleteShiftType
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftsSchedule,
            PermissionKeys.CanViewShiftSchedule
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftsSchedule,
            PermissionKeys.CanCreateShiftSchedule
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftsSchedule,
            PermissionKeys.CanEditShiftSchedule
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftsSchedule,
            PermissionKeys.CanDeleteShiftSchedule
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftCategory,
            PermissionKeys.CanViewShiftCategories
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftCategory,
            PermissionKeys.CanCreateShiftCategory
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftCategory,
            PermissionKeys.CanEditShiftCategory
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftCategory,
            PermissionKeys.CanDeleteShiftCategory
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.WorkingHoursPolicy,
            PermissionKeys.CanViewWorkingHoursPolicy
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.WorkingHoursPolicy,
            PermissionKeys.CanManageWorkingHoursPolicy
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftCrews,
            PermissionKeys.CanViewShiftCrews
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftCrews,
            PermissionKeys.CanCreateShiftCrew
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftCrews,
            PermissionKeys.CanEditShiftCrew
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftCrews,
            PermissionKeys.CanDeleteShiftCrew
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftPatterns,
            PermissionKeys.CanViewShiftPatterns
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftPatterns,
            PermissionKeys.CanCreateShiftPattern
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftPatterns,
            PermissionKeys.CanEditShiftPattern
        );
        addPermission(
            PermissionModules.OrganizationalStructure,
            PermissionSubmodules.ShiftPatterns,
            PermissionKeys.CanDeleteShiftPattern
        );
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.ShiftRosters, PermissionKeys.CanSubmitShiftRoster);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.ShiftRosters, PermissionKeys.CanApproveShiftRoster);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.ShiftRosters, PermissionKeys.CanChangePublishedShiftRoster);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.ShiftRosters, PermissionKeys.CanPlanAllDepartmentShifts);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.ShiftRosters, PermissionKeys.CanViewShiftRosterRules);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.ShiftRosters, PermissionKeys.CanManageShiftRosterRules);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.ShiftRosters, PermissionKeys.CanViewShiftSwapRequests);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.ShiftRosters, PermissionKeys.CanApproveShiftSwap);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.MyShifts, PermissionKeys.CanViewOwnShifts);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.MyShifts, PermissionKeys.CanRequestShiftSwap);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffTraining, PermissionKeys.CanViewSkills);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffTraining, PermissionKeys.CanCreateSkill);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffTraining, PermissionKeys.CanEditSkill);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffTraining, PermissionKeys.CanDeleteSkill);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffTraining, PermissionKeys.CanViewTrainingRecords);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffTraining, PermissionKeys.CanCreateTrainingRecord);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffTraining, PermissionKeys.CanWithdrawTrainingRecord);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.StaffingNeeds, PermissionKeys.CanViewStaffingNeeds);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.StaffingNeeds, PermissionKeys.CanCreateStaffingNeed);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.StaffingNeeds, PermissionKeys.CanEditStaffingNeed);
        addPermission(PermissionModules.OrganizationalStructure, PermissionSubmodules.StaffingNeeds, PermissionKeys.CanDeleteStaffingNeed);
        addPermission(PermissionModules.Production, PermissionSubmodules.ShiftHandovers, PermissionKeys.CanViewShiftHandovers);
        addPermission(PermissionModules.Production, PermissionSubmodules.ShiftHandovers, PermissionKeys.CanWriteShiftHandover);
        addPermission(PermissionModules.Production, PermissionSubmodules.ShiftHandovers, PermissionKeys.CanReceiveShiftHandover);
        addPermission(PermissionModules.Production, PermissionSubmodules.StepSigning, PermissionKeys.CanViewStepSigningRules);
        addPermission(PermissionModules.Production, PermissionSubmodules.StepSigning, PermissionKeys.CanManageStepSigningRules);
        addPermission(PermissionModules.Production, PermissionSubmodules.StepSigning, PermissionKeys.CanViewStepExceptions);
        addPermission(PermissionModules.Production, PermissionSubmodules.StepSigning, PermissionKeys.CanApproveStepException);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmploymentContracts, PermissionKeys.CanViewEmploymentContracts);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmploymentContracts, PermissionKeys.CanCreateEmploymentContract);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmploymentContracts, PermissionKeys.CanEditEmploymentContract);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmploymentContracts, PermissionKeys.CanConfirmProbation);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmploymentContracts, PermissionKeys.CanViewEmploymentRules);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.EmploymentContracts, PermissionKeys.CanManageEmploymentRules);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Leavers, PermissionKeys.CanViewLeavers);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Leavers, PermissionKeys.CanCreateLeaver);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Leavers, PermissionKeys.CanEditLeaver);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Leavers, PermissionKeys.CanClearLeaverItem);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Leavers, PermissionKeys.CanCompleteLeaver);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Leavers, PermissionKeys.CanViewLeaverChecklist);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Leavers, PermissionKeys.CanManageLeaverChecklist);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanViewVacancies);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanCreateVacancy);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanEditVacancy);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanViewCandidates);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanCreateCandidate);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanEditCandidate);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanRecordInterview);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanMakeJobOffer);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanHireCandidate);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.Recruitment, PermissionKeys.CanDeleteCandidate);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffCases, PermissionKeys.CanViewStaffCases);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffCases, PermissionKeys.CanCreateStaffCase);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffCases, PermissionKeys.CanEditStaffCase);
        addPermission(PermissionModules.HumanResources, PermissionSubmodules.StaffCases, PermissionKeys.CanDecideStaffCase);

        // Reports
        addPermission(
            PermissionModules.Reports,
            PermissionSubmodules.Reports,
            PermissionKeys.CanViewHumanResourcesReport
        );
        addPermission(
            PermissionModules.Reports,
            PermissionSubmodules.Reports,
            PermissionKeys.CanViewInventoryReport
        );
        addPermission(
            PermissionModules.Reports,
            PermissionSubmodules.Reports,
            PermissionKeys.CanViewQcAndQaReport
        );
        addPermission(
            PermissionModules.Reports,
            PermissionSubmodules.Reports,
            PermissionKeys.CanViewWarehouseReport
        );
        addPermission(
            PermissionModules.Reports,
            PermissionSubmodules.Reports,
            PermissionKeys.CanViewStoreAndInventoryReport
        );
        addPermission(
            PermissionModules.Reports,
            PermissionSubmodules.Reports,
            PermissionKeys.CanViewProcurementReport
        );
        addPermission(
            PermissionModules.Reports,
            PermissionSubmodules.Reports,
            PermissionKeys.CanViewFgtnReport
        );
        addPermission(PermissionModules.Reports, PermissionSubmodules.SupplierReports, PermissionKeys.CanViewApprovedManufacturerListReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.SupplierReports, PermissionKeys.CanViewSupplierDirectoryReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.SupplierReports, PermissionKeys.CanViewManufacturerDirectoryReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.SupplierReports, PermissionKeys.CanViewSupplierMappingSummaryReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.SupplierReports, PermissionKeys.CanViewSupplierMappingDetailReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PurchasingReports, PermissionKeys.CanViewPurchaseOrdersReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PurchasingReports, PermissionKeys.CanViewInvoicedPurchaseOrdersReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PurchasingReports, PermissionKeys.CanViewShipmentsReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.MaterialReports, PermissionKeys.CanViewMaterialListReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.MaterialReports, PermissionKeys.CanViewMaterialsPerDepartmentReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.MaterialReports, PermissionKeys.CanViewMaterialStockSummaryReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.MaterialReports, PermissionKeys.CanViewMaterialStockDetailReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.MaterialReports, PermissionKeys.CanViewStockCountSheetReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.MaterialReports, PermissionKeys.CanViewExpiredStockReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.MaterialReports, PermissionKeys.CanViewExpiryRiskReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.MaterialReports, PermissionKeys.CanViewInventoryValuationReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewMonthlyProductionScheduleReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewDailyProductionScheduleReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewProductReadinessReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewBmrIssuedReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewBmrIssuedByProductReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewStockIssuedReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewProductionMonthlyReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewProductionScheduleSummaryReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewProductionBatchValueReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewBatchYieldReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewPlannedOutputReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewPackagingUseReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductionReports, PermissionKeys.CanViewBatchTimeReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewProductListReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewDepartmentProductListReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewProductStockSummaryReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewProductStockDetailReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewFinishedGoodsTransferSummaryReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewFinishedGoodsTransferDetailReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewFinishedGoodsTransferByDepartmentReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewInvoicedProductsReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.ProductReports, PermissionKeys.CanViewCustomerInvoicesReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.GeneralStoreReports, PermissionKeys.CanViewStoreItemsReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.GeneralStoreReports, PermissionKeys.CanViewStoreStockReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.GeneralStoreReports, PermissionKeys.CanViewVendorItemMappingSummaryReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.GeneralStoreReports, PermissionKeys.CanViewVendorItemMappingDetailReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewEmployeeMasterListReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewStaffGradeReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewStaffTotalReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewStaffGenderRatioReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewNewHiresAndExitsReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewStaffTurnoverReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewLeaveOverviewReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewDailyAttendanceReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewDepartmentAttendanceReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewAttendanceExceptionsReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewAttendanceHoursReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.PeopleReports, PermissionKeys.CanViewAttendanceTrendReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.KpiReports, PermissionKeys.CanViewFinancialKpiReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.KpiReports, PermissionKeys.CanViewEhsKpiReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.KpiReports, PermissionKeys.CanViewGlobalKpiReport);
        addPermission(PermissionModules.Reports, PermissionSubmodules.KpiReports, PermissionKeys.CanViewProductProfitabilityReport);

        // Audit
        addPermission(
            PermissionModules.Audit,
            PermissionSubmodules.QualityAudits,
            PermissionKeys.CanViewQualityAudits
        );
        addPermission(
            PermissionModules.Audit,
            PermissionSubmodules.QualityAudits,
            PermissionKeys.CanCreateQualityAudit
        );
        addPermission(
            PermissionModules.Audit,
            PermissionSubmodules.QualityAudits,
            PermissionKeys.CanConductQualityAudit
        );
        addPermission(
            PermissionModules.Audit,
            PermissionSubmodules.QualityAudits,
            PermissionKeys.CanRaiseCorrectiveAction
        );
        addPermission(
            PermissionModules.Audit,
            PermissionSubmodules.QualityAudits,
            PermissionKeys.CanReviewCorrectiveAction
        );
        addPermission(
            PermissionModules.Audit,
            PermissionSubmodules.QualityAudits,
            PermissionKeys.CanCloseQualityAudit
        );

        // Research & Development
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndProjects,
            PermissionKeys.CanViewRndProjects
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndProjects,
            PermissionKeys.CanCreateRndProject
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndProjects,
            PermissionKeys.CanEditRndProject
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndProjects,
            PermissionKeys.CanUpdateRndProjectStatus
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndProjects,
            PermissionKeys.CanDeleteRndProject
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndFormulations,
            PermissionKeys.CanViewRndFormulations
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndFormulaBuilder,
            PermissionKeys.CanViewFormulaBuilder
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndFormulations,
            PermissionKeys.CanCreateRndFormulation
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndFormulations,
            PermissionKeys.CanEditRndFormulation
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndTrialBatches,
            PermissionKeys.CanViewRndTrialBatches
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndTrialBatches,
            PermissionKeys.CanCreateRndTrialBatch
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndTrialBatches,
            PermissionKeys.CanEditRndTrialBatch
        );
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTrialBatches, PermissionKeys.CanStartRndTrial);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTrialBatches, PermissionKeys.CanRecordRndTrialStage);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTrialBatches, PermissionKeys.CanHoldRndTrial);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTrialBatches, PermissionKeys.CanEndRndTrial);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTrialBatches, PermissionKeys.CanAbortRndTrial);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTrialBatches, PermissionKeys.CanReviewRndTrialRecord);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTestRequests, PermissionKeys.CanViewRndTestRequests);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTestRequests, PermissionKeys.CanRequestRndTest);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTestRequests, PermissionKeys.CanCancelRndTest);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTestRequests, PermissionKeys.CanCollectRndTestSample);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTestRequests, PermissionKeys.CanReceiveRndTestSample);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTestRequests, PermissionKeys.CanRecordRndTestResult);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTestRequests, PermissionKeys.CanDecideRndTestRequest);
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndAnalyticalMethods,
            PermissionKeys.CanViewRndAnalyticalMethods
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndAnalyticalMethods,
            PermissionKeys.CanCreateRndAnalyticalMethod
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndAnalyticalMethods,
            PermissionKeys.CanEditRndAnalyticalMethod
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndAnalyticalMethods,
            PermissionKeys.CanTransferRndAnalyticalMethod
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndStabilityStudies,
            PermissionKeys.CanViewRndStabilityStudies
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndStabilityStudies,
            PermissionKeys.CanCreateRndStabilityStudy
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndStabilityStudies,
            PermissionKeys.CanManageRndStabilityChambers
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndTechnologyTransfers,
            PermissionKeys.CanViewRndTechnologyTransfers
        );
        addPermission(
            PermissionModules.ResearchAndDevelopment,
            PermissionSubmodules.RndTechnologyTransfers,
            PermissionKeys.CanCreateRndTechnologyTransfer
        );
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanViewRndProductDesigns);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanCreateRndProductDesign);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanEditRndProductDesign);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanReviewRndProductDesign);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanApproveRndProductDesign);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanViewRndProcedures);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanCreateRndProcedure);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanEditRndProcedure);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanReviewRndProcedure);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanApproveRndProcedure);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanViewRndStabilityProtocols);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanCreateRndStabilityProtocol);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanEditRndStabilityProtocol);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanReviewRndStabilityProtocol);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanApproveRndStabilityProtocol);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanViewRndTransferProtocols);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanCreateRndTransferProtocol);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanEditRndTransferProtocol);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanReviewRndTransferProtocol);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanApproveRndTransferProtocol);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanViewRndTransferReports);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanCreateRndTransferReport);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanEditRndTransferReport);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanReviewRndTransferReport);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanApproveRndTransferReport);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanViewRndDevelopmentReports);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanCreateRndDevelopmentReport);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanEditRndDevelopmentReport);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanReviewRndDevelopmentReport);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDocuments, PermissionKeys.CanApproveRndDevelopmentReport);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndProjects, PermissionKeys.CanLinkRndProjectProduct);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndProjects, PermissionKeys.CanViewRndDossier);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTrialBatches, PermissionKeys.CanCheckRndTrialStage);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndMaterials, PermissionKeys.CanRequestRndMaterial);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndMaterials, PermissionKeys.CanWeighRndMaterial);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndMaterials, PermissionKeys.CanCheckRndWeighing);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndMaterials, PermissionKeys.CanReconcileRndMaterial);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDeviations, PermissionKeys.CanViewRndDeviations);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDeviations, PermissionKeys.CanRaiseRndDeviation);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDeviations, PermissionKeys.CanAssessRndDeviation);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndDeviations, PermissionKeys.CanCloseRndDeviation);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndAnalyticalMethods, PermissionKeys.CanRecordRndMethodResult);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndAnalyticalMethods, PermissionKeys.CanValidateRndAnalyticalMethod);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndStabilityStudies, PermissionKeys.CanPullRndStabilitySample);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndStabilityStudies, PermissionKeys.CanCloseRndStabilityStudy);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTechnologyTransfers, PermissionKeys.CanStartRndTechnologyTransfer);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTechnologyTransfers, PermissionKeys.CanCompleteRndTechnologyTransfer);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndTechnologyTransfers, PermissionKeys.CanCancelRndTechnologyTransfer);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndProductionDrafts, PermissionKeys.CanViewRndProductionDrafts);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndProductionDrafts, PermissionKeys.CanApproveRndProductionDraft);
        addPermission(PermissionModules.ResearchAndDevelopment, PermissionSubmodules.RndProductionDrafts, PermissionKeys.CanReleaseRndProductionDraft);

        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.DocumentReviews,
            PermissionKeys.CanViewDocumentReviewSettings
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.DocumentReviews,
            PermissionKeys.CanEditDocumentReviewSettings
        );
        addPermission(
            PermissionModules.Settings,
            PermissionSubmodules.DocumentReviews,
            PermissionKeys.CanDeleteDocumentReviewSettings
        );
        addPermission(
            PermissionModules.QualityAssurance,
            PermissionSubmodules.PendingReviews,
            PermissionKeys.CanViewPendingReviews
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CheckPurchaseOrderPage,
            PermissionKeys.CanReturnForeignPurchaseOrderCheck
        );
        addPermission(
            PermissionModules.Procurement,
            PermissionSubmodules.CheckPurchaseOrderPage,
            PermissionKeys.CanReturnLocalPurchaseOrderCheck
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.CreatePurchaseRequisitions,
            PermissionKeys.CanEditRawMaterialPurchaseRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.CreatePurchaseRequisitions,
            PermissionKeys.CanEditPackageMaterialPurchaseRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.RequisitionReviews,
            PermissionKeys.CanReviewRawMaterialPurchaseRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.RequisitionReviews,
            PermissionKeys.CanReviewPackageMaterialPurchaseRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.RequisitionReviews,
            PermissionKeys.CanReturnRawMaterialPurchaseRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.RequisitionReviews,
            PermissionKeys.CanReturnPackageMaterialPurchaseRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.RequisitionReviews,
            PermissionKeys.CanReviewRawMaterialStockRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.RequisitionReviews,
            PermissionKeys.CanReviewPackageMaterialStockRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.RequisitionReviews,
            PermissionKeys.CanReturnRawMaterialStockRequisition
        );
        addPermission(
            PermissionModules.Production,
            PermissionSubmodules.RequisitionReviews,
            PermissionKeys.CanReturnPackageMaterialStockRequisition
        );

        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.BillingSheet,
            PermissionKeys.CanReviewBillingSheet
        );
        addPermission(
            PermissionModules.Logistics,
            PermissionSubmodules.BillingSheet,
            PermissionKeys.CanReturnBillingSheet
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.StaffRequisition,
            PermissionKeys.CanReviewStaffRequisition
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.StaffRequisition,
            PermissionKeys.CanReturnStaffRequisition
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.OvertimeManagement,
            PermissionKeys.CanReviewOvertimeRequest
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.OvertimeManagement,
            PermissionKeys.CanReturnOvertimeRequest
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveManagement,
            PermissionKeys.CanReviewLeaveRequest
        );
        addPermission(
            PermissionModules.HumanResources,
            PermissionSubmodules.LeaveManagement,
            PermissionKeys.CanReturnLeaveRequest
        );

        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanReviewJobRequest
        );
        addPermission(
            PermissionModules.ServiceAndStoreProcurement,
            PermissionSubmodules.JobRequests,
            PermissionKeys.CanReturnJobRequest
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProductionOrders,
            PermissionKeys.CanReviewPackingList
        );
        addPermission(
            PermissionModules.FinishedGoodsWarehouse,
            PermissionSubmodules.ProductionOrders,
            PermissionKeys.CanReturnPackingList
        );

        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanCheckRawMaterialIssue
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanCheckPackagingMaterialIssue
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanReturnRawMaterialIssue
        );
        addPermission(
            PermissionModules.Warehouse,
            PermissionSubmodules.IssueStockRequisitions,
            PermissionKeys.CanReturnPackagingMaterialIssue
        );

        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Own EHS Work", PermissionKeys.CanReportIncident);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Own EHS Work", PermissionKeys.CanReportObservation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Own EHS Work", PermissionKeys.CanViewOwnEhsWork);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Own EHS Work", PermissionKeys.CanAddEhsFile);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Own EHS Work", PermissionKeys.CanViewEhsFile);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Own EHS Work", PermissionKeys.CanRemoveEhsFile);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanViewAllIncidents);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanViewTeamIncidents);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanEditIncident);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanCancelIncident);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanRequestIncidentClosure);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanCloseIncident);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanReopenIncident);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanPrintIncident);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanViewInjuryDetails);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanEditInjuryDetails);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanRecordIncident);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanViewIncidentCosts);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanCreateIncidentCost);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanEditIncidentCost);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Incidents", PermissionKeys.CanDeleteIncidentCost);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanViewAllObservations);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanViewTeamObservations);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanEditObservation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanRecordObservation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanCancelObservation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanRequestObservationClosure);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanCloseObservation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanReopenObservation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Observations", PermissionKeys.CanPrintObservation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanViewAllEhsInspections);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanViewTeamEhsInspections);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanCreateEhsInspection);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanEditEhsInspection);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanCancelEhsInspection);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanReturnEhsInspection);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanRequestEhsInspectionClosure);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanCloseEhsInspection);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanReopenEhsInspection);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Inspections", PermissionKeys.CanPrintEhsInspection);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanViewAllEhsAudits);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanViewTeamEhsAudits);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanCreateEhsAudit);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanEditEhsAudit);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanCancelEhsAudit);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanReturnEhsAudit);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanRequestEhsAuditClosure);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanCloseEhsAudit);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanReopenEhsAudit);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Audits", PermissionKeys.CanPrintEhsAudit);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanViewEhsRegulations);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanCreateEhsRegulation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanEditEhsRegulation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanDeleteEhsRegulation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanAssessEhsRegulation);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanViewEhsLicences);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanCreateEhsLicence);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanEditEhsLicence);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanDeleteEhsLicence);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanRenewEhsLicence);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Compliance", PermissionKeys.CanWithdrawEhsLicenceTerm);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Safety Certificates", PermissionKeys.CanViewSafetyCertificates);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Safety Certificates", PermissionKeys.CanRecordSafetyCertificate);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "Safety Certificates", PermissionKeys.CanWithdrawSafetyCertificate);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Findings", PermissionKeys.CanCreateEhsFinding);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Findings", PermissionKeys.CanEditEhsFinding);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Findings", PermissionKeys.CanDeleteEhsFinding);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Actions", PermissionKeys.CanViewAllEhsActions);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Actions", PermissionKeys.CanViewTeamEhsActions);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Actions", PermissionKeys.CanCreateEhsAction);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Actions", PermissionKeys.CanEditEhsAction);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Actions", PermissionKeys.CanCloseEhsAction);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Actions", PermissionKeys.CanCancelEhsAction);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanViewEhsChecklists);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanCreateEhsChecklist);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanEditEhsChecklist);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanDeleteEhsChecklist);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanViewEhsLists);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanCreateEhsListItem);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanEditEhsListItem);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanDeleteEhsListItem);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanViewEhsRules);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Setup", PermissionKeys.CanEditEhsRules);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Hours Worked", PermissionKeys.CanViewEhsHours);
        addPermission(PermissionModules.EnvironmentHealthAndSafety, "EHS Hours Worked", PermissionKeys.CanRecordEhsHours);

        permissions.AddRange(FullProcedurePermissionCatalog.Generate());
        permissions.AddRange(QcWorksheetPermissionCatalog.Generate());
        return permissions;
    }
}
