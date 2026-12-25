using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>The asset register, its requests, classes and reports. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceAssetsController(FinanceAssets assets, FinanceAssetChanges changes, FinanceAssetReports reports) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Classes, currencies, departments, places and names to choose from.</summary>
    [HttpGet("companies/{companyId:guid}/assets/options")]
    [Authorize(PermissionKeys.CanViewFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetOptionsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetOptions(Guid companyId) => Answer(await assets.Options(companyId, Actor));

    /// <summary>Equipment records an asset can stand for.</summary>
    [HttpGet("companies/{companyId:guid}/assets/equipment")]
    [Authorize(PermissionKeys.CanViewFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceAssetEquipmentDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetEquipment(Guid companyId, [FromQuery] string searchQuery = null) => Answer(await assets.Equipment(companyId, searchQuery, Actor));

    /// <summary>The asset register, as it was on a day or as it is now.</summary>
    [HttpGet("companies/{companyId:guid}/assets")]
    [Authorize(PermissionKeys.CanViewFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceAssetRowDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssets(Guid companyId, [FromQuery] DateOnly? asOf = null, [FromQuery] FinanceAssetStatus? status = null, [FromQuery] Guid? classId = null,
        [FromQuery] string location = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await assets.List(companyId, asOf, status, classId, location, searchQuery, page, pageSize, Actor));

    /// <summary>One asset with its parts and requests.</summary>
    [HttpGet("companies/{companyId:guid}/assets/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAsset(Guid companyId, Guid id) => Answer(await assets.Asset(companyId, id, Actor));

    /// <summary>What each entry did to it.</summary>
    [HttpGet("companies/{companyId:guid}/assets/{id:guid}/history")]
    [Authorize(PermissionKeys.CanViewFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceAssetMoveDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetHistory(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await assets.History(companyId, id, page, pageSize, Actor));

    /// <summary>Each month of its life: posted, and still to come.</summary>
    [HttpGet("companies/{companyId:guid}/assets/{id:guid}/schedule")]
    [Authorize(PermissionKeys.CanViewFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetScheduleDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetSchedule(Guid companyId, Guid id) => Answer(await assets.Schedule(companyId, id, Actor));

    /// <summary>What a plan would charge each month. Nothing is saved.</summary>
    [HttpPost("companies/{companyId:guid}/assets/schedule-preview")]
    [Authorize(PermissionKeys.CanViewFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetScheduleDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PreviewFinanceAssetSchedule(Guid companyId, [FromBody] PreviewFinanceAssetRequest request) => Answer(await assets.Preview(companyId, request, Actor));

    /// <summary>Changes the words that describe an asset. No amount changes.</summary>
    [HttpPut("companies/{companyId:guid}/assets/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceAssetDetails)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceAssetDetails(Guid companyId, Guid id, [FromBody] EditFinanceAssetRequest request) => Answer(await assets.Edit(companyId, id, request, Actor));

    /// <summary>Registers an asset that was bought and asks for approval.</summary>
    [HttpPost("companies/{companyId:guid}/assets/buy")]
    [Authorize(PermissionKeys.CanCreateFinanceAsset)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> BuyFinanceAsset(Guid companyId, [FromBody] CreateFinanceAssetRequest request) => Answer(await Bring(companyId, request, false));

    /// <summary>Brings in an asset the company had before ORYX and asks for approval.</summary>
    [HttpPost("companies/{companyId:guid}/assets/take-on")]
    [Authorize(PermissionKeys.CanTakeOnFinanceAsset)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> TakeOnFinanceAsset(Guid companyId, [FromBody] CreateFinanceAssetRequest request) => Answer(await Bring(companyId, request, true));

    /// <summary>Asks to add a cost to an asset.</summary>
    [HttpPost("companies/{companyId:guid}/assets/{id:guid}/costs")]
    [Authorize(PermissionKeys.CanAddFinanceAssetCost)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddFinanceAssetCost(Guid companyId, Guid id, [FromBody] FinanceAssetChangeRequest request) => Answer(await changes.Ask(companyId, id, FinanceAssetChangeKind.AddCost, request, Actor));

    /// <summary>Asks to put a finished asset in use, which starts its depreciation.</summary>
    [HttpPost("companies/{companyId:guid}/assets/{id:guid}/put-in-use")]
    [Authorize(PermissionKeys.CanPutFinanceAssetInUse)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PutFinanceAssetInUse(Guid companyId, Guid id, [FromBody] FinanceAssetChangeRequest request) => Answer(await changes.Ask(companyId, id, FinanceAssetChangeKind.PutInUse, request, Actor));

    /// <summary>Asks to change how an asset is depreciated from now on.</summary>
    [HttpPost("companies/{companyId:guid}/assets/{id:guid}/life")]
    [Authorize(PermissionKeys.CanChangeFinanceAssetLife)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceAssetLife(Guid companyId, Guid id, [FromBody] FinanceAssetChangeRequest request) => Answer(await changes.Ask(companyId, id, FinanceAssetChangeKind.ChangeTerms, request, Actor));

    /// <summary>Asks to give an asset a new value.</summary>
    [HttpPost("companies/{companyId:guid}/assets/{id:guid}/revalue")]
    [Authorize(PermissionKeys.CanRevalueFinanceAsset)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RevalueFinanceAsset(Guid companyId, Guid id, [FromBody] FinanceAssetChangeRequest request) => Answer(await changes.Ask(companyId, id, FinanceAssetChangeKind.Revalue, request, Actor));

    /// <summary>Asks to write an asset down to what can be recovered.</summary>
    [HttpPost("companies/{companyId:guid}/assets/{id:guid}/impair")]
    [Authorize(PermissionKeys.CanImpairFinanceAsset)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ImpairFinanceAsset(Guid companyId, Guid id, [FromBody] FinanceAssetChangeRequest request) => Answer(await changes.Ask(companyId, id, FinanceAssetChangeKind.Impair, request, Actor));

    /// <summary>Asks to take back an earlier write-down.</summary>
    [HttpPost("companies/{companyId:guid}/assets/{id:guid}/restore")]
    [Authorize(PermissionKeys.CanRestoreFinanceAssetValue)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RestoreFinanceAssetValue(Guid companyId, Guid id, [FromBody] FinanceAssetChangeRequest request) => Answer(await changes.Ask(companyId, id, FinanceAssetChangeKind.Restore, request, Actor));

    /// <summary>Asks to sell or scrap an asset, or a part of it.</summary>
    [HttpPost("companies/{companyId:guid}/assets/{id:guid}/dispose")]
    [Authorize(PermissionKeys.CanDisposeFinanceAsset)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DisposeFinanceAsset(Guid companyId, Guid id, [FromBody] FinanceAssetChangeRequest request) => Answer(await changes.Ask(companyId, id, FinanceAssetChangeKind.Dispose, request, Actor));

    /// <summary>Asks to move an asset to another place, department or person.</summary>
    [HttpPost("companies/{companyId:guid}/assets/{id:guid}/move")]
    [Authorize(PermissionKeys.CanMoveFinanceAsset)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> MoveFinanceAsset(Guid companyId, Guid id, [FromBody] FinanceAssetChangeRequest request) => Answer(await changes.Ask(companyId, id, FinanceAssetChangeKind.Move, request, Actor));

    /// <summary>Requests about assets.</summary>
    [HttpGet("companies/{companyId:guid}/asset-changes")]
    [Authorize(PermissionKeys.CanViewFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceAssetChangeDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetChanges(Guid companyId, [FromQuery] FinanceAssetChangeStatus? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await assets.Changes(companyId, status, page, pageSize, Actor));

    /// <summary>Approves a request about an asset and posts it. Another person than the one who asked must do it.</summary>
    [HttpPost("companies/{companyId:guid}/asset-changes/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceAssetChange)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceAssetChange(Guid companyId, Guid id) => Answer(await changes.Approve(companyId, id, Actor));

    /// <summary>Turns a request about an asset and posts it down with a reason. The person who asked may take it back the same way.</summary>
    [HttpPost("companies/{companyId:guid}/asset-changes/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceAssetChange)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceAssetChange(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await changes.Reject(companyId, id, request, Actor));

    /// <summary>Asset classes, closed ones too.</summary>
    [HttpGet("companies/{companyId:guid}/asset-classes")]
    [Authorize(PermissionKeys.CanViewFinanceAssetClasses)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceAssetClassDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetClasses(Guid companyId) => Answer(await assets.Classes(companyId, Actor));

    /// <summary>Adds an asset class and asks for its first rules.</summary>
    [HttpPost("companies/{companyId:guid}/asset-classes")]
    [Authorize(PermissionKeys.CanCreateFinanceAssetClass)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceAssetClass(Guid companyId, [FromBody] CreateFinanceAssetClassRequest request) => Answer(await assets.CreateClass(companyId, request, Actor));

    /// <summary>Renames a class, or closes or opens it.</summary>
    [HttpPut("companies/{companyId:guid}/asset-classes/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceAssetClass)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceAssetClass(Guid companyId, Guid id, [FromBody] SaveFinanceAssetClassRequest request) => Answer(await assets.EditClass(companyId, id, request, Actor));

    /// <summary>The register beside the ledger on a day.</summary>
    [HttpGet("companies/{companyId:guid}/asset-proof")]
    [Authorize(PermissionKeys.CanViewFinanceAssetReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetProofDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetProof(Guid companyId, [FromQuery, BindRequired] DateOnly asOf) => Answer(await reports.Proof(companyId, asOf, Actor));

    /// <summary>What came, what went and what is left, by class.</summary>
    [HttpGet("companies/{companyId:guid}/asset-movement")]
    [Authorize(PermissionKeys.CanViewFinanceAssetReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetMovementDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetMovement(Guid companyId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to) => Answer(await reports.Movement(companyId, from, to, Actor));

    private Task<Result<Guid>> Bring(Guid companyId, CreateFinanceAssetRequest request, bool takeOn)
    {
        // The address decides which of the two it is, because each has its own permission.
        request.TakeOn = takeOn;
        return changes.Create(companyId, request, Actor);
    }
}
