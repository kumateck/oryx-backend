using DOMAIN.Entities.Approvals;
using INFRASTRUCTURE.Context;

namespace APP.Tests.Repository;

/// <summary>An approval document in Settings. Without one the system approves what is submitted.</summary>
internal static class TestWorkflow
{
    internal static async Task<Guid> Set(ApplicationDbContext db, string itemType, params Guid[] approvers)
    {
        var approval = new Approval { Id = Guid.NewGuid(), ItemType = itemType };
        db.Approvals.Add(approval);
        db.ApprovalStages.AddRange(approvers.Select((userId, index) =>
            new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = approval.Id, Order = index + 1, Required = true, UserId = userId }));
        await db.SaveChangesAsync();
        return approval.Id;
    }
}
