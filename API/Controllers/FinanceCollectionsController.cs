using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Reminders, notes, promises, statements and disputes. ORYX never sends anything to a customer. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceCollectionsController(FinanceCollections collections, FinanceCreditSetup setup, FinanceDisputes disputes) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Customers with something open, the oldest late invoice first.</summary>
    [HttpGet("companies/{companyId:guid}/collections")]
    [Authorize(PermissionKeys.CanViewFinanceCollections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCollectionsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCollections(Guid companyId) =>
        Answer(await collections.Worklist(companyId, Actor));

    /// <summary>Notes and promises of one customer, newest first.</summary>
    [HttpGet("companies/{companyId:guid}/collections/customers/{partyId:guid}/notes")]
    [Authorize(PermissionKeys.CanViewFinanceCollections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceCollectionNoteDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCollectionNotes(Guid companyId, Guid partyId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await collections.Notes(companyId, partyId, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/collections/notes")]
    [Authorize(PermissionKeys.CanCreateFinanceCollectionNote)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceCollectionNote(Guid companyId, CreateFinanceCollectionNoteRequest request) =>
        Answer(await collections.AddNote(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/collections/promises")]
    [Authorize(PermissionKeys.CanCreateFinancePromise)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePromise(Guid companyId, CreateFinancePromiseRequest request) =>
        Answer(await collections.AddPromise(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/collections/promises/{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelFinancePromise)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelFinancePromise(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await collections.CancelPromise(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/collections/reminder-levels")]
    [Authorize(PermissionKeys.CanViewFinanceCollections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceReminderLevelDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReminderLevels(Guid companyId) =>
        Answer(await setup.Levels(companyId, Actor));

    /// <summary>Adds a level, or changes one. Reminders already prepared keep their text.</summary>
    [HttpPost("companies/{companyId:guid}/collections/reminder-levels")]
    [Authorize(PermissionKeys.CanEditFinanceReminderLevels)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SaveFinanceReminderLevel(Guid companyId, SaveFinanceReminderLevelRequest request) =>
        Answer(await setup.SaveLevel(companyId, request, Actor));

    /// <summary>Adds three levels with plain texts to a company that has none.</summary>
    [HttpPost("companies/{companyId:guid}/collections/reminder-levels/usual")]
    [Authorize(PermissionKeys.CanEditFinanceReminderLevels)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddUsualFinanceReminderLevels(Guid companyId) =>
        Answer(await setup.AddUsualLevels(companyId, Actor));

    [HttpGet("companies/{companyId:guid}/collections/reminders")]
    [Authorize(PermissionKeys.CanViewFinanceCollections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceReminderDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReminders(Guid companyId, [FromQuery] Guid? partyId = null, [FromQuery] FinanceReminderStatus? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await collections.Reminders(companyId, partyId, status, page, pageSize, Actor));

    /// <summary>The reminder as it would be today, for a person to read and change.</summary>
    [HttpGet("companies/{companyId:guid}/collections/customers/{partyId:guid}/reminder-draft")]
    [Authorize(PermissionKeys.CanCreateFinanceReminder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceReminderDraftDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReminderDraft(Guid companyId, Guid partyId, [FromQuery, BindRequired] int level) =>
        Answer(await collections.Draft(companyId, partyId, level, Actor));

    /// <summary>Prepares a reminder. A person sends it.</summary>
    [HttpPost("companies/{companyId:guid}/collections/reminders")]
    [Authorize(PermissionKeys.CanCreateFinanceReminder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceReminder(Guid companyId, PrepareFinanceReminderRequest request) =>
        Answer(await collections.Prepare(companyId, request, Actor));

    /// <summary>Records that a person sent it.</summary>
    [HttpPost("companies/{companyId:guid}/collections/reminders/{id:guid}/sent")]
    [Authorize(PermissionKeys.CanConfirmFinanceReminder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ConfirmFinanceReminder(Guid companyId, Guid id, ConfirmFinanceReminderRequest request) =>
        Answer(await collections.Confirm(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/collections/reminders/{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelFinanceReminder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelFinanceReminder(Guid companyId, Guid id, FinanceDecisionRequest request) =>
        Answer(await collections.Cancel(companyId, id, request, Actor));

    /// <summary>Each currency apart: opening, invoices, money, closing.</summary>
    [HttpGet("companies/{companyId:guid}/collections/customers/{partyId:guid}/statement")]
    [Authorize(PermissionKeys.CanViewFinanceCustomerStatement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCustomerStatementDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCustomerStatement(Guid companyId, Guid partyId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to) =>
        Answer(await collections.Statement(companyId, partyId, from, to, Actor));

    /// <summary>The same statement, to print or take out of ORYX.</summary>
    [HttpGet("companies/{companyId:guid}/collections/customers/{partyId:guid}/statement/export")]
    [Authorize(PermissionKeys.CanExportFinanceCustomerStatement)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCustomerStatementDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ExportFinanceCustomerStatement(Guid companyId, Guid partyId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to) =>
        Answer(await collections.Statement(companyId, partyId, from, to, Actor));

    [HttpGet("companies/{companyId:guid}/disputes")]
    [Authorize(PermissionKeys.CanViewFinanceDisputes)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceDisputesDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDisputes(Guid companyId, [FromQuery] Guid? partyId = null, [FromQuery] FinanceDisputeStatus? status = null) =>
        Answer(await disputes.List(companyId, partyId, status, Actor));

    [HttpPost("companies/{companyId:guid}/disputes")]
    [Authorize(PermissionKeys.CanCreateFinanceDispute)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceDispute(Guid companyId, OpenFinanceDisputeRequest request) =>
        Answer(await disputes.Open(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/disputes/{id:guid}/assign")]
    [Authorize(PermissionKeys.CanAssignFinanceDispute)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AssignFinanceDispute(Guid companyId, Guid id, AssignFinanceDisputeRequest request) =>
        Answer(await disputes.Assign(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/disputes/{id:guid}/settle")]
    [Authorize(PermissionKeys.CanSettleFinanceDispute)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SettleFinanceDispute(Guid companyId, Guid id, SettleFinanceDisputeRequest request) =>
        Answer(await disputes.Settle(companyId, id, request, Actor));
}
