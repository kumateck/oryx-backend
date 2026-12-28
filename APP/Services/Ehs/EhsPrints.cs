using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>
/// Puts a record on one sheet for printing, and notes that in its history. It reads through the views of the pages, so a sheet never shows more
/// than the page; without injury details it reads as somebody who may not see them. The version stays, so open forms are not out of date.
/// </summary>
public sealed class EhsPrints(ApplicationDbContext db, EhsReportViews reports, EhsInspectionViews inspections, EhsFindings findings)
{
    internal const string PrintedChange = "Printed";
    /// <summary>A second line, for people who may see injuries only.</summary>
    internal const string WithInjuriesChange = "Printed with injury details";

    /// <summary>Another line, for people who may see costs only.</summary>
    internal const string WithCostsChange = "Printed with costs";

    internal static string Key(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanPrintIncident : PermissionKeys.CanPrintObservation;

    public Task<Result<EhsReportPrintDto>> Report(EhsReportKind kind, Guid id, PrintEhsRequest request, Guid actor)
    {
        EhsIncidentCostsDto costs = null;
        return Print<EhsReportDto, EhsReportPrintDto>(id, null, Key(kind), request, actor, async access =>
        {
            var report = await reports.Get(kind, id, access);
            if (report.IsSuccess && request.WithCosts) costs = await reports.CostsOf(id);
            return report;
        }, (sheet, report) => (sheet.Report, sheet.Costs) = (report, costs));
    }

    public Task<Result<EhsInspectionPrintDto>> Inspection(Guid id, PrintEhsRequest request, Guid actor) =>
        Print<EhsInspectionDto, EhsInspectionPrintDto>(null, id, EhsInspectionKeys.Of(EhsInspectionKind.Inspection).Print, request, actor, access => inspections.Get(id, access), (sheet, inspection) => sheet.Inspection = inspection);

    public Task<Result<EhsAuditPrintDto>> Audit(Guid id, PrintEhsRequest request, Guid actor) =>
        Print<EhsAuditDto, EhsAuditPrintDto>(null, id, EhsInspectionKeys.Of(EhsInspectionKind.Audit).Print, request, actor, access => inspections.GetAudit(id, access), (sheet, audit) => sheet.Audit = audit);

    /// <param name="read">Gives the record to people who may see all of it, and "not found" to everybody else.</param>
    private Task<Result<TSheet>> Print<TRecord, TSheet>(Guid? reportId, Guid? inspectionId, string key, PrintEhsRequest request, Guid actor, Func<EhsAccess, Task<Result<TRecord>>> read, Action<TSheet, TRecord> fill)
        where TSheet : EhsPrintDto, new() => EhsWork.Write<TSheet>(db, (reportId ?? inspectionId).ToString(), key, actor, async grants =>
    {
        var access = new EhsAccess(db, actor, grants);
        if (request.WithInjuryDetails && !access.SeesInjuries) return EhsWork.Refused(PermissionKeys.CanViewInjuryDetails);
        if (request.WithCosts && key != PermissionKeys.CanPrintIncident) return Error.Validation("Ehs.Costs", "Only an incident has costs.");
        if (request.WithCosts && !access.Holds(PermissionKeys.CanViewIncidentCosts)) return EhsWork.Refused(PermissionKeys.CanViewIncidentCosts);
        if (!request.WithInjuryDetails) access = access.WithoutInjuries();
        var record = await read(access);
        if (record.IsFailure) return record.Error;
        var sheet = new TSheet
        {
            WithInjuryDetails = request.WithInjuryDetails, FilesLeftOut = !access.Holds(PermissionKeys.CanViewEhsFile),
            Findings = await findings.Of(reportId, inspectionId, access), Actions = await Actions(reportId, inspectionId, access),
        };
        fill(sheet, record.Value);
        Note(PrintedChange, false);
        if (request.WithInjuryDetails) Note(WithInjuriesChange, true);
        if (request.WithCosts) Note(WithCostsChange, false, true);
        await db.SaveChangesAsync();
        return sheet;

        void Note(string change, bool hidden, bool costs = false) => db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), ReportId = reportId, InspectionId = inspectionId, Change = change, Private = hidden, AboutCosts = costs });
    });

    private async Task<List<EhsPrintActionDto>> Actions(Guid? reportId, Guid? inspectionId, EhsAccess access)
    {
        var today = DateTime.UtcNow.Date;
        var actions = await db.EhsActions.AsNoTracking().Where(item => item.ReportId == reportId && item.InspectionId == inspectionId).OrderBy(item => item.Number).Select(item => new EhsPrintActionDto
        {
            Id = item.Id, Number = item.Number, Title = item.Title, Description = item.Description, FindingId = item.FindingId, Status = item.Status, DueDate = DateOnly.FromDateTime(item.DueDate),
            Overdue = item.DueDate < today && (item.Status == EhsActionStatus.Open || item.Status == EhsActionStatus.InProgress), Responsible = item.Responsible.FirstName + " " + item.Responsible.LastName,
            DoneAt = item.DoneAt, ClosedAt = item.ClosedAt, ClosedBy = item.ClosedBy == null ? null : item.ClosedBy.FirstName + " " + item.ClosedBy.LastName,
        }).ToListAsync();
        if (access.Holds(PermissionKeys.CanViewEhsFile))
            foreach (var action in actions) action.Files = await EhsReportViews.Files(db.EhsFiles.Where(item => item.ActionId == action.Id && (access.SeesInjuries || !item.ShowsInjury)));
        return actions;
    }
}
