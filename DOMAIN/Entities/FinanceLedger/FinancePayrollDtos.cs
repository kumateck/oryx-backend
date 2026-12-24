using Microsoft.AspNetCore.Http;

namespace DOMAIN.Entities.FinanceLedger;

public class FinancePayrollSummaryDto
{
    public Guid Id { get; set; }
    public FinancePayrollKind Kind { get; set; }
    public string Reference { get; set; }
    public string StaffGroup { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public DateOnly Date { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal GrossPay { get; set; }
    public decimal EmployerCost { get; set; }
    public decimal NetPay { get; set; }
    public FinancePayrollSource Source { get; set; }
    public FinancePayrollStatus Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    /// <summary>The entry, once ORYX has posted it.</summary>
    public FinanceEntryLinkDto Entry { get; set; }
    /// <summary>Why it is approved but not posted yet.</summary>
    public string WaitReason { get; set; }
}

/// <summary>One payroll as totals. No name, staff number or pay of one person is in it.</summary>
public class FinancePayrollDto : FinancePayrollSummaryDto
{
    public DateOnly PayDate { get; set; }
    public int People { get; set; }
    public decimal Deductions { get; set; }
    public List<FinancePayrollItemTotal> Items { get; set; } = [];
    public List<FinancePayrollCostDto> Costs { get; set; } = [];
    public List<FinancePayrollDebt> Debts { get; set; } = [];
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
    public Guid? CorrectsId { get; set; }
    public string CorrectsReference { get; set; }
    /// <summary>The reversal of its entry that is posted or waiting.</summary>
    public FinanceEntryLinkDto ReversedBy { get; set; }
    /// <summary>What a person should look at, in words.</summary>
    public List<string> Attention { get; set; } = [];
}

public class FinancePayrollCostDto
{
    public string Department { get; set; }
    public string WorkCentre { get; set; }
    public string Account { get; set; }
    public decimal Amount { get; set; }
}

/// <summary>An approved ORYX payroll run that is not in these books yet. Its amounts show only after it is brought in.</summary>
public class FinancePayrollRunOptionDto { public Guid Id { get; set; } public DateOnly PeriodStart { get; set; } public DateOnly PeriodEnd { get; set; } }

public class ImportFinancePayrollRunRequest
{
    public Guid RequestId { get; set; }
    public Guid RunId { get; set; }
    public string Reference { get; set; }
    public Guid CurrencyId { get; set; }
    public DateOnly PayDate { get; set; }
}

/// <summary>A sheet of totals. The file is read and forgotten; only the totals are saved.</summary>
public class UploadFinancePayrollRequest
{
    public Guid RequestId { get; set; }
    public FinancePayrollKind Kind { get; set; }
    public string Reference { get; set; }
    public string StaffGroup { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public DateOnly PayDate { get; set; }
    public Guid CurrencyId { get; set; }
    public int People { get; set; }
    /// <summary>From the payroll report. The sheet must come to the same net pay.</summary>
    public decimal NetPay { get; set; }
    public Guid? CorrectsId { get; set; }
    public IFormFile File { get; set; }
}

public class FinancePayrollTemplateDto { public string FileName { get; set; } public byte[] Content { get; set; } }

public class FinancePayrollUploadDto
{
    /// <summary>Empty when the sheet has errors. Nothing is saved then.</summary>
    public Guid? Id { get; set; }
    public List<FinancePayrollRowErrorDto> Errors { get; set; } = [];
}

/// <summary>What is wrong on a row, without repeating what the row says.</summary>
public class FinancePayrollRowErrorDto { public int Row { get; set; } public string Column { get; set; } public string Problem { get; set; } }

public class FinancePayrollSetupDto
{
    /// <summary>A group with fewer people is joined with another, so nobody's pay can be guessed.</summary>
    public int SmallestGroup { get; set; }
    /// <summary>Every change of that number, newest first, the waiting one included.</summary>
    public List<FinancePayrollGroupChangeDto> GroupChanges { get; set; } = [];
    public List<FinancePayItemDto> Items { get; set; } = [];
    public List<FinancePayDepartmentDto> Departments { get; set; } = [];
    /// <summary>ORYX departments nobody mapped yet.</summary>
    public List<FinancePayDepartmentOptionDto> Unmapped { get; set; } = [];
    /// <summary>Accounts a cost can go to.</summary>
    public List<FinanceAccountDto> Accounts { get; set; } = [];
    public List<string> WorkCentres { get; set; } = [];
}

public class FinancePayDepartmentOptionDto { public Guid Id { get; set; } public string Name { get; set; } }

public class FinancePayItemDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string Name { get; set; }
    public FinancePayItemKind Kind { get; set; }
    public FinanceAccountRole? Use { get; set; }
    public string Body { get; set; }
    public int? DueDay { get; set; }
    public Guid? AccountId { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class FinancePayDepartmentDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public Guid? DepartmentId { get; set; }
    public List<FinancePayDepartmentPart> Parts { get; set; } = [];
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

/// <summary>A new item has no id. The code and the kind are fixed once made.</summary>
public class SaveFinancePayItemRequest
{
    public Guid? Id { get; set; }
    public string Code { get; set; }
    public string Name { get; set; }
    public FinancePayItemKind Kind { get; set; }
    public FinanceAccountRole? Use { get; set; }
    public string Body { get; set; }
    public int? DueDay { get; set; }
    public Guid? AccountId { get; set; }
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class SaveFinancePayDepartmentRequest
{
    public Guid? Id { get; set; }
    public string Name { get; set; }
    public Guid? DepartmentId { get; set; }
    public List<FinancePayDepartmentPart> Parts { get; set; } = [];
    public bool IsClosed { get; set; }
    public int Version { get; set; }
}

public class ChangeFinancePayrollPrivacyRequest { public int SmallestGroup { get; set; } public string Reason { get; set; } }

public class FinancePayrollGroupChangeDto
{
    public Guid Id { get; set; }
    public int OldPeople { get; set; }
    public int People { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}

public class FinanceStaffProvisionDto
{
    public Guid Id { get; set; }
    public FinanceStaffProvisionKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Amount { get; set; }
    public int People { get; set; }
    public string Basis { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public string WaitReason { get; set; }
}

public class CreateFinanceStaffProvisionRequest
{
    public Guid RequestId { get; set; }
    public FinanceStaffProvisionKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public Guid CurrencyId { get; set; }
    public decimal Amount { get; set; }
    public int People { get; set; }
    public string Basis { get; set; }
}

/// <summary>What production labour really cost, beside the approved rates. It changes no rate and no batch.</summary>
public class FinanceLabourCostDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceLabourCostRowDto> Rows { get; set; } = [];
    public decimal Actual { get; set; }
    public decimal Charged { get; set; }
    /// <summary>What the labour account holds on the last day: spent, and not in a batch or an expense yet.</summary>
    public decimal Ledger { get; set; }
}

public class FinanceLabourCostRowDto
{
    /// <summary>Empty for cost that names no work centre.</summary>
    public string WorkCentre { get; set; }
    /// <summary>From posted payrolls, in the ledger currency.</summary>
    public decimal Actual { get; set; }
    /// <summary>The approved monthly cost for each month. Empty when a month has no rate.</summary>
    public decimal? Planned { get; set; }
    public decimal Hours { get; set; }
    /// <summary>What batches took at the approved rate.</summary>
    public decimal Charged { get; set; }
    /// <summary>The actual cost of an hour charged. Empty without hours. It is information only.</summary>
    public decimal? ActualHourly { get; set; }
}
