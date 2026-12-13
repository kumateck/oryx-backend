using DOMAIN.Entities.Approvals;

namespace APP.Services.Approvals;

/// <summary>
/// The one set of rules for working through the stages of an approval, whatever the document is. Every stage table
/// derives from <see cref="ResponsibleApprovalStage"/>, so these methods change the document's own rows.
/// Required stages are decided in order. An optional stage may be signed at any time while the document waits, and the
/// document never waits for it.
/// </summary>
public static class ApprovalSteps
{
    /// <summary>The stage this person may decide now, or null. Their required stage comes first, because it moves the document on.</summary>
    public static T Current<T>(IEnumerable<T> stages, Guid userId, IReadOnlyCollection<Guid> roleIds) where T : ResponsibleApprovalStage =>
        Open(stages, userId, roleIds).FirstOrDefault();

    /// <summary>Every stage this person may decide now.</summary>
    public static List<T> Open<T>(IEnumerable<T> stages, Guid userId, IReadOnlyCollection<Guid> roleIds) where T : ResponsibleApprovalStage =>
        stages.Where(stage => stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue
                && (stage.UserId == userId || (stage.RoleId.HasValue && roleIds?.Contains(stage.RoleId.Value) == true)))
            .OrderByDescending(stage => stage.Required).ThenBy(stage => stage.Order).ToList();

    /// <summary>
    /// Whether every required stage is approved, so the document itself is. Where <paramref name="alternatives"/> share a level
    /// (stock adjustments), one signature is enough for that level.
    /// </summary>
    public static bool Complete(IReadOnlyCollection<ResponsibleApprovalStage> stages, bool alternatives = false) =>
        stages.Any(stage => stage.Required)
            ? NextLevel(stages, alternatives) is null
            : stages.Any(stage => stage.Status == ApprovalStatus.Approved);

    /// <summary>The lowest level still needed, or null.</summary>
    private static int? NextLevel(IEnumerable<ResponsibleApprovalStage> stages, bool alternatives) =>
        stages.GroupBy(stage => stage.Order)
            .Where(level => level.Any(stage => stage.Required) && !(alternatives
                ? level.Any(stage => stage.Status == ApprovalStatus.Approved)
                : level.Where(stage => stage.Required).All(stage => stage.Status == ApprovalStatus.Approved)))
            .Min(level => (int?)level.Key);

    /// <summary>
    /// Records the decision on the stage, then opens what comes next or, when the document is decided, closes what nobody needs
    /// any more. Returns true when this decision is the one that completes the document, so its effect happens once.
    /// </summary>
    public static bool Decide(IReadOnlyCollection<ResponsibleApprovalStage> stages, ResponsibleApprovalStage stage, ApprovalStatus decision,
        Guid userId, string comments, DateTime now, bool alternatives = false)
    {
        var alreadyComplete = Complete(stages, alternatives);
        stage.Status = decision;
        stage.ApprovalTime = now;
        stage.ApprovedById = userId;
        stage.Comments = comments;
        var complete = decision == ApprovalStatus.Approved && Complete(stages, alternatives);
        if (complete || decision == ApprovalStatus.Rejected)
            foreach (var item in stages.Where(item => item.Status == ApprovalStatus.Pending)) item.ActivatedAt = null;
        else
            Activate(stages, now, alternatives);
        return complete && !alreadyComplete;
    }

    /// <summary>Opens the next required level and every optional stage, and closes the other alternatives of a level that was signed.</summary>
    public static void Activate(IReadOnlyCollection<ResponsibleApprovalStage> stages, DateTime now, bool alternatives = false)
    {
        var next = NextLevel(stages, alternatives);
        var signed = alternatives
            ? stages.Where(stage => stage.Status == ApprovalStatus.Approved).Select(stage => stage.Order).ToHashSet() : [];
        foreach (var stage in stages.Where(stage => stage.Status == ApprovalStatus.Pending))
        {
            if (signed.Contains(stage.Order)) stage.ActivatedAt = null;
            else if (!stage.Required || stage.Order == next) stage.ActivatedAt ??= now;
        }
    }

    /// <summary>Fills a document's new rows from the workflow and opens the first ones.</summary>
    public static List<T> Start<T>(IReadOnlyCollection<ApprovalStage> workflow, Func<T> row, DateTime now) where T : ResponsibleApprovalStage
    {
        var rows = workflow.Select(stage =>
        {
            var made = row();
            (made.Order, made.Required, made.UserId, made.RoleId) = (stage.Order, stage.Required, stage.UserId, stage.RoleId);
            made.CreatedAt = now;
            return made;
        }).ToList();
        Activate(rows, now);
        return rows;
    }

    /// <summary>Whether a round is still waiting for someone. A rejection ends it, and so does its last required signature.</summary>
    public static bool Waiting(IReadOnlyCollection<ResponsibleApprovalStage> stages, bool alternatives = false) =>
        stages.All(stage => stage.Status != ApprovalStatus.Rejected) && !Complete(stages, alternatives);
}
