using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What a finding or an action belongs to: one report or one inspection, which may be an audit. The rules for all are the same, so they are asked here.</summary>
internal sealed record EhsRecord(EhsReport Report, EhsInspection Inspection)
{
    internal static Error NotSubmitted(EhsInspectionKind kind) => Error.Conflict("Ehs.NotSubmitted", kind == EhsInspectionKind.Audit ? "The lead auditor has not submitted this audit yet." : "The inspector has not submitted this inspection yet.");
    internal static readonly Error Locked = Error.Conflict("Ehs.Locked", "This record is no longer open for changes.");

    /// <summary>Nothing when it does not exist, or when both or neither are asked for.</summary>
    internal static async Task<EhsRecord> Load(ApplicationDbContext db, Guid? reportId, Guid? inspectionId)
    {
        if (reportId is null == inspectionId is null) return null;
        if (reportId is not null) return await db.EhsReports.Include(item => item.Site).FirstOrDefaultAsync(item => item.Id == reportId) is { } report ? new(report, null) : null;
        return await db.EhsInspections.Include(item => item.Sites).ThenInclude(item => item.Site).FirstOrDefaultAsync(item => item.Id == inspectionId) is { } inspection ? new(null, inspection) : null;
    }

    /// <summary>The record when it is a report or an inspection of this kind, for an address that serves one kind only.</summary>
    internal bool Is(EhsInspectionKind? kind) => Inspection?.Kind == kind;

    internal static EhsRecord Of(EhsAction action) => new(action.Report, action.Inspection);

    internal Guid? ReportId => Report?.Id;
    internal Guid? InspectionId => Inspection?.Id;
    internal string Number => Report?.Number ?? Inspection?.Number;
    internal string Site => Report is not null ? Report.Site?.Name : SitesOf(Inspection);
    internal int Version => Report?.Version ?? Inspection.Version;

    internal void Touch() { if (Report is not null) Report.Version++; else Inspection.Version++; }

    /// <summary>Why its findings and actions cannot change now, or nothing when they can.</summary>
    internal Error Closed() => Report is not null ? EhsReports.Closed(Report) : Inspection.Status switch
    {
        EhsInspectionStatus.Submitted => null,
        EhsInspectionStatus.Assigned or EhsInspectionStatus.InProgress => NotSubmitted(Inspection.Kind),
        _ => Locked,
    };

    internal Task<bool> SeenBy(EhsAccess access) => access.SeesAllOfParent(Report, Inspection);

    internal static string SitesOf(EhsInspection inspection) => inspection is null ? null : string.Join(", ", inspection.Sites.Where(item => item.Site is not null).Select(item => item.Site.Name).Order());
}
