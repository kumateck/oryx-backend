using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>What a finding or an action belongs to: one report or one inspection, which may be an audit; an action also to one regulation or licence. The rules for all are the same, so they are asked here.</summary>
internal sealed record EhsRecord(EhsReport Report, EhsInspection Inspection, EhsRegulation Regulation = null, EhsLicence Licence = null)
{
    internal static Error NotSubmitted(EhsInspectionKind kind) => Error.Conflict("Ehs.NotSubmitted", kind == EhsInspectionKind.Audit ? "The lead auditor has not submitted this audit yet." : "The inspector has not submitted this inspection yet.");
    internal static readonly Error Locked = Error.Conflict("Ehs.Locked", "This record is no longer open for changes.");

    /// <summary>Nothing when it does not exist, or when not exactly one is asked for.</summary>
    internal static async Task<EhsRecord> Load(ApplicationDbContext db, Guid? reportId, Guid? inspectionId, Guid? regulationId = null, Guid? licenceId = null)
    {
        if (new[] { reportId, inspectionId, regulationId, licenceId }.Count(id => id is not null) != 1) return null;
        if (regulationId is not null) return await db.EhsRegulations.Include(item => item.Sites).ThenInclude(item => item.Site).FirstOrDefaultAsync(item => item.Id == regulationId) is { } regulation ? new(null, null, regulation) : null;
        if (licenceId is not null) return await db.EhsLicences.Include(item => item.Sites).ThenInclude(item => item.Site).FirstOrDefaultAsync(item => item.Id == licenceId) is { } licence ? new(null, null, null, licence) : null;
        if (reportId is not null) return await db.EhsReports.Include(item => item.Site).FirstOrDefaultAsync(item => item.Id == reportId) is { } report ? new(report, null) : null;
        return await db.EhsInspections.Include(item => item.Sites).ThenInclude(item => item.Site).FirstOrDefaultAsync(item => item.Id == inspectionId) is { } inspection ? new(null, inspection) : null;
    }

    /// <summary>The record when it is a report or an inspection of this kind, for an address that serves one kind only.</summary>
    internal bool Is(EhsInspectionKind? kind) => Inspection?.Kind == kind;

    internal static EhsRecord Of(EhsAction action) => new(action.Report, action.Inspection, action.Regulation, action.Licence);

    internal Guid? ReportId => Report?.Id;
    internal Guid? InspectionId => Inspection?.Id;
    internal Guid? RegulationId => Regulation?.Id;
    internal Guid? LicenceId => Licence?.Id;
    /// <summary>What it is called in short: a number, or the reference or name of what has none.</summary>
    internal string Number => Report?.Number ?? Inspection?.Number ?? Regulation?.Reference ?? Licence?.Name;
    internal string Site => Report is not null ? Report.Site?.Name : Regulation is not null ? Everywhere(Regulation.Sites.Select(item => item.Site)) : Licence is not null ? Everywhere(Licence.Sites.Select(item => item.Site)) : SitesOf(Inspection);
    internal int Version => Report?.Version ?? Inspection.Version;

    internal void Touch() { if (Report is not null) Report.Version++; else Inspection.Version++; }

    /// <summary>Why its findings and actions cannot change now, or nothing when they can.</summary>
    internal Error Closed() => Report is not null ? EhsReports.Closed(Report) : Regulation is not null || Licence is not null ? (Regulation?.EndedAt ?? Licence?.EndedAt) is null ? null : Locked : Inspection.Status switch
    {
        EhsInspectionStatus.Submitted => null,
        EhsInspectionStatus.Assigned or EhsInspectionStatus.InProgress => NotSubmitted(Inspection.Kind),
        _ => Locked,
    };

    internal async Task<bool> SeenBy(EhsAccess access) => Regulation is not null ? access.Holds(PermissionKeys.CanViewEhsRegulations) : Licence is not null ? access.Holds(PermissionKeys.CanViewEhsLicences) : await access.SeesAllOfParent(Report, Inspection);

    /// <summary>A regulation or licence without sites counts everywhere.</summary>
    private static string Everywhere(IEnumerable<DOMAIN.Entities.Sites.Site> sites) => string.Join(", ", sites.Where(item => item is not null).Select(item => item.Name).Order()) is { Length: > 0 } names ? names : "all sites";

    internal static string SitesOf(EhsInspection inspection) => inspection is null ? null : string.Join(", ", inspection.Sites.Where(item => item.Site is not null).Select(item => item.Site.Name).Order());
}
