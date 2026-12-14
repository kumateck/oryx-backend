using APP.Repository;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.StockAdjustments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Approvals;

/// <summary>
/// Documents a person always approves. With no approval document in Settings the system approves everything else; these cannot be
/// submitted until there is one, and the desktop says so on their pages and in Settings, Approvals. QC documents follow the same
/// rule on their own pages (<see cref="DOMAIN.Entities.QcWorksheets.QcWorksheetErrors.NoApprovalWorkflowConfigured"/>).
/// </summary>
public static class RequiredApprovals
{
    /// <summary>The type in Settings, and what people call it. A test result route without its own stages uses the general one.</summary>
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [nameof(PayrollRun)] = "payroll",
        [nameof(CostingPriceList)] = "price lists",
        [nameof(ShipmentDiscrepancy)] = "shipment discrepancies",
        [nameof(StockDiscrepancy)] = "stock discrepancies",
        [ResponseApprovalRoute.Material] = "material test results",
        [ResponseApprovalRoute.ProductFinished] = "finished product test results",
        [ResponseApprovalRoute.IntermediateGeneral] = "intermediate and bulk product test results",
        [ResponseApprovalRoute.IntermediateBeta] = "Beta intermediate and bulk product test results",
    };

    /// <summary>Each of these types, and whether Settings has an approval document for it with a required approver.</summary>
    public static async Task<List<RequiredApprovalDto>> Status(ApplicationDbContext context)
    {
        List<string> types = [.. Labels.Keys, ResponseApprovalRoute.General];
        var found = await context.Approvals.AsNoTracking().Where(item => types.Contains(item.ItemType))
            .Select(item => new { item.Id, item.ItemType, Stages = item.ApprovalStages.Count, Required = item.ApprovalStages.Any(stage => stage.Required) })
            .ToListAsync();
        return Labels.Keys.Select(type =>
        {
            var own = found.FirstOrDefault(item => item.ItemType == type);
            var used = IsTestResult(type) && own is not { Stages: > 0 }
                ? found.FirstOrDefault(item => item.ItemType == ResponseApprovalRoute.General) : own;
            return new RequiredApprovalDto { ItemType = type, Configured = used is { Required: true }, ApprovalId = own?.Id };
        }).ToList();
    }

    /// <summary>Why a document of this type cannot be submitted, or null when it can.</summary>
    public static async Task<Error> Missing(ApplicationDbContext context, string type, string code = "Approval.Required") =>
        Labels.ContainsKey(type) && !(await Status(context)).Single(item => item.ItemType == type).Configured
            ? Error.Validation(code, Message(type)) : null;

    internal static string Message(string type) =>
        $"No approval document is set up for {Labels.GetValueOrDefault(type, "these test results")}. Set one up in Settings, Approvals, with at least one required approver, then try again.";

    private static bool IsTestResult(string type) => type.StartsWith(ResponseApprovalRoute.General, StringComparison.Ordinal);
}
