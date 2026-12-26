using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Notifications;

public class NotificationDto
{
    public Guid Id { get; set; }
    public string Message { get; set; }
    public NotificationType Type { get; set; }
    public Guid? ShipmentDocumentId { get; set; }
    public string RelatedEntityType { get; set; }
    public Guid? RelatedEntityId { get; set; }
    public string RelatedEntityCode { get; set; }
    public string RelatedEntityName { get; set; }
    public string RelatedEntityStatus { get; set; }
    public string RelatedEntityPriority { get; set; }
    public List<UserDto> Recipients { get; set; } = [];
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}

public enum NotificationType
{
    ProductionStageChanged = 0,
    ShiftAssigned = 1,
    ShipmentArrived = 2,
    MaterialAboveMaxStock = 3,
    MaterialBelowMinStock = 4,
    MaterialReachedReorderLevel = 5,
    StockRequisitionCreated = 6,
    PartialRequisitionCreated = 7,
    PartialRequestProduction = 8,
    OvertimeRequest = 9,
    LeaveRequest = 10,
    StaffRequest = 11,
    AuditLogEvent = 12,
    BmrBprRequested = 13,
    BmrBprApproved = 14,
    ExpiredMaterial = 15,
    TicketCreated = 16,
    TicketAssigned = 17,
    TicketStatusChanged = 18,
    TicketCommentAdded = 19,
    JobRequestAssigned = 20,
    CertificateChangeRequested = 21,
    PayrollApproval = 22,
    ShiftRosterApproval = 23,
    ShiftSwapApproval = 24,
    StaffTraining = 25,
    StepException = 26,
    ShiftHandover = 27,
    EmploymentContract = 28,
    Leaver = 29,
    ApprovalRejected = 30,
    ReviewRequested = 31,
    ReviewReturned = 32,
    RndTestWaiting = 33,
    RndDraftWaiting = 34,
    RndWorkAnswered = 35,
    ApprovalRouted = 36,
    ProductAtrNeeded = 37,
    EmployeeDetailChange = 38,
    OwnDetailChangeDecided = 39,
    StaffLoan = 40,
    OwnStaffLoan = 41,
    MedicalCheckDue = 42,
    OwnMedicalCheckDue = 43,
    StaffAdvanceDue = 100,
    EhsIncidentReported = 200,
    EhsObservationReported = 201,
    EhsActionAssigned = 202,
    EhsActionReturned = 203,
    EhsActionDue = 204,
    EhsInspectionAssigned = 205,
    EhsInspectionReturned = 206,
    EhsInspectionDue = 207,
    EhsAuditAssigned = 208,
    EhsAuditReturned = 209,
    EhsAuditDue = 210,
    EhsLicenceEnding = 211,
    EhsRegulationCheckDue = 212,
}
