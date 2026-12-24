using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Monthly depreciation, the tax book of assets and asset counts. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceDepreciationController(FinanceAssetRuns runs, FinanceAssetTax tax, FinanceAssetCounts counts) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Months of depreciation, and the one that is next.</summary>
    [HttpGet("companies/{companyId:guid}/depreciation")]
    [Authorize(PermissionKeys.CanViewFinanceDepreciation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetRunsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDepreciationMonths(Guid companyId) => Answer(await runs.Runs(companyId, FinanceAssetRunKind.Depreciation, Actor));

    /// <summary>One month of depreciation, line by line.</summary>
    [HttpGet("companies/{companyId:guid}/depreciation/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceDepreciation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetRunDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDepreciationMonth(Guid companyId, Guid id) => Answer(await runs.Run(companyId, FinanceAssetRunKind.Depreciation, id, Actor));

    /// <summary>What a month of depreciation would charge. Nothing is saved.</summary>
    [HttpPost("companies/{companyId:guid}/depreciation/preview")]
    [Authorize(PermissionKeys.CanViewFinanceDepreciation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetRunPreviewDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> PreviewFinanceDepreciationMonth(Guid companyId, [FromBody] FinanceAssetRunRequest request) => Answer(await runs.Preview(companyId, FinanceAssetRunKind.Depreciation, request, Actor));

    /// <summary>Prepares the next month of depreciation and asks for approval.</summary>
    [HttpPost("companies/{companyId:guid}/depreciation")]
    [Authorize(PermissionKeys.CanPrepareFinanceDepreciation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PrepareFinanceDepreciationMonth(Guid companyId, [FromBody] FinanceAssetRunRequest request) => Answer(await runs.Prepare(companyId, FinanceAssetRunKind.Depreciation, request, Actor));

    /// <summary>Approves a month of depreciation and posts it. Another person must do it.</summary>
    [HttpPost("companies/{companyId:guid}/depreciation/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceDepreciation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceDepreciationMonth(Guid companyId, Guid id) => Answer(await runs.Approve(companyId, FinanceAssetRunKind.Depreciation, id, Actor));

    /// <summary>Turns a prepared month of depreciation down with a reason.</summary>
    [HttpPost("companies/{companyId:guid}/depreciation/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceDepreciation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceDepreciationMonth(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await runs.Reject(companyId, FinanceAssetRunKind.Depreciation, id, request, Actor));

    /// <summary>Capital allowances of a year, kept beside the ledger.</summary>
    [HttpGet("companies/{companyId:guid}/asset-tax-book")]
    [Authorize(PermissionKeys.CanViewFinanceAssetTaxBook)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetTaxBookDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetTaxBook(Guid companyId, [FromQuery] int? year = null) => Answer(await tax.Book(companyId, year, Actor));

    /// <summary>Adds what was left in a tax pool before ORYX.</summary>
    [HttpPost("companies/{companyId:guid}/asset-tax-book/openings")]
    [Authorize(PermissionKeys.CanAddFinanceAssetTaxOpening)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddFinanceAssetTaxOpening(Guid companyId, [FromBody] CreateFinanceAssetTaxOpeningRequest request) => Answer(await tax.AddOpening(companyId, request, Actor));

    /// <summary>Removes such an amount while no approved year uses it.</summary>
    [HttpDelete("companies/{companyId:guid}/asset-tax-book/openings/{id:guid}")]
    [Authorize(PermissionKeys.CanRemoveFinanceAssetTaxOpening)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RemoveFinanceAssetTaxOpening(Guid companyId, Guid id) => Answer(await tax.RemoveOpening(companyId, id, Actor));

    /// <summary>Prepares the allowances of a year and asks for approval.</summary>
    [HttpPost("companies/{companyId:guid}/asset-tax-book/years/{year:int}")]
    [Authorize(PermissionKeys.CanPrepareFinanceAssetTaxYear)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PrepareFinanceAssetTaxYear(Guid companyId, int year) => Answer(await tax.Prepare(companyId, year, Actor));

    /// <summary>Approves a tax year. The next one starts from it.</summary>
    [HttpPost("companies/{companyId:guid}/asset-tax-book/years/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceAssetTaxYear)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceAssetTaxYear(Guid companyId, Guid id) => Answer(await tax.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    /// <summary>Turns a prepared tax year down with a reason.</summary>
    [HttpPost("companies/{companyId:guid}/asset-tax-book/years/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceAssetTaxYear)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceAssetTaxYear(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await tax.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Counts of assets.</summary>
    [HttpGet("companies/{companyId:guid}/asset-counts")]
    [Authorize(PermissionKeys.CanViewFinanceAssetCounts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceAssetCountDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetCounts(Guid companyId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await counts.List(companyId, page, pageSize, Actor));

    /// <summary>One count with every asset in it.</summary>
    [HttpGet("companies/{companyId:guid}/asset-counts/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceAssetCounts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAssetCountDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAssetCount(Guid companyId, Guid id) => Answer(await counts.Count(companyId, id, Actor));

    /// <summary>Starts a count, everywhere or in one place.</summary>
    [HttpPost("companies/{companyId:guid}/asset-counts")]
    [Authorize(PermissionKeys.CanStartFinanceAssetCount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> StartFinanceAssetCount(Guid companyId, [FromBody] CreateFinanceAssetCountRequest request) => Answer(await counts.Start(companyId, request, Actor));

    /// <summary>Writes down whether an asset was found, where, and how it is.</summary>
    [HttpPut("companies/{companyId:guid}/asset-counts/{id:guid}/lines")]
    [Authorize(PermissionKeys.CanCountFinanceAssets)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CountFinanceAsset(Guid companyId, Guid id, [FromBody] CountFinanceAssetRequest request) => Answer(await counts.Write(companyId, id, request, Actor));

    /// <summary>Approves a finished count. Assets found elsewhere move there in the register.</summary>
    [HttpPost("companies/{companyId:guid}/asset-counts/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceAssetCount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceAssetCount(Guid companyId, Guid id) => Answer(await counts.Approve(companyId, id, Actor));
}
