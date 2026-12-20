using APP.Extensions;
using APP.IRepository;
using APP.Services.Reviews;
using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Reviews;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Costing;

public sealed partial class CostingPriceListService(ApplicationDbContext context, IApprovalRepository approvals, TimeProvider clock = null)
{
    public const string ModelType = "CostingPriceList";
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
    private static Error Missing => Error.NotFound("CostingPriceList.NotFound", "Price-list revision not found.");

    /// <summary>Every active product packing style. Division and department only narrow what is shown.</summary>
    public async Task<Paginateable<IEnumerable<CostingPackingOptionDto>>> Options(Division? division, Guid? departmentId, int page, int pageSize, string search)
    {
        var query = context.ProductPackings.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(pack => pack.DeletedAt == null && pack.Product.DeletedAt == null);
        if (division.HasValue) query = query.Where(pack => pack.Product.Division == division.Value);
        if (departmentId.HasValue) query = query.Where(pack => pack.Product.DepartmentId == departmentId);
        if (!string.IsNullOrWhiteSpace(search)) query = query.WhereSearch(search, pack => pack.Name, pack => pack.Product.Name, pack => pack.Product.Code);
        var rows = query.OrderBy(pack => pack.Product.Name).ThenBy(pack => pack.Name).ThenBy(pack => pack.Id).Select(pack => new CostingPackingOptionDto
        { ProductId = pack.ProductId, ProductPackingId = pack.Id, ProductCode = pack.Product.Code, ProductName = pack.Product.Name, PackingStyle = pack.Name,
          DepartmentId = pack.Product.DepartmentId, DepartmentName = pack.Product.Department == null ? null : pack.Product.Department.Name,
          Division = pack.Product.Division });
        return await PaginationHelper.GetPaginatedResultAsync(rows, Math.Max(1, page), Math.Clamp(pageSize, 1, 100), row => row);
    }

    private IQueryable<CostingPriceList> ActiveRevisions => context.CostingPriceLists.AsNoTracking().Where(list => list.DeletedAt == null);

    /// <summary>Open revisions of one chain: the master when <paramref name="division"/> is null, otherwise that earlier division list.</summary>
    private IQueryable<CostingPriceList> OpenRevisions(Division? division) => AnyOpenRevisions.Where(list => list.Division == division);

    private IQueryable<CostingPriceList> AnyOpenRevisions => ActiveRevisions.Where(list =>
        list.Status == CostingPriceListStatus.Draft || list.Status == CostingPriceListStatus.Pending);

    private IQueryable<CostingPriceList> MasterRevisions => ActiveRevisions.Where(list => list.Division == null);

    internal static IQueryable<CostingPriceList> ApprovedCorrections(ApplicationDbContext db, DateTime asOf) =>
        db.CostingPriceLists.AsNoTracking().Where(list => list.CorrectionOfId.HasValue && list.DeletedAt == null
            && list.Status == CostingPriceListStatus.Approved && list.ApprovedAt <= asOf)
            .OrderByDescending(list => list.ApprovedAt).ThenByDescending(list => list.Id);

    internal static async Task<Guid> PublishedSnapshotId(ApplicationDbContext db, Guid revisionId, DateTime asOf) =>
        await ApprovedCorrections(db, asOf).Where(list => list.CorrectionOfId == revisionId)
            .Select(list => (Guid?)list.Id).FirstOrDefaultAsync() ?? revisionId;

    private IQueryable<CostingPriceListSummaryDto> Summaries(IQueryable<CostingPriceList> revisions, DateTime asOf)
    {
        var approvedCorrections = ApprovedCorrections(context, asOf);
        var history = context.CostingPriceLists.IgnoreQueryFilters();
        return from list in revisions
               let copy = approvedCorrections.FirstOrDefault(item => item.CorrectionOfId == list.Id)
               select new CostingPriceListSummaryDto
               {
                   Id = list.Id, Division = list.Division, RevisionNumber = list.RevisionNumber,
                   DocumentNumber = copy == null ? list.DocumentNumber : copy.DocumentNumber,
                   RevisionReason = copy == null ? list.RevisionReason : copy.RevisionReason,
                   PreviousRevisionId = list.PreviousRevisionId,
                   SupersedesRevision = history.Where(previous => previous.Id == list.PreviousRevisionId)
                       .Select(previous => (int?)previous.RevisionNumber).FirstOrDefault(),
                   EffectiveFrom = list.EffectiveFrom, Status = list.Status, Version = list.Version,
                   LineCount = context.CostingPriceListLines.Count(line => line.DeletedAt == null
                       && line.CostingPriceListId == (copy == null ? list.Id : copy.Id)),
                   CreatedAt = list.CreatedAt, ApprovedAt = list.ApprovedAt,
                   PreparedBy = list.CreatedBy == null || list.CreatedBy.DeletedAt != null
                       ? null : (list.CreatedBy.FirstName + " " + list.CreatedBy.LastName).Trim(),
               };
    }

    /// <summary>The consolidated master's revisions, or with a division the earlier Beta or Non-Beta list kept as history.</summary>
    public async Task<CostingPriceListPageDto> List(Division? division, int page, int pageSize, string search)
    {
        var now = Now;
        var divisionRevisions = ActiveRevisions.Where(list => list.Division == division && list.CorrectionOfId == null);
        var query = Summaries(divisionRevisions, now);
        if (!string.IsNullOrWhiteSpace(search)) query = query.WhereSearch(search, list => list.DocumentNumber, list => list.RevisionReason);
        var result = await PaginationHelper.GetPaginatedResultAsync(query.OrderByDescending(list => list.RevisionNumber),
            Math.Max(1, page), Math.Clamp(pageSize, 1, 100), row => row);
        var rows = result.Data.ToList();
        var current = await EffectiveRevision(context, division, now).Select(list => (Guid?)list.Id).FirstOrDefaultAsync();
        var ids = rows.Where(row => row.Status == CostingPriceListStatus.Pending).Select(row => row.Id).ToList();
        var reviews = await context.DocumentReviews.AsNoTracking().Where(review => review.ModelType == ModelType && ids.Contains(review.ModelId))
            .OrderByDescending(review => review.Submission).Select(review => new { review.ModelId, review.Status }).ToListAsync();
        foreach (var row in rows)
        {
            row.ReviewStatus = reviews.FirstOrDefault(review => review.ModelId == row.Id)?.Status;
            row.Stage = Stage(row, current, now);
        }
        await NameApprovers(rows, now);
        var latestApproved = await Summaries(divisionRevisions.Where(list => list.Status == CostingPriceListStatus.Approved), now)
            .OrderByDescending(list => list.RevisionNumber).FirstOrDefaultAsync();
        if (latestApproved is not null) latestApproved.Stage = Stage(latestApproved, current, now);
        if (latestApproved is not null) await NameApprovers([latestApproved], now);
        return new CostingPriceListPageDto
        {
            Data = rows, PageIndex = result.PageIndex, PageCount = result.PageCount, TotalRecordCount = result.TotalRecordCount,
            NumberOfPagesToShow = result.NumberOfPagesToShow, StartPageIndex = result.StartPageIndex, StopPageIndex = result.StopPageIndex,
            LatestApproved = latestApproved,
            OpenRevisionId = await OpenRevisions(division).Select(list => (Guid?)list.Id).FirstOrDefaultAsync(),
            NextRevisionNumber = await NextRevisionNumber(division),
            HasDivisionHistory = await ActiveRevisions.AnyAsync(list => list.Division != null),
            OpenDivisionRevisionId = await AnyOpenRevisions.Where(list => list.Division != null).Select(list => (Guid?)list.Id).FirstOrDefaultAsync(),
        };
    }

    /// <summary>The master's numbering continues after the earlier division lists so its first revision follows them.</summary>
    private async Task<int> NextRevisionNumber(Division? division)
    {
        var numbers = context.CostingPriceLists.IgnoreQueryFilters().Where(list => list.CorrectionOfId == null);
        var own = await numbers.Where(list => list.Division == division).MaxAsync(list => (int?)list.RevisionNumber);
        if (own.HasValue || division.HasValue) return (own ?? -1) + 1;
        return (await numbers.MaxAsync(list => (int?)list.RevisionNumber) ?? -1) + 1;
    }

    internal static IQueryable<CostingPriceList> ApprovedThrough(ApplicationDbContext db, DateTime through) =>
        db.CostingPriceLists.IgnoreQueryFilters().AsNoTracking().Where(list => list.Status == CostingPriceListStatus.Approved
            && list.EffectiveFrom <= through && list.ApprovedAt.HasValue && list.ApprovedAt <= through);

    /// <summary>
    /// The revision in force for a product of <paramref name="division"/>: the consolidated master once one of its revisions is
    /// effective, otherwise the earlier division list that applied on that date. With no division, the master only.
    /// </summary>
    internal static IQueryable<CostingPriceList> EffectiveRevision(ApplicationDbContext db, Division? division, DateTime asOf) =>
        ApprovedThrough(db, asOf).Where(list => (list.Division == null || (division.HasValue && list.Division == division))
            && list.CorrectionOfId == null && (!list.DeletedAt.HasValue || list.DeletedAt > asOf))
            .OrderBy(list => list.Division.HasValue).ThenByDescending(list => list.EffectiveFrom).ThenByDescending(list => list.RevisionNumber);

    private static string Stage(CostingPriceListSummaryDto row, Guid? current, DateTime now) => row.Status switch
    {
        CostingPriceListStatus.Draft => "Draft",
        CostingPriceListStatus.Rejected => "Rejected",
        CostingPriceListStatus.Approved when row.Id == current => "Current",
        CostingPriceListStatus.Approved when row.EffectiveFrom > now => "Scheduled",
        CostingPriceListStatus.Approved => "Superseded",
        _ when row.ReviewStatus == DocumentReviewStatus.Returned => "Returned for correction",
        _ when row.ReviewStatus == DocumentReviewStatus.AwaitingReview => "Awaiting check",
        _ => "Awaiting approval",
    };

    public async Task<Result<CostingPriceListDetailDto>> Get(Guid id, Guid? actor = null)
    {
        var now = Now;
        var revision = await ActiveRevisions.Where(list => list.Id == id)
            .Select(list => new { list.CorrectionOfId }).SingleOrDefaultAsync();
        if (revision is null) return Missing;
        var row = await Summaries(ActiveRevisions.Where(list => list.Id == id), now).SingleOrDefaultAsync();
        if (row is null) return Missing;
        var current = await EffectiveRevision(context, row.Division, now).Select(list => (Guid?)list.Id).FirstOrDefaultAsync();
        var review = await DocumentReviewGate.LatestAsync(context, ModelType, id);
        row.ReviewStatus = review?.Status;
        var snapshotId = await PublishedSnapshotId(context, id, now);
        var prepared = await ActiveRevisions.Where(list => list.Id == snapshotId).Select(list => new { list.CreatedById, list.CreatedAt }).SingleOrDefaultAsync();
        var confirmed = await context.DocumentReviews.AsNoTracking().Where(item => item.ModelType == ModelType && item.ModelId == snapshotId
            && item.Status == DocumentReviewStatus.Confirmed).OrderByDescending(item => item.Submission)
            .Select(item => new { item.ReviewedById, item.ReviewedAt }).FirstOrDefaultAsync();
        var approved = await ReviewDocumentTypes.FinalApproverAsync(context, ModelType, snapshotId);
        return new CostingPriceListDetailDto
        {
            Id = row.Id, Division = row.Division, DocumentNumber = row.DocumentNumber, RevisionNumber = row.RevisionNumber,
            PreviousRevisionId = row.PreviousRevisionId, SupersedesRevision = row.SupersedesRevision,
            EffectiveFrom = row.EffectiveFrom, RevisionReason = row.RevisionReason, Status = row.Status, Version = row.Version,
            LineCount = row.LineCount, CreatedAt = row.CreatedAt, ApprovedAt = row.ApprovedAt, PreparedBy = row.PreparedBy,
            ApprovedByName = approved.UserId is null ? null : (await Sign(approved.UserId, approved.At))?.Name,
            ReviewStatus = row.ReviewStatus,
            Stage = revision.CorrectionOfId.HasValue && row.Status == CostingPriceListStatus.Approved ? "Correction approved" : Stage(row, current, now),
            CorrectionOfId = revision.CorrectionOfId,
            CanReturnFromApproval = actor.HasValue && AtApproval(row.Status, review)
                && await Require(actor.Value, PermissionKeys.CanReturnCostingPriceListApproval) is null
                && (await ApproverFor(id, actor.Value)).Assigned,
            OpenCorrectionId = await OpenRevisions(row.Division).Where(item => item.CorrectionOfId == id)
                .Select(item => (Guid?)item.Id).FirstOrDefaultAsync(),
            PreparedBySignatory = await Sign(prepared?.CreatedById, prepared?.CreatedAt),
            CheckedBy = await Sign(confirmed?.ReviewedById, confirmed?.ReviewedAt),
            ApprovedBy = await Sign(approved.UserId, approved.At),
        };
    }

    /// <summary>The final approver of each approved revision on the page, as the detail's "Approved by" signs it.</summary>
    private async Task NameApprovers(IReadOnlyCollection<CostingPriceListSummaryDto> rows, DateTime now)
    {
        var approvers = new Dictionary<Guid, Guid>();
        foreach (var row in rows.Where(row => row.Status == CostingPriceListStatus.Approved))
        {
            var approved = await ReviewDocumentTypes.FinalApproverAsync(context, ModelType, await PublishedSnapshotId(context, row.Id, now));
            if (approved.UserId is Guid user) approvers[row.Id] = user;
        }
        if (approvers.Count == 0) return;
        var users = approvers.Values.Distinct().ToList();
        var names = await context.Users.AsNoTracking().IgnoreQueryFilters().Where(user => users.Contains(user.Id))
            .Select(user => new { user.Id, Name = (user.FirstName + " " + user.LastName).Trim() }).ToDictionaryAsync(user => user.Id, user => user.Name);
        foreach (var row in rows)
            if (approvers.TryGetValue(row.Id, out var user)) row.ApprovedByName = names.GetValueOrDefault(user);
    }

    private async Task<CostingPriceListSignatoryDto> Sign(Guid? userId, DateTime? at)
    {
        if (!userId.HasValue) return null;
        var person = await context.Users.IgnoreQueryFilters().AsNoTracking().Where(user => user.Id == userId)
            .Select(user => new CostingPriceListSignatoryDto { Name = (user.FirstName + " " + user.LastName).Trim(), Signature = user.Signature, SignedAt = at })
            .FirstOrDefaultAsync();
        if (person is not null) person.Designation = await context.Employees.IgnoreQueryFilters().AsNoTracking()
            .Where(employee => employee.UserId == userId && employee.Designation != null).Select(employee => employee.Designation.Name).FirstOrDefaultAsync();
        return person;
    }

    internal IQueryable<CostingPriceListLineDto> LineQuery(Guid id, string search, Guid? previousId = null, LineFilter filter = null)
    {
        var lines = context.CostingPriceListLines.AsNoTracking().Where(line => line.CostingPriceListId == id);
        if (!string.IsNullOrWhiteSpace(search)) lines = lines.WhereSearch(search, line => line.ProductName, line => line.ProductCode, line => line.PackingStyle);
        if (filter?.DepartmentId is { } department) lines = lines.Where(line => line.DepartmentId == department);
        var products = context.Products.IgnoreQueryFilters().IgnoreAutoIncludes();
        if (filter?.Division is { } division) lines = lines.Where(line => products.Any(product => product.Id == line.ProductId && product.Division == division));
        var departments = context.Departments.IgnoreQueryFilters().IgnoreAutoIncludes();
        return lines.OrderBy(line => line.ProductName).ThenBy(line => line.PackingStyle).ThenBy(line => line.Id).Select(line => new CostingPriceListLineDto
        {
            Id = line.Id, ProductId = line.ProductId, ProductPackingId = line.ProductPackingId, PackingStyle = line.PackingStyle,
            ProductCode = line.ProductCode, ProductName = line.ProductName, DepartmentId = line.DepartmentId,
            DepartmentName = departments.Where(department => department.Id == line.DepartmentId).Select(department => department.Name).FirstOrDefault(),
            ProductDivision = products.Where(product => product.Id == line.ProductId).Select(product => (Division?)product.Division).FirstOrDefault(),
            Price = line.Price, PriceUoM = line.PriceUoM,
            CurrencyId = line.CurrencyId, CurrencyName = line.CurrencyName, CurrencySymbol = line.CurrencySymbol,
            PreviousPrice = context.CostingPriceListLines.Where(previous => previous.CostingPriceListId == previousId
                && previous.ProductId == line.ProductId && previous.ProductPackingId == line.ProductPackingId).Select(previous => previous.Price).FirstOrDefault(),
            PreviousCurrencySymbol = context.CostingPriceListLines.Where(previous => previous.CostingPriceListId == previousId
                && previous.ProductId == line.ProductId && previous.ProductPackingId == line.ProductPackingId).Select(previous => previous.CurrencySymbol).FirstOrDefault(),
            PreviousPriceUoM = context.CostingPriceListLines.Where(previous => previous.CostingPriceListId == previousId
                && previous.ProductId == line.ProductId && previous.ProductPackingId == line.ProductPackingId).Select(previous => previous.PriceUoM).FirstOrDefault(),
            PreviousCurrencyId = context.CostingPriceListLines.Where(previous => previous.CostingPriceListId == previousId
                && previous.ProductId == line.ProductId && previous.ProductPackingId == line.ProductPackingId).Select(previous => previous.CurrencyId).FirstOrDefault(),
        });
    }

    /// <summary>Display filters on a revision's lines. They never change which prices the revision holds.</summary>
    public sealed record LineFilter(Guid? DepartmentId, Division? Division);

    private async Task<IQueryable<CostingPriceListLineDto>> PublishedLines(Guid id, string search, LineFilter filter = null)
    {
        var snapshot = await PublishedSnapshotId(context, id, Now);
        var source = await ActiveRevisions.Where(list => list.Id == snapshot)
            .Select(list => new { PreviousId = list.CorrectionOfId ?? list.PreviousRevisionId, list.CreatedAt }).SingleOrDefaultAsync();
        var previousSnapshot = source?.PreviousId is { } previous
            ? await PublishedSnapshotId(context, previous, source.CreatedAt) : (Guid?)null;
        return LineQuery(snapshot, search, previousSnapshot, filter);
    }

    public async Task<Result<Paginateable<IEnumerable<CostingPriceListLineDto>>>> Lines(Guid id, int page, int pageSize, string search,
        LineFilter filter = null)
    {
        if (!await context.CostingPriceLists.AnyAsync(list => list.Id == id)) return Missing;
        return await PaginationHelper.GetPaginatedResultAsync(await PublishedLines(id, search, filter), Math.Max(1, page), Math.Clamp(pageSize, 1, 100), row => row);
    }

    public async Task<Result<CostingPriceListPrintDto>> Print(Guid id)
    {
        var revision = await Get(id);
        if (revision.IsFailure) return revision.Error;
        return new CostingPriceListPrintDto { Revision = revision.Value, Lines = await (await PublishedLines(id, null)).ToListAsync() };
    }
}
