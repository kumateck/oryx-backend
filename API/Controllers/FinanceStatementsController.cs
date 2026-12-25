using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>The profit and loss, the balance sheet, a copy to take out, and the lines behind one account. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceStatementsController(FinanceStatements statements) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/statements/profit-and-loss")]
    [Authorize(PermissionKeys.CanViewFinanceStatements)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceStatementDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProfitAndLoss(Guid companyId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to,
        [FromQuery] DateOnly? compareFrom = null, [FromQuery] DateOnly? compareTo = null) =>
        Answer(await statements.ProfitAndLoss(companyId, from, to, compareFrom, compareTo, Actor));

    [HttpGet("companies/{companyId:guid}/statements/balance-sheet")]
    [Authorize(PermissionKeys.CanViewFinanceStatements)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceStatementDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBalanceSheet(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] DateOnly? compareAsOf = null) =>
        Answer(await statements.BalanceSheet(companyId, asOf, compareAsOf, Actor));

    /// <summary>One statement to take out of ORYX. For a balance sheet or trial balance, "to" is the day it is made for.</summary>
    [HttpGet("companies/{companyId:guid}/statements/export")]
    [Authorize(PermissionKeys.CanExportFinanceStatements)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceStatementExportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ExportFinanceStatement(Guid companyId, [FromQuery, BindRequired] FinanceStatementKind kind, [FromQuery, BindRequired] DateOnly to,
        [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? compareFrom = null, [FromQuery] DateOnly? compareTo = null) =>
        Answer(await statements.Export(companyId, kind, from, to, compareFrom, compareTo, Actor));

    /// <summary>The posted lines of one account with the balance after each, oldest first.</summary>
    [HttpGet("companies/{companyId:guid}/accounts/{id:guid}/movements")]
    [Authorize(PermissionKeys.CanViewFinanceEntries)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAccountMovementsDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceAccountMovements(Guid companyId, Guid id, [FromQuery, BindRequired] DateOnly to, [FromQuery] DateOnly? from = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] Guid? costCentreId = null, [FromQuery] bool withoutCostCentre = false, [FromQuery] bool withoutYearTransfer = false) =>
        Answer(await statements.Movements(companyId, id, from, to, page, pageSize, Actor, costCentreId, withoutCostCentre, withoutYearTransfer));
}
