using APP.Extensions;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.QcWorksheets;
using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

internal enum RndDocumentTask { View, Create, Edit, Review, Approve }

internal static class RndDocumentKinds
{
    internal static string Prefix(RndDocumentKind kind) => kind switch
    {
        RndDocumentKind.ProductDesign => "RPD", RndDocumentKind.Procedure => "RPR", RndDocumentKind.StabilityProtocol => "RSP",
        RndDocumentKind.TransferProtocol => "RTP", RndDocumentKind.TransferReport => "RTR", _ => "RDR",
    };

    /// <summary>The one permission for this task on this kind of document.</summary>
    internal static string Key(RndDocumentKind kind, RndDocumentTask task) => (kind, task) switch
    {
        (RndDocumentKind.ProductDesign, RndDocumentTask.View) => PermissionKeys.CanViewRndProductDesigns,
        (RndDocumentKind.ProductDesign, RndDocumentTask.Create) => PermissionKeys.CanCreateRndProductDesign,
        (RndDocumentKind.ProductDesign, RndDocumentTask.Edit) => PermissionKeys.CanEditRndProductDesign,
        (RndDocumentKind.ProductDesign, RndDocumentTask.Review) => PermissionKeys.CanReviewRndProductDesign,
        (RndDocumentKind.ProductDesign, RndDocumentTask.Approve) => PermissionKeys.CanApproveRndProductDesign,
        (RndDocumentKind.Procedure, RndDocumentTask.View) => PermissionKeys.CanViewRndProcedures,
        (RndDocumentKind.Procedure, RndDocumentTask.Create) => PermissionKeys.CanCreateRndProcedure,
        (RndDocumentKind.Procedure, RndDocumentTask.Edit) => PermissionKeys.CanEditRndProcedure,
        (RndDocumentKind.Procedure, RndDocumentTask.Review) => PermissionKeys.CanReviewRndProcedure,
        (RndDocumentKind.Procedure, RndDocumentTask.Approve) => PermissionKeys.CanApproveRndProcedure,
        (RndDocumentKind.StabilityProtocol, RndDocumentTask.View) => PermissionKeys.CanViewRndStabilityProtocols,
        (RndDocumentKind.StabilityProtocol, RndDocumentTask.Create) => PermissionKeys.CanCreateRndStabilityProtocol,
        (RndDocumentKind.StabilityProtocol, RndDocumentTask.Edit) => PermissionKeys.CanEditRndStabilityProtocol,
        (RndDocumentKind.StabilityProtocol, RndDocumentTask.Review) => PermissionKeys.CanReviewRndStabilityProtocol,
        (RndDocumentKind.StabilityProtocol, RndDocumentTask.Approve) => PermissionKeys.CanApproveRndStabilityProtocol,
        (RndDocumentKind.TransferProtocol, RndDocumentTask.View) => PermissionKeys.CanViewRndTransferProtocols,
        (RndDocumentKind.TransferProtocol, RndDocumentTask.Create) => PermissionKeys.CanCreateRndTransferProtocol,
        (RndDocumentKind.TransferProtocol, RndDocumentTask.Edit) => PermissionKeys.CanEditRndTransferProtocol,
        (RndDocumentKind.TransferProtocol, RndDocumentTask.Review) => PermissionKeys.CanReviewRndTransferProtocol,
        (RndDocumentKind.TransferProtocol, RndDocumentTask.Approve) => PermissionKeys.CanApproveRndTransferProtocol,
        (RndDocumentKind.TransferReport, RndDocumentTask.View) => PermissionKeys.CanViewRndTransferReports,
        (RndDocumentKind.TransferReport, RndDocumentTask.Create) => PermissionKeys.CanCreateRndTransferReport,
        (RndDocumentKind.TransferReport, RndDocumentTask.Edit) => PermissionKeys.CanEditRndTransferReport,
        (RndDocumentKind.TransferReport, RndDocumentTask.Review) => PermissionKeys.CanReviewRndTransferReport,
        (RndDocumentKind.TransferReport, RndDocumentTask.Approve) => PermissionKeys.CanApproveRndTransferReport,
        (RndDocumentKind.DevelopmentReport, RndDocumentTask.View) => PermissionKeys.CanViewRndDevelopmentReports,
        (RndDocumentKind.DevelopmentReport, RndDocumentTask.Create) => PermissionKeys.CanCreateRndDevelopmentReport,
        (RndDocumentKind.DevelopmentReport, RndDocumentTask.Edit) => PermissionKeys.CanEditRndDevelopmentReport,
        (RndDocumentKind.DevelopmentReport, RndDocumentTask.Review) => PermissionKeys.CanReviewRndDevelopmentReport,
        (RndDocumentKind.DevelopmentReport, RndDocumentTask.Approve) => PermissionKeys.CanApproveRndDevelopmentReport,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown R&D document kind."),
    };
}

/// <inheritdoc />
public sealed class RndDocumentService(ApplicationDbContext context, IQcSignatureService signatures, IRndDossierService dossier) : IRndDocumentService
{
    private static bool IsOpen(RndDocument document) => document.Status is RndDocumentStatus.Draft or RndDocumentStatus.InReview or RndDocumentStatus.Reviewed;

    private async Task<Result<T>> Change<T>(Guid id, Guid userId, RndDocumentTask task, Func<RndWork, RndDocument, Task<Result<T>>> change)
    {
        var found = await context.RndDocuments.AsNoTracking().Where(item => item.Id == id && item.DeletedAt == null)
            .Select(item => new { item.RndProjectId, item.Kind }).SingleOrDefaultAsync();
        if (found is null) return RndErrors.NotFound;
        return await RndWork.Run<T>(context, found.RndProjectId, userId, RndDocumentKinds.Key(found.Kind, task), async work =>
        {
            if (work.Project.Status is RndProjectStatus.Completed or RndProjectStatus.Cancelled)
                return RndErrors.State("ProjectClosed", "The project is closed, so its documents can no longer change.");
            // Starting a trial locks the same row to fix the version, so a save can never slip in behind it.
            if (context.Database.IsRelational()) await context.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "RndDocuments" WHERE "Id" = {id} FOR UPDATE""");
            return await change(work, await context.RndDocuments.SingleAsync(item => item.Id == id));
        });
    }

    private async Task<Result> Change(Guid id, Guid userId, RndDocumentTask task, Func<RndWork, RndDocument, Task<Error>> change)
    {
        var result = await Change<bool>(id, userId, task, async (work, document) =>
            await change(work, document) is { } refused ? Result.Failure<bool>(refused) : Result.Success(true));
        return result.IsFailure ? Result.Failure(result.Errors) : Result.Success();
    }

    private static string Name(RndDocument document) => $"{document.Code} version {document.Version}";

    public Task<Result<Guid>> Create(CreateRndDocumentRequest request, Guid userId)
    {
        if (!Enum.IsDefined(request.Kind)) return Task.FromResult<Result<Guid>>(RndErrors.Invalid("Kind", "Choose the kind of document."));
        return RndWork.Run<Guid>(context, request.RndProjectId, userId, RndDocumentKinds.Key(request.Kind, RndDocumentTask.Create), async work =>
        {
            // The profile and first risks are written while the idea is still being judged. Everything else waits for an approved project.
            var early = request.Kind == RndDocumentKind.ProductDesign && work.Project.Status == RndProjectStatus.FeasibilityReview;
            if (!early && work.Inactive() is { } inactive) return inactive;
            if (string.IsNullOrWhiteSpace(request.Title)) return RndErrors.Invalid("Title", "Give the document a title.");
            if (RndDocumentRules.Malformed(request.Kind, request.Content) is { } malformed) return malformed;
            if (await Subject(work, request) is { } wrong) return wrong;

            var document = new RndDocument
            {
                Id = Guid.NewGuid(), RndProjectId = work.Project.Id, Kind = request.Kind, Version = 1, Title = request.Title.Trim(), AuthorId = userId,
                RndFormulationId = request.Kind == RndDocumentKind.Procedure ? request.RndFormulationId : null,
                RndTechnologyTransferId = request.Kind is RndDocumentKind.TransferProtocol or RndDocumentKind.TransferReport ? request.RndTechnologyTransferId : null,
                Code = await RndCodes.Next(context, RndDocumentKinds.Prefix(request.Kind), context.RndDocuments.IgnoreQueryFilters().Select(item => item.Code)),
            };
            Put(document, request.Content);
            context.RndDocuments.Add(document);
            work.Log(RndAction.DocumentCreated, RndSubject.Document, document.Id, $"Created {document.Code}, {document.Title}.");
            return document.Id;
        });
    }

    private async Task<Error> Subject(RndWork work, CreateRndDocumentRequest request)
    {
        var same = context.RndDocuments.Where(item => item.Kind == request.Kind && item.DeletedAt == null && item.Status != RndDocumentStatus.Withdrawn);
        switch (request.Kind)
        {
            case RndDocumentKind.Procedure:
                return await FormulaProblem(work, request.RndFormulationId);
            case RndDocumentKind.ProductDesign or RndDocumentKind.DevelopmentReport:
                return await same.AnyAsync(item => item.RndProjectId == work.Project.Id)
                    ? RndErrors.State("Exists", $"This project already has a {RndDocumentRules.Words(request.Kind.ToString())}. Create a new version of it.") : null;
            case RndDocumentKind.TransferProtocol or RndDocumentKind.TransferReport:
                var transfer = await context.RndTechnologyTransfers.SingleOrDefaultAsync(item => item.Id == request.RndTechnologyTransferId && item.RndProjectId == work.Project.Id);
                if (transfer is null) return RndErrors.Invalid("Transfer", "Choose a transfer on this project.");
                var expected = request.Kind == RndDocumentKind.TransferProtocol ? RndTechnologyTransferStatus.Preparing : RndTechnologyTransferStatus.InProgress;
                if (transfer.Status != expected)
                    return RndErrors.State("TransferStatus", expected == RndTechnologyTransferStatus.Preparing
                        ? "The protocol is written before the transfer starts." : "The report is written while the transfer is in progress.");
                return await same.AnyAsync(item => item.RndTechnologyTransferId == transfer.Id)
                    ? RndErrors.State("Exists", "This transfer already has this document. Create a new version of it.") : null;
            default: return null;
        }
    }

    private async Task<Error> FormulaProblem(RndWork work, Guid? formulationId) =>
        await context.RndFormulations.AnyAsync(item => item.Id == formulationId && item.RndProjectId == work.Project.Id && item.DeletedAt == null)
            ? null : RndErrors.Invalid("Formula", "Choose the formula on this project that the procedure makes.");

    private static void Put(RndDocument document, RndDocumentContent content)
    {
        // Written by the server at submission, so a caller cannot supply its own version of the record.
        if (content.DevelopmentReport is { } report) report.RecordJson = null;
        document.ContentJson = RndJson.Write(content);
        document.ContentHash = RndJson.Hash(document.ContentJson);
    }

    public Task<Result> Save(Guid id, SaveRndDocumentRequest request, Guid userId) =>
        Change(id, userId, RndDocumentTask.Edit, async (work, document) =>
        {
            if (document.Status != RndDocumentStatus.Draft) return RndErrors.State("NotDraft", "Only a draft can be changed. Create a new version instead.");
            if (document.LockedAt is not null) return RndErrors.State("Locked", "A trial has used this version, so it cannot change. Create a new version instead.");
            if (request.LoadedHash != document.ContentHash)
                return RndErrors.State("Changed", "Someone else saved this document after you opened it. Reload it before saving.");
            if (string.IsNullOrWhiteSpace(request.Title)) return RndErrors.Invalid("Title", "Give the document a title.");
            if (RndDocumentRules.Malformed(document.Kind, request.Content) is { } malformed) return malformed;
            if (document.Kind == RndDocumentKind.Procedure)
            {
                if (await FormulaProblem(work, request.RndFormulationId) is { } wrong) return wrong;
                document.RndFormulationId = request.RndFormulationId;
            }
            document.Title = request.Title.Trim();
            Put(document, request.Content);
            work.Log(RndAction.DocumentSaved, RndSubject.Document, id, $"Saved {Name(document)}. Fingerprint {document.ContentHash[..12]}.");
            return null;
        });

    public Task<Result> Submit(Guid id, Guid userId) =>
        Change(id, userId, RndDocumentTask.Edit, async (work, document) =>
        {
            if (document.Status != RndDocumentStatus.Draft) return RndErrors.State("NotDraft", "Only a draft can be submitted.");
            if (await context.RndDocuments.AnyAsync(item => item.Code == document.Code && item.Version > document.Version && item.Status != RndDocumentStatus.Withdrawn))
                return RndErrors.State("Newer", "A newer version exists. Submit that one.");
            var content = RndJson.Read<RndDocumentContent>(document.ContentJson);
            if (RndDocumentRules.Incomplete(document.Kind, content) is { } incomplete) return incomplete;
            if (document.Kind == RndDocumentKind.TransferReport && await ReportProblem(document, content.TransferReport) is { } wrong) return wrong;
            if (document.Kind == RndDocumentKind.DevelopmentReport)
            {
                var record = await dossier.Compile(work.Project.Id);
                if (record.IsFailure) return record.Error;
                content.DevelopmentReport.RecordJson = RndJson.Write(record.Value);
                document.ContentJson = RndJson.Write(content);
                document.ContentHash = RndJson.Hash(document.ContentJson);
            }
            (document.Status, document.SubmittedAt, document.SubmittedById) = (RndDocumentStatus.InReview, work.Now, userId);
            work.Log(RndAction.DocumentSubmitted, RndSubject.Document, id, $"Sent {Name(document)} for review.");
            await RndAlerts.Ask(context, NotificationType.RndWorkAnswered, RndDocumentKinds.Key(document.Kind, RndDocumentTask.Review), userId, $"{document.Code} waits for your review.");
            return null;
        });

    /// <summary>The report must answer exactly the criteria that were agreed before the work began.</summary>
    private async Task<Error> ReportProblem(RndDocument document, RndTransferReportContent report)
    {
        var json = await context.RndDocuments.Where(item => item.RndTechnologyTransferId == document.RndTechnologyTransferId
            && item.Kind == RndDocumentKind.TransferProtocol && item.Status == RndDocumentStatus.Approved).Select(item => item.ContentJson).SingleOrDefaultAsync();
        if (json is null) return RndErrors.State("Protocol", "The transfer has no approved protocol.");
        var agreed = RndJson.Read<RndDocumentContent>(json).TransferProtocol.Criteria.Select(item => item.Key).ToHashSet();
        return agreed.SetEquals(report.Results.Select(item => item.Key)) ? null
            : RndErrors.State("Criteria", $"Answer every criterion in the protocol and no others: {string.Join(", ", agreed)}.");
    }

    public Task<Result> SendBack(Guid id, RndTrialReasonRequest request, Guid userId) =>
        Change(id, userId, RndDocumentTask.Review, (work, document) =>
        {
            if (document.Status is not (RndDocumentStatus.InReview or RndDocumentStatus.Reviewed))
                return Task.FromResult(RndErrors.State("NotInReview", "This document is not waiting for review or approval."));
            if (string.IsNullOrWhiteSpace(request.Reason)) return Task.FromResult(RndErrors.Invalid("Reason", "Say what must be changed."));
            document.Status = RndDocumentStatus.Draft;
            (document.SubmittedAt, document.SubmittedById, document.ReviewedAt, document.ReviewedById) = (null, null, null, null);
            work.Log(RndAction.DocumentSentBack, RndSubject.Document, id, $"Sent {Name(document)} back to its author.", request.Reason.Trim());
            return Task.FromResult<Error>(null);
        });

    public async Task<Result> Review(Guid id, SignRndRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Change(id, userId, RndDocumentTask.Review, async (work, document) =>
        {
            if (document.Status != RndDocumentStatus.InReview) return RndErrors.State("NotInReview", "This document is not waiting for review.");
            if (await Wrote(document, userId)) return RndErrors.State("ReviewOwn", "You wrote part of this document, so someone else must review it.");
            (document.Status, document.ReviewedAt, document.ReviewedById) = (RndDocumentStatus.Reviewed, work.Now, userId);
            work.Log(RndAction.DocumentReviewed, RndSubject.Document, id, $"Reviewed {Name(document)}.", request.Comment?.Trim());
            await RndAlerts.Ask(context, NotificationType.RndWorkAnswered, RndDocumentKinds.Key(document.Kind, RndDocumentTask.Approve), userId, $"{document.Code} was reviewed and waits for your approval.");
            Sign(work, document, RndSignatureMeaning.DocumentReviewed, request.Comment);
            return null;
        });
    }

    public async Task<Result> Approve(Guid id, SignRndRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Change(id, userId, RndDocumentTask.Approve, async (work, document) =>
        {
            if (document.Status != RndDocumentStatus.Reviewed) return RndErrors.State("NotReviewed", "A document must be reviewed before it is approved.");
            if (await Wrote(document, userId)) return RndErrors.State("ApproveOwn", "You wrote part of this document, so someone else must approve it.");
            if (document.ReviewedById == userId) return RndErrors.State("ApproveReviewed", "You reviewed this document, so someone else must approve it.");
            (document.Status, document.ApprovedAt, document.ApprovedById) = (RndDocumentStatus.Approved, work.Now, userId);
            foreach (var earlier in await context.RndDocuments.Where(item => item.Code == document.Code && item.Version < document.Version
                && item.Status != RndDocumentStatus.Withdrawn && item.Status != RndDocumentStatus.Superseded).ToListAsync())
                earlier.Status = RndDocumentStatus.Superseded;
            work.Log(RndAction.DocumentApproved, RndSubject.Document, id, $"Approved {Name(document)}.", request.Comment?.Trim());
            RndAlerts.Tell(context, document.CreatedById, userId, $"{document.Code} version {document.Version} was approved.");
            Sign(work, document, RndSignatureMeaning.DocumentApproved, request.Comment);
            return null;
        });
    }

    private static void Sign(RndWork work, RndDocument document, RndSignatureMeaning meaning, string comment) =>
        work.Sign(meaning, RndSubject.Document, document.Id, Name(document), new { document.Title, document.Kind, document.ContentHash, Comment = comment?.Trim() });

    /// <summary>The author, whoever sent it for review, and everyone who saved it.</summary>
    private async Task<bool> Wrote(RndDocument document, Guid userId) =>
        document.AuthorId == userId || document.SubmittedById == userId || await context.RndEvents.AnyAsync(item => item.Subject == RndSubject.Document
            && item.SubjectId == document.Id && item.ActorId == userId && (item.Action == RndAction.DocumentSaved || item.Action == RndAction.DocumentCreated));

    public Task<Result<Guid>> NewVersion(Guid id, RndTrialReasonRequest request, Guid userId) =>
        Change<Guid>(id, userId, RndDocumentTask.Create, async (work, document) =>
        {
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndErrors.Invalid("Reason", "Say why a new version is needed.");
            if (document.Status != RndDocumentStatus.Approved && document.LockedAt is null)
                return RndErrors.State("NoNewVersion", "Change the draft itself. A new version starts from one that is approved or has been used by a trial.");
            if (await context.RndDocuments.AnyAsync(item => item.Code == document.Code && item.Version > document.Version && item.Status != RndDocumentStatus.Withdrawn))
                return RndErrors.State("Newer", "A newer version already exists.");
            if (document.Kind == RndDocumentKind.TransferProtocol && await context.RndTechnologyTransfers.AnyAsync(item => item.Id == document.RndTechnologyTransferId
                && item.Status != RndTechnologyTransferStatus.Preparing && item.Status != RndTechnologyTransferStatus.InProgress))
                return RndErrors.State("TransferStatus", "The transfer is closed.");

            var next = new RndDocument
            {
                Id = Guid.NewGuid(), RndProjectId = document.RndProjectId, Kind = document.Kind, Code = document.Code, Title = document.Title, AuthorId = userId,
                Version = await context.RndDocuments.IgnoreQueryFilters().Where(item => item.Code == document.Code).MaxAsync(item => item.Version) + 1,
                SupersedesId = document.Id, ChangeReason = request.Reason.Trim(), RndFormulationId = document.RndFormulationId,
                RndTechnologyTransferId = document.RndTechnologyTransferId,
            };
            Put(next, RndJson.Read<RndDocumentContent>(document.ContentJson));
            context.RndDocuments.Add(next);
            work.Log(RndAction.DocumentCreated, RndSubject.Document, next.Id, $"Created {Name(next)} from version {document.Version}.", next.ChangeReason);
            return next.Id;
        });

    public Task<Result> Withdraw(Guid id, RndTrialReasonRequest request, Guid userId) =>
        Change(id, userId, RndDocumentTask.Edit, (work, document) =>
        {
            if (!IsOpen(document)) return Task.FromResult(RndErrors.State("NotOpen", "Only a document that is not yet approved can be withdrawn."));
            if (document.LockedAt is not null) return Task.FromResult(RndErrors.State("Locked", "A trial has used this version, so it stays in the record."));
            if (string.IsNullOrWhiteSpace(request.Reason)) return Task.FromResult(RndErrors.Invalid("Reason", "Say why it is being withdrawn."));
            document.Status = RndDocumentStatus.Withdrawn;
            work.Log(RndAction.DocumentWithdrawn, RndSubject.Document, id, $"Withdrew {Name(document)}.", request.Reason.Trim());
            return Task.FromResult<Error>(null);
        });

    // Without IgnoreAutoIncludes every one of the four people pulls in their department's warehouses, locations, racks
    // and shelves in the same query, multiplying the rows read for each document. Only the people's names are shown.
    internal static IQueryable<RndDocument> Summaries(ApplicationDbContext context) => context.RndDocuments.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
        .Where(item => item.DeletedAt == null)
        .Include(item => item.RndProject).Include(item => item.RndFormulation).Include(item => item.Author).Include(item => item.SubmittedBy)
        .Include(item => item.ReviewedBy).Include(item => item.ApprovedBy);

    /// <summary>
    /// Reads only what a list row shows: no document content, and the project's code and title, the formula version and
    /// each person's name fields instead of whole records.
    /// </summary>
    private static IQueryable<RndDocument> ListRows(IQueryable<RndDocument> query) => query.Select(item => new RndDocument
    {
        Id = item.Id, RndProjectId = item.RndProjectId, Kind = item.Kind, Code = item.Code, Version = item.Version, Title = item.Title, Status = item.Status,
        ChangeReason = item.ChangeReason, SupersedesId = item.SupersedesId, RndFormulationId = item.RndFormulationId, RndTechnologyTransferId = item.RndTechnologyTransferId,
        LockedAt = item.LockedAt, CreatedAt = item.CreatedAt, SubmittedAt = item.SubmittedAt, ReviewedAt = item.ReviewedAt, ApprovedAt = item.ApprovedAt,
        RndProject = new RndProject { Code = item.RndProject.Code, Title = item.RndProject.Title },
        RndFormulation = item.RndFormulation == null ? null : new RndFormulation { Version = item.RndFormulation.Version },
        Author = new User { Id = item.Author.Id, FirstName = item.Author.FirstName, LastName = item.Author.LastName, UserName = item.Author.UserName, Email = item.Author.Email },
        SubmittedBy = item.SubmittedBy == null ? null : new User { Id = item.SubmittedBy.Id, FirstName = item.SubmittedBy.FirstName, LastName = item.SubmittedBy.LastName, UserName = item.SubmittedBy.UserName, Email = item.SubmittedBy.Email },
        ReviewedBy = item.ReviewedBy == null ? null : new User { Id = item.ReviewedBy.Id, FirstName = item.ReviewedBy.FirstName, LastName = item.ReviewedBy.LastName, UserName = item.ReviewedBy.UserName, Email = item.ReviewedBy.Email },
        ApprovedBy = item.ApprovedBy == null ? null : new User { Id = item.ApprovedBy.Id, FirstName = item.ApprovedBy.FirstName, LastName = item.ApprovedBy.LastName, UserName = item.ApprovedBy.UserName, Email = item.ApprovedBy.Email },
    });

    internal static RndDocumentSummaryDto Summary(RndDocument item) => Fill(new RndDocumentSummaryDto(), item);

    private static T Fill<T>(T row, RndDocument item) where T : RndDocumentSummaryDto
    {
        (row.Id, row.RndProjectId, row.ProjectCode, row.ProjectTitle) = (item.Id, item.RndProjectId, item.RndProject?.Code, item.RndProject?.Title);
        (row.Kind, row.Code, row.Version, row.Title, row.Status) = (item.Kind, item.Code, item.Version, item.Title, item.Status);
        (row.ChangeReason, row.SupersedesId, row.RndFormulationId, row.FormulaVersion) = (item.ChangeReason, item.SupersedesId, item.RndFormulationId, item.RndFormulation?.Version);
        (row.RndTechnologyTransferId, row.LockedAt, row.CreatedAt, row.Author) = (item.RndTechnologyTransferId, item.LockedAt, item.CreatedAt, RndPeople.Person(item.Author));
        (row.SubmittedAt, row.SubmittedBy) = (item.SubmittedAt, RndPeople.Person(item.SubmittedBy));
        (row.ReviewedAt, row.ReviewedBy) = (item.ReviewedAt, RndPeople.Person(item.ReviewedBy));
        (row.ApprovedAt, row.ApprovedBy) = (item.ApprovedAt, RndPeople.Person(item.ApprovedBy));
        return row;
    }

    public async Task<Result<Paginateable<IEnumerable<RndDocumentSummaryDto>>>> GetDocuments(
        int page, int pageSize, string searchQuery, RndDocumentKind kind, RndDocumentStatus? status, Guid? projectId, Guid userId)
    {
        if (!Enum.IsDefined(kind)) return RndErrors.Invalid("Kind", "Choose the kind of document.");
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(RndDocumentKinds.Key(kind, RndDocumentTask.View))) return RndErrors.NotAllowed;
        var query = Summaries(context).Where(item => item.Kind == kind);
        if (status is { } state) query = query.Where(item => item.Status == state);
        if (projectId is { } project) query = query.Where(item => item.RndProjectId == project);
        if (!string.IsNullOrWhiteSpace(searchQuery)) query = query.WhereSearch(searchQuery, item => item.Code, item => item.Title);
        return await PaginationHelper.GetPaginatedResultAsync(ListRows(query.OrderByDescending(item => item.CreatedAt)), page, pageSize, Summary);
    }

    public async Task<Result<RndDocumentDto>> GetDocument(Guid id, Guid userId)
    {
        var document = await Summaries(context).SingleOrDefaultAsync(item => item.Id == id);
        if (document is null) return RndErrors.NotFound;
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(RndDocumentKinds.Key(document.Kind, RndDocumentTask.View))) return RndErrors.NotAllowed;
        var versions = await ListRows(Summaries(context).Where(item => item.Code == document.Code).OrderByDescending(item => item.Version)).ToListAsync();
        var (signed, events) = await RndLedger.For(context, RndSubject.Document, id);
        var row = Fill(new RndDocumentDto(), document);
        (row.Content, row.ContentHash, row.Versions, row.Signatures, row.Events) =
            (RndJson.Read<RndDocumentContent>(document.ContentJson), document.ContentHash, versions.Select(Summary).ToList(), signed, events);
        row.Signers = await APP.Services.Reviews.DocumentSigners.Of(context, document);
        return row;
    }
}
