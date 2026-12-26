using DOMAIN.Entities.Notifications;

namespace APP.Utils;

public class NotificationUtils
{
    public static IEnumerable<NotificationType> CongigurableNotifications()
    {
        return
        [
            NotificationType.OvertimeRequest,
            NotificationType.LeaveRequest,
            NotificationType.StaffRequest,
            NotificationType.PayrollApproval,
            NotificationType.ShiftRosterApproval,
            NotificationType.ShiftSwapApproval,
            NotificationType.StaffTraining,
            NotificationType.StepException,
            NotificationType.ShiftHandover,
            NotificationType.EmploymentContract,
            NotificationType.Leaver,
            NotificationType.EmployeeDetailChange,
            NotificationType.OwnDetailChangeDecided,
            NotificationType.StaffLoan,
            NotificationType.OwnStaffLoan,
            NotificationType.MedicalCheckDue,
            NotificationType.OwnMedicalCheckDue,
            NotificationType.ApprovalRejected,
            NotificationType.ReviewRequested,
            NotificationType.ReviewReturned,
            NotificationType.RndTestWaiting,
            NotificationType.RndDraftWaiting,
            NotificationType.RndWorkAnswered,
            NotificationType.ProductAtrNeeded,
            NotificationType.StaffAdvanceDue,
            NotificationType.EhsIncidentReported,
            NotificationType.EhsObservationReported,
            NotificationType.EhsActionAssigned,
            NotificationType.EhsActionReturned,
            NotificationType.EhsActionDue,
            NotificationType.EhsInspectionAssigned,
            NotificationType.EhsInspectionReturned,
            NotificationType.EhsInspectionDue,
            NotificationType.EhsAuditAssigned,
            NotificationType.EhsAuditReturned,
            NotificationType.EhsAuditDue,
            NotificationType.EhsLicenceEnding,
            NotificationType.EhsRegulationCheckDue,
            NotificationType.AuditLogEvent,
            NotificationType.BmrBprRequested,
            NotificationType.BmrBprApproved
        ];
    }

    public static IEnumerable<NotificationType> NonCongigurableNotifications()
    {
        return
        [

            NotificationType.ProductionStageChanged,
            NotificationType.ShiftAssigned,
            NotificationType.ShipmentArrived,
            NotificationType.MaterialAboveMaxStock,
            NotificationType.MaterialBelowMinStock,
            NotificationType.MaterialReachedReorderLevel,
            NotificationType.StockRequisitionCreated,
            NotificationType.PartialRequisitionCreated,
            NotificationType.PartialRequestProduction
        ];
    }
}

