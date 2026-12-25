using APP.Repository;
using APP.Services.Authorization;
using DOMAIN.Entities.Approvals;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Approvals;

/// <summary>
/// The shared part of every approval that is decided on the document's own page: who may decide, the stages when a workflow is set
/// up, the log, the message to the requester, and the place in My Pending Approvals. With no workflow in Settings the system
/// approves the document when it is submitted, except the types that always wait for a person. The document's own repository still checks and makes the change.
/// </summary>
internal static class DirectApprovals
{
    internal static bool Handles(string modelType) => DirectApprovalTypes.All.Any(type => type.Name == modelType);

    private static DirectType Type(string name) => DirectApprovalTypes.All.Single(type => type.Name == name);

    internal static async Task<IReadOnlyCollection<ResponsibleApprovalStage>> RequesterStages(
        ApplicationDbContext context, string modelType, Guid id, Guid requester)
    {
        var type = Type(modelType);
        var document = await type.Waiting(context, id).AsNoTracking().FirstOrDefaultAsync();
        if (document is null || (document.RequestedById != requester && !document.RaisedBy.Contains(requester))) return null;
        if (!type.Staged) return [];
        var rows = await context.DocumentApprovals.AsNoTracking()
            .Where(row => row.ModelType == modelType && row.ModelId == id).ToListAsync();
        var workflow = await Workflow(context, modelType);
        return Round(modelType, id, rows, workflow, DateTime.UtcNow) ?? [];
    }

    /// <summary>What a document approved by the system shows in place of an approver's comment.</summary>
    internal const string SystemReason = "Approved by the system, because no approval document is set up for this in Settings.";

    /// <summary>Whether Settings has a workflow with stages for this type.</summary>
    internal static async Task<bool> Configured(ApplicationDbContext context, string modelType) =>
        await Workflow(context, modelType) is not null;

    /// <summary>
    /// Call this when a document is submitted. True when no workflow is set up, so the system approves it: the caller makes the
    /// change now, and this log row, which names no person, is saved with it. False when it waits for the people in the workflow.
    /// </summary>
    internal static async Task<bool> Automatic(ApplicationDbContext context, string modelType, Guid id, Guid? submittedBy, bool announce = true)
    {
        // Some documents always wait for a person, even without configured stages.
        if (Type(modelType).NeverAutomatic)
        {
            if (announce) await AnnounceSubmission(context, modelType, id, submittedBy);
            return false;
        }
        if (announce
            ? await AnnounceSubmission(context, modelType, id, submittedBy)
            : await Configured(context, modelType)) return false;
        context.ApprovalActionLogs.Add(new ApprovalActionLog
        {
            ModelId = id, Status = ApprovalStatus.Approved, CreatedAt = DateTime.UtcNow,
            Comments = $"SystemAutoApproved: No {modelType} workflow configured; TriggeredBy={submittedBy?.ToString() ?? "unknown"}.",
        });
        return true;
    }

    /// <summary>Direct documents use the current workflow until the first signature stores their approval stages.</summary>
    private static Task<bool> AnnounceSubmission(ApplicationDbContext context, string modelType, Guid id, Guid? submittedBy) =>
        AnnounceSubmissions(context, modelType, [id], submittedBy);

    internal static async Task<bool> AnnounceSubmissions(ApplicationDbContext context, string modelType, IEnumerable<Guid> ids, Guid? submittedBy)
    {
        if (await Workflow(context, modelType) is not { } workflow) return false;
        if ((submittedBy ?? context.CurrentActorId) is not { } requester) return true;
        var open = ApprovalSteps.Start(workflow.Stages, () => new DocumentApproval(), DateTime.UtcNow);
        await ApprovalRoutingNotice.StageDocuments(context, modelType, ids, Type(modelType).Label, [requester], open);
        return true;
    }

    /// <summary>
    /// Records one decision, for the caller to save together with its own change. The caller has checked the permission and that
    /// the document can be decided.
    /// </summary>
    /// <returns>True when the caller should now change the document. False when it still waits for another stage, so only this is saved.</returns>
    internal static async Task<Result<bool>> Decide(ApplicationDbContext context, string modelType, Guid id, Guid actorId, ApprovalStatus decision, string comments = null)
    {
        var type = Type(modelType);
        if (type.HandedInByApproving && await Automatic(context, modelType, id, actorId, announce: false)) return true;
        comments = string.IsNullOrWhiteSpace(comments) ? null : comments.Trim();
        if (comments?.Length > 1000) return Error.Validation("Approval.Comments", "Keep the comment to 1,000 characters or fewer.");
        var document = await type.Waiting(context, id).AsNoTracking().FirstOrDefaultAsync();
        if (document is null) return Error.Conflict("Approval.Closed", "This is no longer waiting for a decision. Reload it.");
        var own = ApprovalDecision.OwnWork(document.RaisedBy, actorId);
        // Whoever raised it decides only with their own open stage, so never a type or a document without stages.
        if (own is not null && !type.Staged) return own;
        var local = type.SpansDepartments || (await ApprovalDepartmentScope.For(context, actorId)).Covers(document.DepartmentId);
        if (local && type.Staged && type.Reach is not null)
        {
            var reach = await type.Reach(context, actorId, await CurrentPermissionSet.Load(context, actorId));
            local = reach(document);
        }
        if (!local && (!type.Staged || type.Private)) return OtherDepartment;

        var now = DateTime.UtcNow;
        var apply = true;
        var deciderId = actorId;
        if (type.Staged)
        {
            var workflow = await Workflow(context, modelType);
            var rows = await context.DocumentApprovals.Where(row => row.ModelType == modelType && row.ModelId == id).ToListAsync();
            if (Round(modelType, id, rows, workflow, now) is { } round)
            {
                var (stage, delegator) = await StageOf(context, type, document, round, actorId, now, local);
                if (!local && stage is null) return OtherDepartment;
                if (stage is null) return NotTheirTurn;
                if (own is not null)
                {
                    if (delegator is not null) return own;
                    var keys = await CurrentPermissionSet.Load(context, actorId);
                    var needed = decision == ApprovalStatus.Approved ? type.Approve(document.Variant) : type.Reject(document.Variant);
                    if (!needed.All(keys.Contains))
                        return Error.Forbidden("Approval.Permission", "You do not have permission to decide this document.");
                }
                if (delegator is not null)
                {
                    deciderId = delegator.UserId;
                    var name = await new ApprovalDelegationService(context).NameOf(actorId);
                    comments = ApprovalDelegationService.OnBehalfComment(name, delegator, comments);
                    if (comments.Length > 1000) comments = comments[..1000];
                }
                apply = ApprovalSteps.Decide(round, stage, decision, deciderId, comments, now) || decision == ApprovalStatus.Rejected;
                if (!rows.Contains(round[0])) context.DocumentApprovals.AddRange(round);
                if (!apply)
                    await ApprovalRoutingNotice.Stage(context, modelType, id, $"{type.Label} {document.Code}".Trim(),
                        document.RaisedBy, round, now);
            }
            else if (!local) return OtherDepartment;
            else if (own is not null) return own;
        }
        context.ApprovalActionLogs.Add(new ApprovalActionLog { ModelId = id, UserId = deciderId, Status = decision, Comments = comments, CreatedAt = now });
        if (decision == ApprovalStatus.Rejected && type.TellsRequester)
            ApprovalDecision.TellRequester(context, modelType, id, $"{type.Label} {document.Code}", document.RaisedBy, actorId, comments);
        return apply;
    }

    /// <summary>Drops the signatures given so far, because what they were given for has changed. The log keeps them.</summary>
    internal static async Task Restart(ApplicationDbContext context, string modelType, Guid id)
    {
        var rows = await context.DocumentApprovals.Where(row => row.ModelType == modelType && row.ModelId == id).ToListAsync();
        if (Open(rows) is { } open) context.DocumentApprovals.RemoveRange(open);
    }

    /// <summary>Saves a signature that did not finish the approval.</summary>
    internal static async Task<Result> Save(ApplicationDbContext context)
    {
        try
        {
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception error) when (ApprovalDecision.IsConflict(error))
        {
            context.ChangeTracker.Clear();
            return Changed;
        }
    }

    internal static readonly Error Changed = Error.Conflict("Approval.Changed", "Someone else changed this while you were deciding. Reload it and try again.");

    /// <summary>
    /// What waits for this person. With <paramref name="viewerId"/>, what that person may decide for them: only documents with
    /// stages, because a permission is not delegated.
    /// </summary>
    internal static async Task<List<(DirectType Type, DirectDocument Document)>> Waiting(ApplicationDbContext context, Guid userId,
        IReadOnlyCollection<Guid> roleIds, Guid? viewerId = null, string only = null, Guid? documentId = null, bool sharedOnly = false)
    {
        var actorId = viewerId ?? userId;
        var delegated = actorId != userId;
        var keys = await CurrentPermissionSet.Load(context, actorId);
        var scope = await ApprovalDepartmentScope.For(context, userId, viewerId);
        var roles = await ApprovalRoles.Load(context, userId, roleIds, delegated);
        var now = DateTime.UtcNow;
        var found = new List<(DirectType, DirectDocument)>();
        foreach (var type in DirectApprovalTypes.All)
        {
            if (only is not null && type.Name != only || (delegated || sharedOnly) && !type.Staged) continue;
            if (sharedOnly && (roles.Shared.Count == 0 || type.Private)) continue;
            bool Holds(int variant) => type.Approve(variant).All(keys.Contains) || type.Reject(variant).All(keys.Contains);
            bool OtherPeopleRaised(DirectDocument document) => ApprovalDecision.OwnWork(document.RaisedBy, userId, actorId) is null;
            if (!type.Variants.Any(Holds)) continue;
            var reach = sharedOnly || type.Reach is null ? _ => true : await type.Reach(context, actorId, keys);
            bool Local(DirectDocument document) => !sharedOnly && (type.SpansDepartments || scope.Covers(document.DepartmentId)) && reach(document);
            var documents = (await type.Waiting(context, documentId).AsNoTracking().ToListAsync()).Where(document => Holds(document.Variant)
                && (Local(document) || type.Staged && !type.Private && roles.Shared.Count != 0)
                && (!delegated && type.Staged || OtherPeopleRaised(document))).ToList();
            if (documents.Count == 0) continue;
            if (type.Staged)
            {
                var workflow = await Workflow(context, type.Name);
                var ids = documents.Select(document => document.Id).ToList();
                var rows = (await context.DocumentApprovals.AsNoTracking().Where(row => row.ModelType == type.Name && ids.Contains(row.ModelId)).ToListAsync())
                    .ToLookup(row => row.ModelId);
                documents = documents.Where(document => Round(type.Name, document.Id, [.. rows[document.Id]], workflow, now) is { } round
                    ? AssignedStage(round, userId, roles, Local(document)) is not null
                    : Local(document) && !delegated && OtherPeopleRaised(document)).ToList();
            }
            found.AddRange(documents.Select(document => (type, document)));
        }
        return found;
    }

    /// <summary>Whether this person may decide it now, for themself or for somebody who delegated to them.</summary>
    internal static async Task<bool> MayDecide(ApplicationDbContext context, string modelType, Guid id, Guid actor)
    {
        if ((await Waiting(context, actor, null, only: modelType, documentId: id)).Count > 0) return true;
        foreach (var delegator in await new ApprovalDelegationService(context).ActiveDelegators(actor, DateTime.UtcNow))
            if ((await Waiting(context, delegator.UserId, delegator.RoleIds, actor, modelType, id)).Count > 0) return true;
        return false;
    }

    /// <summary>
    /// The waiting documents whose open stage is this person's own, by name or role. They may decide those even when they raised them.
    /// Pass only documents still waiting for a decision.
    /// </summary>
    internal static async Task<HashSet<Guid>> Named(ApplicationDbContext context, string modelType, IReadOnlyCollection<Guid> ids, Guid actorId)
    {
        if (ids.Count == 0 || !Type(modelType).Staged) return [];
        var roles = await context.UserRoles.Where(link => link.UserId == actorId).Select(link => link.RoleId).ToListAsync();
        var workflow = await Workflow(context, modelType);
        var rows = (await context.DocumentApprovals.AsNoTracking().Where(row => row.ModelType == modelType && ids.Contains(row.ModelId)).ToListAsync())
            .ToLookup(row => row.ModelId);
        return ids.Where(id => Round(modelType, id, [.. rows[id]], workflow, DateTime.UtcNow) is { } round
            && ApprovalSteps.Current(round, actorId, roles) is not null).ToHashSet();
    }

    internal static async Task<bool> Named(ApplicationDbContext context, string modelType, Guid id, Guid actorId) =>
        (await Named(context, modelType, [id], actorId)).Count > 0;

    /// <summary>The people and roles whose stage is open now, over every document waiting here.</summary>
    internal static async Task<List<ResponsibleApprovalStage>> OpenStages(ApplicationDbContext context)
    {
        var now = DateTime.UtcNow;
        var open = new List<ResponsibleApprovalStage>();
        foreach (var type in DirectApprovalTypes.All.Where(type => type.Staged))
        {
            if (await Workflow(context, type.Name) is not { } workflow) continue;
            var ids = (await type.Waiting(context, null).AsNoTracking().ToListAsync()).Select(document => document.Id).ToList();
            var rows = (await context.DocumentApprovals.AsNoTracking().Where(row => row.ModelType == type.Name && ids.Contains(row.ModelId)).ToListAsync())
                .ToLookup(row => row.ModelId);
            open.AddRange(ids.SelectMany(id => Round(type.Name, id, [.. rows[id]], workflow, now))
                .Where(stage => stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue));
        }
        return open;
    }

    private static async Task<(Guid Id, List<ApprovalStage> Stages)?> Workflow(ApplicationDbContext context, string modelType)
    {
        var id = await context.Approvals.Where(item => item.ItemType == modelType).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();
        if (id is not { } approvalId) return null;
        var stages = await context.ApprovalStages.AsNoTracking().Where(stage => stage.ApprovalId == approvalId).OrderBy(stage => stage.Order).ToListAsync();
        return stages.Count == 0 ? null : (approvalId, stages);
    }

    /// <summary>
    /// The round still open, or a new one from the workflow. Null when there is neither: a document submitted while there was a
    /// workflow that has since been removed, or before this type had any. Then anyone with the permission decides.
    /// </summary>
    private static List<DocumentApproval> Round(string modelType, Guid id, List<DocumentApproval> rows, (Guid Id, List<ApprovalStage> Stages)? workflow, DateTime now)
    {
        if (Open(rows) is { } open) return open;
        if (workflow is not { } flow) return null;
        var number = rows.Count == 0 ? 1 : rows.Max(row => row.Round) + 1;
        return ApprovalSteps.Start(flow.Stages, () => new DocumentApproval { ModelType = modelType, ModelId = id, Round = number, ApprovalId = flow.Id }, now);
    }

    private static List<DocumentApproval> Open(List<DocumentApproval> rows)
    {
        if (rows.Count == 0) return null;
        var latest = rows.Max(row => row.Round);
        var round = rows.Where(row => row.Round == latest).ToList();
        return ApprovalSteps.Waiting(round) ? round : null;
    }

    private static DocumentApproval AssignedStage(List<DocumentApproval> round, Guid actor, ApprovalRoles roles, bool local) =>
        ApprovalSteps.Open(round, actor, roles.Current).FirstOrDefault(stage => local || roles.AcrossDepartments(stage));

    /// <summary>For document pages with their own department guard. A permission alone never widens that guard.</summary>
    internal static async Task<bool> SharedStage(ApplicationDbContext context, string modelType, Guid id, Guid actor) =>
        (await Waiting(context, actor, null, only: modelType, documentId: id, sharedOnly: true)).Count != 0;

    /// <summary>This person's own stage, or the stage of somebody who delegated to them.</summary>
    private static async Task<(DocumentApproval Stage, ActingIdentity Delegator)> StageOf(ApplicationDbContext context, DirectType type, DirectDocument document,
        List<DocumentApproval> round, Guid actorId, DateTime now, bool local)
    {
        var roles = await ApprovalRoles.Load(context, actorId);
        if (AssignedStage(round, actorId, roles, local) is { } own) return (own, null);
        if (!local) return (null, null);
        foreach (var delegator in await new ApprovalDelegationService(context).ActiveDelegators(actorId, now))
            if (ApprovalSteps.Current(round, delegator.UserId, delegator.RoleIds) is { } theirs
                && ApprovalDecision.OwnWork(document.RaisedBy, delegator.UserId) is null
                && (type.Private || (await ApprovalDepartmentScope.For(context, delegator.UserId, actorId)).Covers(document.DepartmentId)))
                return (theirs, delegator);
        return (null, null);
    }

    internal static readonly Error OtherDepartment =
        Error.Forbidden("Approval.Department", "This belongs to another department, so it is not yours to decide.");
    private static readonly Error NotTheirTurn =
        Error.Forbidden("Approval.Unauthorized", "This is waiting for another approver in its workflow.");
}
