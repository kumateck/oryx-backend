using APP.Utils;
using DOMAIN.Entities.Ehs;

namespace APP.Services.Ehs;

/// <summary>The keys of one kind of record in the inspections. The kind that is stored decides which count, never the address or the request.</summary>
internal sealed record EhsInspectionKeys(string All, string Team, string Create, string Edit, string Return, string Cancel, string AskToClose, string Close, string Reopen, string Print)
{
    private static readonly EhsInspectionKeys Inspection = new(PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections, PermissionKeys.CanCreateEhsInspection, PermissionKeys.CanEditEhsInspection,
        PermissionKeys.CanReturnEhsInspection, PermissionKeys.CanCancelEhsInspection, PermissionKeys.CanRequestEhsInspectionClosure, PermissionKeys.CanCloseEhsInspection, PermissionKeys.CanReopenEhsInspection, PermissionKeys.CanPrintEhsInspection);
    private static readonly EhsInspectionKeys Audit = new(PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits, PermissionKeys.CanCreateEhsAudit, PermissionKeys.CanEditEhsAudit,
        PermissionKeys.CanReturnEhsAudit, PermissionKeys.CanCancelEhsAudit, PermissionKeys.CanRequestEhsAuditClosure, PermissionKeys.CanCloseEhsAudit, PermissionKeys.CanReopenEhsAudit, PermissionKeys.CanPrintEhsAudit);

    internal static EhsInspectionKeys Of(EhsInspectionKind kind) => kind == EhsInspectionKind.Audit ? Audit : Inspection;
}
