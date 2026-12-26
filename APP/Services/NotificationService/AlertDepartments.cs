using APP.Repository;
using APP.Services.Ehs;
using DOMAIN.Entities.EmploymentContracts;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.EmployeeDetailChanges;
using DOMAIN.Entities.StaffLoans;
using DOMAIN.Entities.Leavers;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ShiftHandovers;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftSwaps;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.StaffTraining;
using DOMAIN.Entities.StepSigning;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.NotificationService;

/// <summary>
/// Which departments an alert is about, and so who may receive it. People in a production department receive
/// only their own department's alerts. Everybody else receives whatever their alert rules give them.
/// </summary>
public class AlertDepartments(ApplicationDbContext context)
{
    /// <summary>
    /// The people an alert rule may reach. When no department can be found, such as for a batch that is not in any
    /// warehouse, production people are left out, because the alert cannot be shown to be theirs.
    /// </summary>
    public async Task<Func<User, bool>> Audience(Guid? departmentId, string relatedType, Guid? relatedId)
    {
        var homes = new HashSet<Guid>();
        if (departmentId is { } known) homes.Add(known);
        else if (relatedId is { } id && Of(relatedType, id) is { } departments)
            homes = (await departments.Distinct().ToListAsync()).OfType<Guid>().ToHashSet();
        var production = await Production();
        return user => user.DepartmentId is not { } own || !production.Contains(own) || homes.Contains(own);
    }

    /// <summary>
    /// The same rule for alerts that choose people by permission instead of by an alert rule: whether a person may be
    /// told about something in the given department. It looks at where the person sits, never at the name of their role.
    /// </summary>
    public async Task<Func<User, Guid?, bool>> MayTell(CancellationToken token = default)
    {
        var production = await Production(token);
        return (user, departmentId) => user.DepartmentId is not { } own || !production.Contains(own) || own == departmentId;
    }

    private async Task<HashSet<Guid>> Production(CancellationToken token = default) =>
        (await context.Departments.Where(item => item.Type == DepartmentType.Production).Select(item => item.Id).ToListAsync(token)).ToHashSet();

    /// <summary>
    /// Alerts are sent in the background with no signed-in user, so filters on the caller's department are ignored.
    /// </summary>
    internal IQueryable<Guid?> Of(string type, Guid key) => type switch
    {
        nameof(BatchManufacturingRecord) => context.BatchManufacturingRecords.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.ProductionScheduleProduct.Product.DepartmentId),
        nameof(BatchPackagingRecord) => context.BatchPackagingRecords.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.ProductionScheduleProduct.Product.DepartmentId),
        nameof(ProductionActivityStep) => context.ProductionActivitySteps.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.ProductionActivity.ProductionScheduleProduct.Product.DepartmentId),
        nameof(StepException) => context.Set<StepException>().IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.ProductionActivityStep.ProductionActivity.ProductionScheduleProduct.Product.DepartmentId),
        nameof(LeaveRequest) => context.LeaveRequests.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.Employee.DepartmentId),
        nameof(OvertimeRequest) => context.OvertimeRequests.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => (Guid?)item.DepartmentId),
        nameof(StaffRequisition) => context.StaffRequisitions.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => (Guid?)item.DepartmentId),
        nameof(ShiftSchedule) => context.ShiftSchedules.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => (Guid?)item.DepartmentId),
        nameof(ShiftSwapRequest) => context.Set<ShiftSwapRequest>().IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => (Guid?)item.ShiftSchedule.DepartmentId),
        nameof(ShiftHandover) => context.Set<ShiftHandover>().IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => (Guid?)item.DepartmentId),
        nameof(TrainingRecord) => context.Set<TrainingRecord>().IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.Employee.DepartmentId),
        nameof(LeaverCase) => context.Set<LeaverCase>().IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.Employee.DepartmentId),
        nameof(EmployeeDetailChange) => context.EmployeeDetailChanges.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.Employee.DepartmentId),
        nameof(StaffLoan) => context.StaffLoans.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.Employee.DepartmentId),
        // Contract alerts carry the employee's id, because the contract itself may be missing.
        nameof(EmploymentContract) => context.Employees.IgnoreQueryFilters().Where(item => item.Id == key)
            .Select(item => item.DepartmentId),
        EhsAlerts.Incident or EhsAlerts.Observation => context.EhsReports.IgnoreQueryFilters().Where(item => item.Id == key).Select(item => item.DepartmentId),
        EhsAlerts.Action => context.EhsActions.IgnoreQueryFilters().Where(item => item.Id == key).Select(item => item.Report.DepartmentId),
        nameof(ShipmentDocument) => ShipmentDepartments(key),
        nameof(MaterialBatch) => StockDepartments(key),
        _ => null,
    };

    /// <summary>The departments that asked for the goods on a shipment. One shipment can serve several.</summary>
    private IQueryable<Guid?> ShipmentDepartments(Guid shipmentId)
    {
        var orders = context.ShipmentDocuments.IgnoreQueryFilters().Where(item => item.Id == shipmentId)
            .SelectMany(item => item.ShipmentInvoice.Items).Select(item => item.PurchaseOrderId);
        var sources = context.PurchaseOrders.IgnoreQueryFilters().Where(item => orders.Contains(item.Id)).Select(item => item.SourceRequisitionId);
        var requisitions = context.SourceRequisitionItems.IgnoreQueryFilters().Where(item => sources.Contains(item.SourceRequisitionId)).Select(item => item.RequisitionId);
        return context.Requisitions.IgnoreQueryFilters().Where(item => requisitions.Contains(item.Id)).Select(item => (Guid?)item.DepartmentId);
    }

    /// <summary>
    /// The departments whose warehouses hold a batch now, on a shelf or as stock already issued to them. This is how
    /// the expired materials page decides whose stock it is, so the alert and the page agree.
    /// </summary>
    private IQueryable<Guid?> StockDepartments(Guid batchId)
    {
        var holds = ProductionMaterialAllocator.UnissuedReservations(context).Select(item => item.Id);
        var shelves = context.ShelfMaterialBatches.IgnoreQueryFilters()
            .Where(item => item.MaterialBatchId == batchId && item.DeletedAt == null && item.Quantity > 0)
            .Select(item => item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse);
        var issued = context.Set<MaterialBatchReservedQuantity>().IgnoreQueryFilters()
            .Where(item => item.MaterialBatchId == batchId && item.DeletedAt == null && item.ReleasedAt == null && item.Quantity > 0 && !holds.Contains(item.Id))
            .Select(item => item.Warehouse);
        return shelves.Where(item => item.DeletedAt == null).Select(item => item.DepartmentId)
            .Concat(issued.Where(item => item.DeletedAt == null).Select(item => item.DepartmentId));
    }
}
