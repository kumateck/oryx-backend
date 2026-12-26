using System.Collections.Concurrent;
using APP.Claims;
using APP.IRepository;
using APP.Repository;
using APP.Repository.QcWorksheets;
using APP.Services;
using APP.Services.QcWorksheets;
using APP.Services.QcWorksheets.WorksheetDocxImport;
using APP.Services.QcWorksheets.WorksheetDocxImport.AiExtraction;
using APP.Services.Background;
using APP.Services.Email;
using APP.Services.Formulas;
using APP.Services.JobRequests;
using APP.Services.Message;
using APP.Services.NotificationService;
using APP.Services.OnlyOffice;
using APP.Services.Pdf;
using APP.Services.ProductionActivityStepEventPublisher;
using APP.Services.Storage;
using APP.Services.StpDocuments;
using APP.Services.Token;
using DinkToPdf;
using DinkToPdf.Contracts;
using DOMAIN.Entities.ActivityLogs;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using MassTransit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SHARED.Provider;
using SHARED.Services.Identity;
using StackExchange.Redis;

namespace APP;

public static class DependencyInjection
{
    public static void AddTransientServices(this IServiceCollection services)
    {
    }

    public static void AddInfrastructure(this IServiceCollection services)
    {
        //add mass transit
        var rabbitHost = Environment.GetEnvironmentVariable("RABBITMQ_HOST");
        var rabbitUserName = Environment.GetEnvironmentVariable("RABBITMQ_DEFAULT_USER");
        var rabbitPassword = Environment.GetEnvironmentVariable("RABBITMQ_DEFAULT_PASS");

        services.AddMassTransit(configure =>
        {
            configure.SetKebabCaseEndpointNameFormatter();

            configure.UsingRabbitMq((context, cfg) =>
            {
                cfg.Host(rabbitHost ?? throw new ArgumentException("Invalid rabbit host name"), h =>
                {
                    h.Username(rabbitUserName ?? throw new ArgumentException("Invalid rabbit username"));
                    h.Password(rabbitPassword ?? throw new ArgumentException("Invalid rabbit password"));
                });

                cfg.ReceiveEndpoint("push_notification_queue", e =>
                {
                    e.UseMessageRetry(r => r.Interval(3, TimeSpan.FromSeconds(5)));
                    e.UseMessageRetry(r =>
                    {
                        r.Immediate(5);
                    });
                });
                // No .NET consumer is attached to this queue - it exists purely so
                // RabbitMQ provisions the exchange the frontend's server.mjs binds to
                // for live production-board updates, same as push_notification_queue.
                cfg.ReceiveEndpoint("production_activity_board_queue", e =>
                {
                    e.UseMessageRetry(r => r.Interval(3, TimeSpan.FromSeconds(5)));
                    e.UseMessageRetry(r =>
                    {
                        r.Immediate(5);
                    });
                });
                cfg.ConfigureEndpoints(context);
            });
        });
    }

    public static void AddScopedServices(this IServiceCollection services)
    {
        services.AddScoped<IAuthRepository, AuthRepository>();
        services.AddScoped<IUserPasswordAdminRepository, UserPasswordAdminRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IBoMRepository, BoMRepository>();
        services.AddScoped<ICollectionRepository, CollectionRepository>();
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IStockMigrationRepository, StockMigrationRepository>();
        services.AddScoped<IProductionScheduleRepository, ProductionScheduleRepository>();
        services.AddScoped<IssuedBmrRepository>();
        services.AddScoped<MaterialDisposalRepository>();
        services.AddScoped<UpcomingBatchIssueRepository>();
        services.AddScoped<SpecificationPrintRepository>();
        services.AddScoped<IWorkOrderRepository, WorkOrderRepository>();
        services.AddScoped<IConfigurationRepository, ConfigurationRepository>();
        services.AddScoped<IMaterialRepository, MaterialRepository>();
        services.AddScoped<APP.Services.Materials.WhitePlaceboService>();
        services.AddScoped<APP.Services.ApprovedVendorLists.ApprovedVendorListService>();
        services.AddScoped<APP.Services.StpRevisions.StpRevisionService>();
        services.AddScoped<APP.Services.StpRevisions.StpTestLinkService>();
        services.AddScoped<APP.Services.Costing.CostingPriceListService>();
        services.AddScoped<APP.Services.Costing.LandedCostService>();
        services.AddScoped<APP.Services.Inventory.ExpiryRisk>();
        services.AddScoped<APP.Services.Production.Reports.ProductionReportSource>();
        services.AddScoped<APP.Services.Production.Reports.BatchYieldReport>();
        services.AddScoped<APP.Services.Production.Reports.PlannedOutputReport>();
        services.AddScoped<APP.Services.Production.Reports.PackagingUseReport>();
        services.AddScoped<APP.Services.Production.Reports.BatchTimeReport>();
        services.AddScoped<APP.Services.Costing.CreditNoteService>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceLedgerSetupService>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceCompanySetupService>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceEvents>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePostingRules>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePractice>();
        services.AddHostedService<APP.Services.FinanceLedger.FinanceEventWorker>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceLedgerService>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceStatements>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceOpenItems>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceParties>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceStockValues>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceProductionRates>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceCostCentres>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBudgets>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBudgetFigures>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBudgetControl>();
        services.AddScoped<APP.Services.FinanceLedger.IFinanceSettingSource, APP.Services.FinanceLedger.FinanceBudgetSettings>();
        APP.Services.FinanceLedger.FinanceCloseChecks.Add(services);
        services.AddScoped<APP.Services.FinanceLedger.FinanceTaxCodes>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceTaxes>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceTaxReturns>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceTaxReports>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceIncomeTax>();
        services.AddSingleton<APP.Services.FinanceLedger.IFinanceTaxInvoiceSender, APP.Services.FinanceLedger.NoFinanceTaxInvoiceSender>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBankAccounts>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePartyBankDetails>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePaymentRuns>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePayments>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceReceipts>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePaymentSetup>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBankStatements>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBankMatching>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBankReconciliations>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceCashPosition>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceExpenses>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceExpenseSetup>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceExpenseViews>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceExpenseReceipts>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePettyCash>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceProjects>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePrepaidCosts>();
        services.AddHostedService<APP.Services.FinanceLedger.FinanceExpenseWorker>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceAssets>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceAssetRules>();
        services.AddScoped<APP.Services.FinanceLedger.IFinanceAssetAmount, APP.Services.FinanceLedger.FinanceExpenseAssetAmount>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceAssetChanges>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceAssetRuns>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceAssetCounts>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceAssetReports>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceAssetTax>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceLeases>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePayrolls>();
        services.AddScoped<APP.Services.FinanceLedger.FinancePayrollSetup>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceStaffProvisions>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceLabourCosts>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceDailyWork>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceDailyReader>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceDailyChecks>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBatchHoursService>();
        services.AddScoped<APP.Services.FinanceLedger.IFinanceCloseCheck, APP.Services.FinanceLedger.DailyRecordsRead>();
        services.AddScoped<APP.Services.FinanceLedger.IFinanceSettingSource, APP.Services.FinanceLedger.FinanceDailySettings>();
        services.AddHostedService<APP.Services.FinanceLedger.FinanceDailyWorker>();
        APP.Services.FinanceLedger.FinanceCreditWork.Add(services);
        services.AddScoped<APP.Services.FinanceLedger.FinanceTrace>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceBatchProfit>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceGroups>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceGroupAccounts>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceDealings>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceGroupGoods>();
        services.AddScoped<APP.Services.FinanceLedger.FinanceGroupReports>();
        APP.Services.FinanceLedger.FinanceFundingChecks.Add(services);
        services.AddScoped<APP.Services.FinanceLedger.FinanceRebates>().AddScoped<APP.Services.FinanceLedger.IFinanceCloseCheck, APP.Services.FinanceLedger.RebatesRecorded>()
            .AddScoped<APP.Services.FinanceLedger.IFinanceSettingSource, APP.Services.FinanceLedger.FinanceRebateSettings>();
        services.AddScoped<APP.Services.CommercialTransactions.CommercialTransactionService>();
        services.AddScoped<APP.Services.Crm.CrmQuotationService>();
        services.AddScoped<APP.Services.Crm.CrmProductionOrders>();
        services.AddScoped<APP.Services.FinishedGoods.PackingListRequests>();
        services.AddScoped<APP.Services.Shipping.ShippingService>();
        services.AddScoped<APP.Services.FinishedGoods.FinishedGoodsRepackagings>();
        services.AddScoped<APP.Services.FinishedGoods.FinishedGoodsExceptions>();
        services.AddScoped<APP.Services.FinishedGoods.CustomerStockTransfers>();
        services.AddScoped<APP.Services.Production.IssuedMaterialRepairService>();
        services.AddScoped<APP.Services.Production.StockRequisitionMaterialChoiceService>();
        services.AddScoped<APP.Services.Production.ProductionUnstartService>();
        services.AddScoped<APP.Services.Production.UnstartLeftoverRepairService>();
        services.AddScoped<APP.Services.Production.UnstartReservationRepairService>();
        services.AddScoped<APP.Services.Production.ReservationRepairService>();
        services.AddScoped<APP.Services.Materials.MaterialPurchaseUnitsReader>();
        services.AddScoped<IRequisitionRepository, RequisitionRepository>();
        services.AddScoped<IApprovalRepository, ApprovalRepository>();
        services.AddScoped<APP.Services.Approvals.ApprovalRoutingQuery>();
        services.AddScoped<APP.Services.Approvals.IApprovalDelegationService, APP.Services.Approvals.ApprovalDelegationService>();
        services.AddScoped<IProcurementRepository, ProcurementRepository>();
        services.AddScoped<APP.Services.Reviews.IDocumentReviewService, APP.Services.Reviews.DocumentReviewService>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<ISupplierRelationshipRepository, SupplierRelationshipRepository>();
        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<IWarehouseRepository, WarehouseRepository>();
        services.AddScoped<IFileRepository, FileRepository>();
        services.AddScoped<IFormRepository, FormRepository>();
        services.AddScoped<APP.Services.Forms.TestCorrectionService>();
        services.AddScoped<APP.Services.Forms.PendingCertificateService>();
        services.AddScoped<APP.Services.Forms.ProductAssayReportingService>();
        services.AddScoped<APP.Services.Forms.Microbial.SpecificationMicrobialLimitService>();
        services.AddScoped<APP.Services.SpecificationLimits.FormSectionLimitService>();
        services.AddScoped<APP.Services.SpecificationLimits.SpecificationLimitService>();
        services.AddScoped<APP.Services.Forms.CoaReporting.SpecificationCoaReportingService>();
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IDesignationRepository, DesignationRepository>();
        services.AddScoped<ILeaveEntitlementRepository, LeaveEntitlementRepository>();
        services.AddScoped<ILeaveBalanceRepository, LeaveBalanceRepository>();
        services.AddScoped<ILeaveTypeRepository, LeaveTypeRepository>();
        services.AddScoped<ILeaveRequestRepository, LeaveRequestRepository>();
        services.AddScoped<IShiftTypeRepository, ShiftTypeRepository>();
        services.AddScoped<IShiftScheduleRepository, ShiftScheduleRepository>();
        services.AddScoped<IShiftCategoryRepository, ShiftCategoryRepository>();
        services.AddScoped<IWorkingHoursPolicyRepository, WorkingHoursPolicyRepository>();
        services.AddScoped<IShiftPatternRepository, ShiftPatternRepository>();
        services.AddScoped<IShiftCrewRepository, ShiftCrewRepository>();
        services.AddScoped<IShiftSwapRepository, ShiftSwapRepository>();
        services.AddScoped<ITrainingRepository, TrainingRepository>();
        services.AddScoped<IStaffingNeedRepository, StaffingNeedRepository>();
        services.AddScoped<IStepSigningRepository, StepSigningRepository>();
        services.AddScoped<IShiftHandoverRepository, ShiftHandoverRepository>();
        services.AddScoped<IEmploymentContractRepository, EmploymentContractRepository>();
        services.AddScoped<ILeaverRepository, LeaverRepository>();
        services.AddScoped<IRecruitmentRepository, RecruitmentRepository>();
        services.AddScoped<IStaffCaseRepository, StaffCaseRepository>();
        services.AddScoped<APP.Services.Ehs.EhsSetup>();
        services.AddScoped<APP.Services.Ehs.EhsFiles>();
        services.AddScoped<APP.Services.Ehs.EhsReports>();
        services.AddScoped<APP.Services.Ehs.EhsReportViews>();
        services.AddScoped<APP.Services.Ehs.EhsOverview>();
        services.AddScoped<APP.Services.Ehs.EhsPrints>();
        services.AddScoped<APP.Services.Ehs.EhsHoursBook>();
        services.AddScoped<APP.Services.Kpis.FinancialKpis>();
        services.AddScoped<APP.Services.Kpis.EhsKpis>();
        services.AddScoped<APP.Services.Kpis.GlobalKpis>();
        services.AddScoped<APP.Services.Kpis.ProductProfitability>();
        services.AddScoped<APP.Services.Ehs.EhsFindings>();
        services.AddScoped<APP.Services.Ehs.EhsActions>();
        services.AddScoped<APP.Services.Ehs.EhsActionViews>();
        services.AddScoped<APP.Services.Ehs.EhsChecklists>();
        services.AddScoped<APP.Services.Ehs.EhsRegulations>();
        services.AddScoped<APP.Services.Ehs.EhsLicences>();
        services.AddScoped<APP.Services.Ehs.EhsComplianceViews>();
        services.AddScoped<APP.Services.Ehs.EhsInspections>();
        services.AddScoped<APP.Services.Ehs.EhsInspectionViews>();
        services.AddScoped<APP.Services.Ehs.EhsCertificates>();
        services.AddScoped<IShiftRosterRulesRepository, ShiftRosterRulesRepository>();
        services.AddScoped<ICompanyWorkingDaysRepository, CompanyWorkingDaysRepository>();
        services.AddScoped<IHolidayRepository, HolidayRepository>();
        services.AddScoped<ICountryRepository, CountryRepository>();
        services.AddScoped<IOvertimeRequestRepository, OvertimeRequestRepository>();
        services.AddScoped<IMaterialStandardTestProcedureRepository, MaterialStandardTestProcedureRepository>();
        services.AddScoped<IProductStandardTestProcedureRepository, ProductStandardTestProcedureRepository>();
        services.AddScoped<IMaterialAnalyticalRawDataRepository, MaterialAnalyticalRawDataRepository>();
        services.AddScoped<IProductAnalyticalRawDataRepository, ProductAnalyticalRawDataRepository>();
        services.AddScoped<IAnalyticalTestRequestRepository, AnalyticalTestRequestRepository>();
        services.AddScoped<IOosInvestigationRepository, OosInvestigationRepository>();
        services.AddScoped<IQualityAuditRepository, QualityAuditRepository>();
        services.AddScoped<IInstrumentRepository, InstrumentRepository>();
        services.AddScoped<IRndProjectRepository, RndProjectRepository>();
        services.AddScoped<IRndFormulationRepository, RndFormulationRepository>();
        services.AddScoped<IRndTrialBatchRepository, RndTrialBatchRepository>();
        services.AddScoped<IRndTrialService, APP.Services.Rnd.RndTrialService>();
        services.AddScoped<IRndTestRequestService, APP.Services.Rnd.RndTestRequestService>();
        services.AddScoped<IRndDocumentService, APP.Services.Rnd.RndDocumentService>();
        services.AddScoped<IRndDossierService, APP.Services.Rnd.RndDossierService>();
        services.AddScoped<IRndDeviationService, APP.Services.Rnd.RndDeviationService>();
        services.AddScoped<IRndMaterialService, APP.Services.Rnd.RndMaterialService>();
        services.AddScoped<IRndStabilityService, APP.Services.Rnd.RndStabilityService>();
        services.AddScoped<IRndTransferService, APP.Services.Rnd.RndTransferService>();
        services.AddScoped<IRndAnalyticalMethodRepository, RndAnalyticalMethodRepository>();
        services.AddScoped<IStaffRequisitionRepository, StaffRequisitionRepository>();
        services.AddScoped<IPayrollCalculationService, PayrollCalculationService>();
        services.AddScoped<IPayrollRepository, PayrollRepository>();
        services.AddScoped<IPerformanceRepository, PerformanceRepository>();
        services.AddScoped<IAttendanceRepository, AttendanceRepository>();
        services.AddScoped<IEmployeeDetailChangeRepository, EmployeeDetailChangeRepository>();
        services.AddScoped<IStaffLoanRepository, StaffLoanRepository>();
        services.AddScoped<IMedicalCheckRepository, MedicalCheckRepository>();
        services.AddScoped<IPermissionRepository, PermissionRepository>();
        services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        services.AddScoped<IAlertRepository, AlertRepository>();
        services.AddScoped<IProductSamplingRepository, ProductSamplingRepository>();
        services.AddScoped<IMaterialSamplingRepository, MaterialSamplingRepository>();
        services.AddScoped<IMaterialSpecificationRepository, MaterialSpecificationRepository>();
        services.AddScoped<IProductSpecificationRepository, ProductSpecificationRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<ICostingRepository, CostingRepository>();
        services.AddScoped<IProductionOrderRepository, ProductionOrderRepository>();
        services.AddScoped<IServiceRepository, ServiceRepository>();
        services.AddScoped<IItemRepository, ItemRepository>();
        services.AddScoped<IServiceProviderRepository, ServiceProviderRepository>();
        services.AddScoped<IVendorRepository, VendorRepository>();
        services.AddScoped<IItemStockRequisitionRepository, ItemStockRequisitionRepository>();
        services.AddScoped<IInventoryProcurementRepository, InventoryProcurementRepository>();
        services.AddScoped<IItemInventoryTransactionRepository, ItemInventoryTransactionRepository>();
        services.AddScoped<IDamagedStocksRepository, DamagedStocksRepository>();
        services.AddScoped<IRecoverableItemReportRepository, RecoverableItemReportRepository>();
        services.AddScoped<IJobRequestAssignmentNotifier, JobRequestAssignmentNotifier>();
        services.AddScoped<IJobRequestRepository, JobRequestRepository>();
        services.AddScoped<ITicketRepository, TicketRepository>();
        services.AddScoped<IJobExecutionRepository, JobExecutionRepository>();
        services.AddScoped<IJobOrderRepository, JobOrderRepository>();
        services.AddScoped<IServiceQuotationRepository, ServiceQuotationRepository>();
        services.AddScoped<IServiceProformaInvoiceRepository, ServiceProformaInvoiceRepository>();
        services.AddScoped<IServiceMemoRepository, ServiceMemoRepository>();
        services.AddScoped<IVerificationRepository, VerificationRepository>();
        services.AddScoped<IItemGrnRepository, ItemGrnRepository>();
        services.AddScoped<IStockAdjustmentRepository, StockAdjustmentRepository>();
        services.AddScoped<IStpDocumentRepository, StpDocumentRepository>();

        // Rebuilt QC module (additive; coexists with the live Material/Product/Packaging QC path).
        services.AddScoped<IQcReauthContext, QcReauthContext>();
        services.AddScoped<IQcSignatureService, QcSignatureService>();
        services.AddScoped<IStpDocxImportService, StpDocxImportService>();
        services.AddScoped<IWorksheetImportCatalogLoader, WorksheetImportCatalogLoader>();
        services.AddScoped<IWorksheetDocxImportService, WorksheetDocxImportService>();

        // Build brief 10/11 — the AI fallback extractor, now routed by active provider rather
        // than hard-wired to Anthropic. Both providers' HttpClients stay named ("AnthropicClient",
        // "OpenAiClient") for build brief 11's AiWorksheetExtractorFactory to fetch by name at
        // dispatch time, with the key/model resolved fresh from the DB on every call — never a
        // redeploy-only settings singleton. AnthropicWorksheetExtractor/OpenAiWorksheetExtractor
        // are intentionally not resolved from the container as IAiWorksheetExtractor themselves;
        // AiWorksheetExtractorRouter is the only IAiWorksheetExtractor registered, matching
        // IWorksheetDocxImportService's unchanged constructor dependency.
        services.AddHttpClient("AnthropicClient", client =>
        {
            client.BaseAddress = new Uri("https://api.anthropic.com/");
            client.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddHttpClient("OpenAiClient", client =>
        {
            client.BaseAddress = new Uri("https://api.openai.com/");
            client.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddScoped<IAiWorksheetExtractorFactory, AiWorksheetExtractorFactory>();
        services.AddScoped<IAiWorksheetExtractor, AiWorksheetExtractorRouter>();

        // Build brief 11 — provider/key management, backing AiWorksheetExtractorRouter above.
        services.AddScoped<IAiExtractionSettingsService, AiExtractionSettingsService>();

        services.AddScoped<IStandardTestProcedureRepository, StandardTestProcedureRepository>();
        services.AddScoped<IWorksheetTemplateRepository, WorksheetTemplateRepository>();
        services.AddScoped<ISpecificationRepository, SpecificationRepository>();
        services.AddScoped<ISamplingPointGroupRepository, SamplingPointGroupRepository>();
        services.AddScoped<ISpecificationProposalRepository, SpecificationProposalRepository>();
        services.AddScoped<ITestRequestRepository, TestRequestRepository>();
        services.AddScoped<IWorksheetInstanceRepository, WorksheetInstanceRepository>();
        services.AddScoped<IQcApprovalRepository, QcApprovalRepository>();

        // Milestone 4 — the formal OOS/OOT workflow. Detection is its own service rather than
        // part of the worksheet repository: submitting a result and judging it against a
        // Specification are separate concerns, and the judging half has to be testable alone.
        services.AddScoped<IQcOosDetectionService, QcOosDetectionService>();
        services.AddScoped<IOosCaseRepository, OosCaseRepository>();

        // Milestone 5 — certificates. Generation is a service rather than part of the repository
        // because it is a system trigger with two callers (a worksheet reaching Reviewed, and an
        // OOS case closing), while the repository serves only the two user actions.
        services.AddScoped<IQcCoaGenerationService, QcCoaGenerationService>();
        services.AddScoped<ICoaRepository, CoaRepository>();

        // Milestone 6 — scheduled routine testing and water validity windows. The due-date scan
        // and the water-period scaffolding are services rather than repository methods for the
        // same reason certificate generation is: both are system triggers hanging off something
        // other than a user action (a nightly clock, a certificate issuance), and both have to be
        // testable without that trigger.
        services.AddScoped<ISamplingPointRepository, SamplingPointRepository>();
        services.AddScoped<IMonitoringProgramRepository, MonitoringProgramRepository>();
        services.AddScoped<IQcMonitoringScanService, QcMonitoringScanService>();
        services.AddScoped<IQcWaterQualityPeriodService, QcWaterQualityPeriodService>();
        services.AddScoped<IWaterQualityRepository, APP.Repository.WaterQualityRepository>();
        services.AddScoped<IQcWaterQualityRepository, APP.Repository.QcWorksheets.WaterQualityRepository>();

        services.AddScoped<IStpDocumentAccessService, StpDocumentAccessService>();
        services.AddSingleton(_ => OnlyOfficeSettings.Load());
        services.AddScoped<IOnlyOfficeConfigService, OnlyOfficeConfigService>();
        services.AddScoped<IFormulaMigrationInventoryService, FormulaMigrationInventoryService>();
        services.AddScoped<IFormulaMigrationEvidenceService, FormulaMigrationEvidenceService>();
        services.AddScoped<IFormulaMigrationApplyService, FormulaMigrationApplyService>();
        services.AddScoped<IFormulaDefinitionService, FormulaDefinitionService>();
        services.AddScoped<QuestionFormulaRepairService>();
        services.AddScoped<APP.Services.Forms.TemplateRepairService>();
        services.AddScoped<IFormulaResponseRuntimeService, FormulaResponseRuntimeService>();
        services.AddScoped<IFormulaSubmissionService, FormulaSubmissionService>();
        services.AddScoped<IFormRevisionService, FormRevisionService>();
        services.AddFormulaCalculationClient();
        services.AddHttpClient();

        services.AddScoped<IBlobStorageService, BlobStorageService>();
        services.AddScoped<IJwtService, JwtService>();
        services.AddScoped<ITenantProvider, TenantProvider>();
        services.AddScoped<IEmailService, EmailService>();
        services.AddScoped<IPdfService, PdfService>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IBackgroundWorkerService, BackgroundWorkerService>();
        services.AddScoped<IActivityLogRepository, ActivityLogRepository>();
        services.AddScoped<IMessagingService, MessagingService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationDeliveryEffects, NotificationDeliveryEffects>();
        services.AddScoped<NotificationDeliveryDispatcher>();
        services.AddScoped<AlertRequestStager>();
        services.AddScoped<AlertRequestDispatcher>();
        services.AddHostedService<NotificationDeliveryWorker>();
        services.AddHostedService<NotificationEmailWorker>();
        services.AddScoped<IProductionActivityStepEventPublisher, ProductionActivityStepEventPublisher>();
        services.AddHostedService<ServiceExpiryService>();
        services.AddHostedService<MaterialStockService>();
        services.AddHostedService<MaterialBatchExpiryService>();
        services.AddScoped<APP.Services.Materials.IMaterialRetestService, APP.Services.Materials.MaterialRetestService>();
        services.AddScoped<APP.Services.QcWorksheets.IResponseReworkService, APP.Services.QcWorksheets.ResponseReworkService>();
        services.AddHostedService<MaterialRetestScanBackgroundService>();
        services.AddScoped<APP.Services.Hr.HrDailyJobs>();
        services.AddHostedService<HrDailyJobsService>();
        services.AddScoped<APP.Services.Ehs.EhsReminders>();
        services.AddHostedService<EhsRemindersService>();
        services.AddHostedService<WaterStockMaintenanceService>();

        // Milestone 6 — the daily QC monitoring due-date scan. A plain BackgroundService on a
        // 24-hour delay, matching every other scheduled job above; no scheduler package is
        // introduced for one sweep.
        services.AddHostedService<QcMonitoringScanBackgroundService>();
    }

    public static void AddSingletonServices(this IServiceCollection services)
    {
        var redisConnectionString = Environment.GetEnvironmentVariable("redisConnectionString") ?? "localhost:6380,abortConnect=false";
        services.AddSingleton<IConnectionMultiplexer>(_ =>
            ConnectionMultiplexer.Connect(redisConnectionString));
        services.AddSingleton(sp =>
            sp.GetRequiredService<IConnectionMultiplexer>().GetDatabase());
        services.AddSingleton(typeof(IConverter), new SynchronizedConverter(new PdfTools()));
        services.AddSingleton<MongoDbContext>();
        services.AddHostedService<ConsumeBackgroundWorkerService>();
        services.AddSingleton<ConcurrentQueue<CreateActivityLog>>();
        services.AddSingleton<ConcurrentQueue<PrevStateCaptureRequest>>();
        services.AddSingleton<ConcurrentQueue<(string message, NotificationType type, Guid? departmentId, List<User> users)>>();
    }
}
