using System.Data;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Reviews;
using APP.Utils;
using DOMAIN.Entities.ApprovedVendorLists;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Reviews;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.ApprovedVendorLists;

/// <summary>
/// QA's approved vendor list, including numbered revisions and same-revision corrections.
/// Each submission is checked and approved before it replaces the current approved copy.
/// </summary>
public sealed partial class ApprovedVendorListService(ApplicationDbContext context, IApprovalRepository approvals)
{
    public const string ModelType = ReviewDocumentTypes.ApprovedVendorList;

    public async Task<List<ApprovedVendorListSummaryDto>> List()
    {
        var lists = await context.ApprovedVendorLists.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.DeletedAt == null)
            // Older releases recorded a correction as a separate row. Show the final copy of that revision.
            .Where(item => item.Status != ApprovedVendorListStatus.Superseded || !context.ApprovedVendorLists.IgnoreQueryFilters()
                .Any(copy => copy.PreviousRevisionId == item.Id && copy.RevisionNumber == item.RevisionNumber && copy.ApprovedAt != null))
            .Where(item => item.Status != ApprovedVendorListStatus.Rejected || !context.ApprovedVendorLists.IgnoreQueryFilters()
                .Any(parent => parent.Id == item.PreviousRevisionId && parent.RevisionNumber == item.RevisionNumber))
            .OrderByDescending(item => item.RevisionNumber).ThenByDescending(item => item.CreatedAt)
            .Select(item => new ApprovedVendorListSummaryDto
            {
                Id = item.Id, AnnexureNumber = item.PendingCorrectionAnnexureNumber ?? item.AnnexureNumber, RevisionNumber = item.RevisionNumber,
                SupersedesRevision = item.SupersedesRevision, Status = item.Status,
                LineCount = item.Lines.Count(line => line.DeletedAt == null && line.IsProposedCorrection == (item.PendingCorrectionAnnexureNumber != null)),
                CreatedAt = item.CreatedAt, ApprovedAt = item.ApprovedAt,
                PreparedBy = item.CreatedBy == null ? null : (item.CreatedBy.FirstName + " " + item.CreatedBy.LastName).Trim(),
                CorrectionOfId = context.ApprovedVendorLists.Any(parent =>
                    parent.Id == item.PreviousRevisionId && parent.RevisionNumber == item.RevisionNumber) ? item.PreviousRevisionId : null,
            }).ToListAsync();
        var pending = lists.Where(item => item.Status == ApprovedVendorListStatus.Pending).Select(item => item.Id).ToList();
        if (pending.Count == 0) return lists;
        var reviews = await context.DocumentReviews.AsNoTracking()
            .Where(item => item.ModelType == ModelType && pending.Contains(item.ModelId))
            .GroupBy(item => item.ModelId)
            .Select(group => group.OrderByDescending(item => item.Submission).First())
            .ToListAsync();
        foreach (var list in lists)
            list.ReviewStatus = OpenReviewStatus(reviews.FirstOrDefault(review => review.ModelId == list.Id));
        return lists;
    }

    public Task<Result<ApprovedVendorListDto>> Get(Guid id) => Read(id);

    public Task<Result<ApprovedVendorListDto>> GetCurrentForPrint() => Read(null);

    private async Task<Result<ApprovedVendorListDto>> Read(Guid? revisionId)
    {
        await using var snapshot = context.Database.IsRelational() && context.Database.CurrentTransaction == null
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var revisions = context.ApprovedVendorLists.AsNoTracking();
        var matching = revisionId is { } selected
            ? revisions.Where(item => item.Id == selected)
            : revisions.Where(item => item.Status == ApprovedVendorListStatus.Approved
                || item.Status == ApprovedVendorListStatus.Pending && item.ApprovedAt != null);
        var list = await matching
            .OrderByDescending(item => item.RevisionNumber).ThenByDescending(item => item.Id)
            .Include(item => item.Lines).ThenInclude(line => line.Material)
            .Include(item => item.Lines).ThenInclude(line => line.Manufacturer)
            .Include(item => item.Lines).ThenInclude(line => line.Supplier)
            .Include(item => item.CreatedBy)
            .AsSplitQuery()
            .FirstOrDefaultAsync();
        if (list is null) return NotFound;
        var id = list.Id;
        var proposed = revisionId.HasValue && list.PendingCorrectionAnnexureNumber != null;
        var lines = list.Lines.Where(line => line.IsProposedCorrection == proposed).ToList();
        var isCorrection = list.RevisionNumber == await ParentRevisionNumber(list.PreviousRevisionId);
        var followUp = await context.ApprovedVendorLists.AsNoTracking()
            .Where(item => item.PreviousRevisionId == id && item.RevisionNumber == list.RevisionNumber
                && (item.Status == ApprovedVendorListStatus.Pending || item.ApprovedAt.HasValue))
            .OrderByDescending(item => item.CreatedAt).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();
        var today = DateTime.UtcNow.Date;
        var review = await DocumentReviewGate.LatestAsync(context, ModelType, id);
        var submission = review?.Submission;
        var confirmed = await context.DocumentReviews.AsNoTracking()
            .Where(item => item.ModelType == ModelType && item.ModelId == id && item.Status == DocumentReviewStatus.Confirmed)
            .Where(item => proposed ? item.Submission == submission : list.ApprovedAt == null || item.ReviewedAt <= list.ApprovedAt)
            .OrderByDescending(item => item.Submission).FirstOrDefaultAsync();
        var approver = !proposed && list.ApprovedAt.HasValue
            ? await ReviewDocumentTypes.VendorListApprover(context, id, confirmed?.Submission ?? 1) : (UserId: (Guid?)null, At: (DateTime?)null);
        var preparer = proposed ? review?.PreparedById : confirmed?.PreparedById;
        var preparedAt = proposed ? review?.SubmittedAt : confirmed?.SubmittedAt;
        var people = await Signatories([preparer ?? list.CreatedById, confirmed?.ReviewedById, approver.UserId]);
        return new ApprovedVendorListDto
        {
            Id = list.Id, AnnexureNumber = proposed ? list.PendingCorrectionAnnexureNumber : list.AnnexureNumber, RevisionNumber = list.RevisionNumber,
            SupersedesRevision = list.SupersedesRevision, Status = revisionId.HasValue ? list.Status : ApprovedVendorListStatus.Approved,
            LineCount = lines.Count,
            CreatedAt = list.CreatedAt, ApprovedAt = list.ApprovedAt, SupersededAt = list.SupersededAt,
            PreviousRevisionId = list.PreviousRevisionId,
            CorrectionOfId = isCorrection ? list.PreviousRevisionId : null,
            FollowUpCorrectionId = followUp,
            HasListInPreparation = list.Status == ApprovedVendorListStatus.Approved && (followUp.HasValue || await InPreparation()),
            PreparedBy = list.CreatedBy == null ? null : $"{list.CreatedBy.FirstName} {list.CreatedBy.LastName}".Trim(),
            ReviewStatus = revisionId.HasValue && list.Status == ApprovedVendorListStatus.Pending ? OpenReviewStatus(review) : null,
            ReviewVersion = review?.Version, DraftVersion = list.DraftVersion,
            PreparedBySignatory = Sign(people, preparer ?? list.CreatedById, preparedAt ?? list.CreatedAt),
            CheckedBy = Sign(people, confirmed?.ReviewedById, confirmed?.ReviewedAt),
            ApprovedBy = Sign(people, approver.UserId, approver.At),
            Lines = lines.OrderBy(line => line.Order).Select(line => new ApprovedVendorListLineDto
            {
                Id = line.Id, Order = line.Order, MaterialId = line.MaterialId, MaterialCode = line.Material?.Code,
                MaterialName = line.Material?.Name, ManufacturerId = line.ManufacturerId,
                ManufacturerName = line.Manufacturer?.Name ?? line.NewManufacturerName,
                ManufacturerAddress = line.Manufacturer?.Address ?? line.NewManufacturerAddress,
                NewManufacturer = line.ManufacturerId == null,
                SupplierId = line.SupplierId, SupplierName = line.Supplier?.Name ?? line.NewSupplierName,
                NewSupplier = line.SupplierId == null, NewSupplierAddress = line.NewSupplierAddress, NewSupplierType = line.NewSupplierType,
                QuantityPerPack = line.QuantityPerPack, ApprovalDate = line.ApprovalDate, ValidityDate = line.ValidityDate,
                Lapsed = ApprovedVendorRules.IsLapsed(line.ValidityDate, today),
            }).ToList(),
        };
    }

    /// <summary>The manufacturers mapped to a raw material, each with the suppliers mapped to supply it from them.</summary>
    public async Task<Result<List<ApprovedVendorMappingDto>>> Mappings(Guid materialId)
    {
        if (!await context.Materials.AnyAsync(item => item.Id == materialId && item.Kind == MaterialKind.Raw))
            return Error.NotFound("ApprovedVendorList.Material", "Raw material not found.");
        var manufacturers = await context.ManufacturerMaterials.AsNoTracking()
            .Where(item => item.MaterialId == materialId && item.Manufacturer.DeletedAt == null)
            .Select(item => new { item.ManufacturerId, item.Manufacturer.Name, item.Manufacturer.Address, item.QuantityPerPackOption })
            .ToListAsync();
        var suppliers = await context.SupplierManufacturers.AsNoTracking()
            .Where(item => item.MaterialId == materialId && item.Supplier.DeletedAt == null && item.Manufacturer.DeletedAt == null)
            .Select(item => new { item.ManufacturerId, item.Manufacturer.Name, item.Manufacturer.Address, item.SupplierId, SupplierName = item.Supplier.Name })
            .ToListAsync();
        var result = manufacturers.GroupBy(item => item.ManufacturerId).Select(group => new ApprovedVendorMappingDto
        {
            ManufacturerId = group.Key, ManufacturerName = group.First().Name, ManufacturerAddress = group.First().Address,
            QuantityPerPack = group.Select(item => item.QuantityPerPackOption)
                .FirstOrDefault(option => option is { Type: DOMAIN.Entities.Procurement.Manufacturers.QuantityType.Single } && option.Values.Count == 1)?.Values[0],
        }).ToList();
        // A supplier mapping to a manufacturer that has no material mapping of its own still names a manufacturer of the material.
        foreach (var orphan in suppliers.Where(item => result.All(entry => entry.ManufacturerId != item.ManufacturerId))
                     .GroupBy(item => item.ManufacturerId))
            result.Add(new ApprovedVendorMappingDto { ManufacturerId = orphan.Key, ManufacturerName = orphan.First().Name, ManufacturerAddress = orphan.First().Address });
        foreach (var entry in result)
            entry.Suppliers = suppliers.Where(item => item.ManufacturerId == entry.ManufacturerId)
                .GroupBy(item => item.SupplierId)
                .Select(group => new ApprovedVendorMappedSupplierDto { SupplierId = group.Key, SupplierName = group.First().SupplierName })
                .OrderBy(item => item.SupplierName).ToList();
        return result.OrderBy(item => item.ManufacturerName).ToList();
    }

    /// <summary>Raw materials, manufacturers and suppliers a line can name.</summary>
    public async Task<ApprovedVendorOptionsDto> Options() => new()
    {
        Materials = await context.Materials.AsNoTracking().Where(item => item.Kind == MaterialKind.Raw).OrderBy(item => item.Name)
            .Select(item => new ApprovedVendorOptionDto { Id = item.Id, Code = item.Code, Name = item.Name }).ToListAsync(),
        Manufacturers = await context.Manufacturers.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new ApprovedVendorOptionDto { Id = item.Id, Name = item.Name, Address = item.Address }).ToListAsync(),
        Suppliers = await context.Suppliers.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new ApprovedVendorOptionDto { Id = item.Id, Name = item.Name, Address = item.Address }).ToListAsync(),
    };

    public Task<List<ApprovedVendorEligibilityDto>> Eligibility(ApprovedVendorEligibilityRequest request) =>
        ApprovedVendorRules.Eligibility(context, request?.MaterialIds ?? [], DateTime.UtcNow.Date);

    private Task<int?> ParentRevisionNumber(Guid? parentId) => parentId is { } id
        ? context.ApprovedVendorLists.IgnoreQueryFilters().AsNoTracking().Where(item => item.Id == id)
            .Select(item => (int?)item.RevisionNumber).SingleOrDefaultAsync()
        : Task.FromResult<int?>(null);

    private static Error NotFound => Error.NotFound("ApprovedVendorList.NotFound", "Approved vendor list not found.");

    private static DocumentReviewStatus? OpenReviewStatus(DocumentReview review) =>
        review is { Status: DocumentReviewStatus.AwaitingReview or DocumentReviewStatus.Returned } ? review.Status : null;

    private async Task<Dictionary<Guid, ApprovedVendorListSignatoryDto>> Signatories(IEnumerable<Guid?> ids)
    {
        var wanted = ids.Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList();
        var users = await context.Users.IgnoreQueryFilters().AsNoTracking().Where(user => wanted.Contains(user.Id))
            .Select(user => new { user.Id, Name = (user.FirstName + " " + user.LastName).Trim(), user.Signature })
            .ToListAsync();
        var designations = await context.Employees.IgnoreQueryFilters().AsNoTracking()
            .Where(employee => employee.UserId.HasValue && wanted.Contains(employee.UserId.Value) && employee.Designation != null)
            .Select(employee => new { UserId = employee.UserId!.Value, employee.Designation.Name })
            .ToListAsync();
        return users.ToDictionary(user => user.Id, user => new ApprovedVendorListSignatoryDto
        {
            UserId = user.Id, Name = user.Name, Signature = user.Signature,
            Designation = designations.FirstOrDefault(item => item.UserId == user.Id)?.Name,
        });
    }

    private static ApprovedVendorListSignatoryDto Sign(Dictionary<Guid, ApprovedVendorListSignatoryDto> people, Guid? id, DateTime? at)
    {
        if (!id.HasValue || !people.TryGetValue(id.Value, out var person)) return null;
        return new ApprovedVendorListSignatoryDto
            { UserId = person.UserId, Name = person.Name, Designation = person.Designation, Signature = person.Signature, SignedAt = at };
    }
}
