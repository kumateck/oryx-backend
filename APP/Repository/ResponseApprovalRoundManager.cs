using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Forms;
using APP.Services.Approvals;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Repository;

internal static class ResponseApprovalRoundManager
{
    internal static IReadOnlyList<ResponseApproval> Current(
        IEnumerable<ResponseApproval> approvals)
    {
        var list = approvals.ToList();
        if (list.Count == 0) return [];
        var round = list.Max(item => item.ApprovalRound);
        return [.. list.Where(item => item.ApprovalRound == round)];
    }

    internal static async Task<bool> StartAsync(
        ApplicationDbContext context,
        Guid responseId,
        IReadOnlyCollection<ApprovalStage> stages,
        Approval approval)
    {
        var existing = await context.ResponseApprovals
            .Where(item => item.ResponseId == responseId).ToListAsync();
        var current = Current(existing);

        var response = await context.Responses.FirstOrDefaultAsync(item => item.Id == responseId)
            ?? throw new InvalidOperationException($"Response {responseId} was not found.");
        if (!response.Approved && !response.Rejected && current.Any(item => item.Status == ApprovalStatus.Pending))
            return false;

        var submissionSetId = await context.ResponseFormulaSubmissionSets.AsNoTracking()
            .Where(item => item.ResponseId == responseId)
            .OrderByDescending(item => item.Sequence)
            .Select(item => (Guid?)item.Id)
            .FirstOrDefaultAsync();
        if (response.FormRevisionId.HasValue && !submissionSetId.HasValue)
            throw new InvalidOperationException(
                "A versioned response requires authoritative formula submission evidence.");
        var round = existing.Count == 0 ? 1 : existing.Max(item => item.ApprovalRound) + 1;
        if (!stages.Any(item => item.Required))
            throw new InvalidOperationException("A response approval workflow requires at least one required stage.");
        var now = DateTime.UtcNow;
        var rows = APP.Services.Approvals.ApprovalSteps.Start(stages, () => new ResponseApproval
            { ResponseId = responseId, ApprovalId = approval.Id, ApprovalRound = round, FormulaSubmissionSetId = submissionSetId }, now);
        response.Approved = false;
        response.Rejected = false;
        await context.ResponseApprovals.AddRangeAsync(rows);
        await ApprovalRoutingNotice.Stage(context, nameof(Response), responseId, "Test result",
            [response.CheckedById, response.CreatedById], rows);
        await context.SaveChangesAsync();
        return true;
    }
}
