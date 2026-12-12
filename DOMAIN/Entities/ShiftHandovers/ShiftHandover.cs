using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftTypes;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.ShiftHandovers;

public enum ShiftHandoverStatus
{
    Draft = 0,
    /// <summary>Signed by the shift that is leaving. It can no longer be changed.</summary>
    HandedOver = 1,
    /// <summary>Signed by someone else on the shift that is coming in.</summary>
    Received = 2
}

/// <summary>What one shift leaves for the next on a line: work done, problems and the batches still open.</summary>
public class ShiftHandover : BaseEntity
{
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; }

    /// <summary>The line or room.</summary>
    public Guid ShiftCategoryId { get; set; }
    public ShiftCategory ShiftCategory { get; set; }

    /// <summary>The day the outgoing shift started.</summary>
    public DateTime Date { get; set; }
    public Guid OutgoingShiftTypeId { get; set; }
    public ShiftType OutgoingShiftType { get; set; }
    public Guid IncomingShiftTypeId { get; set; }
    public ShiftType IncomingShiftType { get; set; }

    [StringLength(4000)] public string WorkDone { get; set; }
    [StringLength(4000)] public string Problems { get; set; }
    [StringLength(4000)] public string Equipment { get; set; }
    [StringLength(4000)] public string Safety { get; set; }
    public List<ShiftHandoverBatch> Batches { get; set; } = [];

    public ShiftHandoverStatus Status { get; set; }
    public Guid? HandedOverById { get; set; }
    public User HandedOverBy { get; set; }
    public DateTime? HandedOverAt { get; set; }
    public Guid? ReceivedById { get; set; }
    public User ReceivedBy { get; set; }
    public DateTime? ReceivedAt { get; set; }
    [StringLength(2000)] public string ReceivedComment { get; set; }
}

public class ShiftHandoverBatch
{
    public Guid Id { get; set; }
    public Guid ShiftHandoverId { get; set; }
    public ShiftHandover ShiftHandover { get; set; }
    public Guid ProductionActivityId { get; set; }
    public ProductionActivity ProductionActivity { get; set; }

    /// <summary>The step the batch was on when the note was saved, so the record reads the same later.</summary>
    [StringLength(255)] public string StepName { get; set; }
    [StringLength(2000)] public string Note { get; set; }
}

public class SaveShiftHandoverRequest
{
    public Guid DepartmentId { get; set; }
    public Guid ShiftCategoryId { get; set; }
    public DateTime Date { get; set; }
    public Guid OutgoingShiftTypeId { get; set; }
    public Guid IncomingShiftTypeId { get; set; }
    public string WorkDone { get; set; }
    public string Problems { get; set; }
    public string Equipment { get; set; }
    public string Safety { get; set; }
    public List<SaveHandoverBatchRequest> Batches { get; set; } = [];
}

public class SaveHandoverBatchRequest
{
    public Guid ProductionActivityId { get; set; }
    public string Note { get; set; }
}

public class ReceiveShiftHandoverRequest
{
    public string Comment { get; set; }
}

public class ShiftHandoverListDto
{
    public Guid Id { get; set; }
    public string DepartmentName { get; set; }
    public string LineName { get; set; }
    public DateTime Date { get; set; }
    public string OutgoingShift { get; set; }
    public string IncomingShift { get; set; }
    public ShiftHandoverStatus Status { get; set; }
    public string HandedOverBy { get; set; }
    public string ReceivedBy { get; set; }
    public int OpenBatches { get; set; }
}

public class ShiftHandoverDto : ShiftHandoverListDto
{
    public Guid DepartmentId { get; set; }
    public Guid ShiftCategoryId { get; set; }
    public Guid OutgoingShiftTypeId { get; set; }
    public Guid IncomingShiftTypeId { get; set; }
    public string WorkDone { get; set; }
    public string Problems { get; set; }
    public string Equipment { get; set; }
    public string Safety { get; set; }
    public DateTime? HandedOverAt { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public string ReceivedComment { get; set; }

    /// <summary>Whether the signed-in person handed it over, so someone else must receive it.</summary>
    public bool IsOwn { get; set; }
    public List<ShiftHandoverBatchDto> Batches { get; set; } = [];
}

public class OpenBatchDto
{
    public Guid ProductionActivityId { get; set; }
    public string BatchNumber { get; set; }
    public string ProductName { get; set; }
    public string StepName { get; set; }
}

public class ShiftHandoverBatchDto : OpenBatchDto
{
    public string Note { get; set; }
}

/// <summary>What the handover form can choose from in the person's departments.</summary>
public class HandoverOptionsDto
{
    public List<HandoverDepartmentDto> Departments { get; set; } = [];
    public List<HandoverChoiceDto> Lines { get; set; } = [];
    public List<HandoverChoiceDto> Shifts { get; set; } = [];
}

public class HandoverDepartmentDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public List<OpenBatchDto> OpenBatches { get; set; } = [];
}

public class HandoverChoiceDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}
