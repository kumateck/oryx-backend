using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>A walk through the company to see that each asset is there. A missing asset stays in the books until someone investigates and asks to take it out.</summary>
public sealed class FinanceAssetCounts(ApplicationDbContext db)
{
    private static readonly Error NoCount = Error.NotFound("FinanceLedger.AssetCount", "The count was not found.");

    private static IQueryable<FinanceAssetCountDto> Rows(IQueryable<FinanceAssetCount> counts) => counts.AsNoTracking().OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceAssetCountDto
    {
        Id = item.Id, Name = item.Name, Date = item.Date, Location = item.Location, Status = item.Status, Total = item.Lines.Count, Counted = item.Lines.Count(line => line.Found != FinanceAssetFound.NotCounted),
        Missing = item.Lines.Count(line => line.Found == FinanceAssetFound.Missing), Elsewhere = item.Lines.Count(line => line.Found == FinanceAssetFound.Found && line.Location != line.Expected),
        CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName,
    });

    public async Task<Result<Paginateable<List<FinanceAssetCountDto>>>> List(Guid companyId, int page, int pageSize, Guid actor) =>
        await FinanceLedgerWork.IsMember(db, companyId, actor) ? await FinanceLedgerPages.Of(Rows(db.FinanceAssetCounts.Where(item => item.CompanyId == companyId)), page, pageSize) : FinanceLedgerWork.NoCompany;

    public async Task<Result<FinanceAssetCountDetailDto>> Count(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var row = await Rows(db.FinanceAssetCounts.Where(item => item.Id == id && item.CompanyId == companyId)).FirstOrDefaultAsync();
        if (row is null) return NoCount;
        var lines = await db.FinanceAssetCountLines.AsNoTracking().Where(line => line.CountId == id).OrderBy(line => line.Asset.Number).Select(line => new FinanceAssetCountLineDto
        {
            AssetId = line.AssetId, Number = line.Asset.Number, Name = line.Asset.Name, SerialNumber = line.Asset.SerialNumber, Expected = line.Expected, Found = line.Found, Location = line.Location, Condition = line.Condition, Note = line.Note,
            CountedBy = line.CountedBy == null ? null : line.CountedBy.FirstName + " " + line.CountedBy.LastName,
        }).ToListAsync();
        return new FinanceAssetCountDetailDto
        {
            Id = row.Id, Name = row.Name, Date = row.Date, Location = row.Location, Status = row.Status, Total = row.Total, Counted = row.Counted, Missing = row.Missing, Elsewhere = row.Elsewhere, CreatedById = row.CreatedById, CreatedBy = row.CreatedBy,
            DecidedBy = row.DecidedBy, CountedByMe = await db.FinanceAssetCountLines.AnyAsync(line => line.CountId == id && line.CountedById == actor), Lines = lines,
        };
    }

    public Task<Result<Guid>> Start(Guid companyId, CreateFinanceAssetCountRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanStartFinanceAssetCount, actor, companyId, async () =>
        {
            string name = FinanceAssets.Text(request.Name), location = FinanceAssets.Text(request.Location);
            if (name is null || name.Length > 200) return Error.Validation("FinanceLedger.AssetCount", "Give the count a name, within 200 characters.");
            if (request.Date.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.Date", "Choose the day of the count.");
            var assets = await db.FinanceAssets.AsNoTracking().Where(item => item.CompanyId == companyId && item.Kind != FinanceAssetKind.Intangible && (item.Status == FinanceAssetStatus.InUse || item.Status == FinanceAssetStatus.UnderConstruction) && (location == null || item.Location == location))
                .Select(item => new { item.Id, item.Location }).ToListAsync();
            if (assets.Count == 0) return Error.Validation("FinanceLedger.AssetCount", "There is no asset to count there.");
            var count = new FinanceAssetCount { Id = Guid.NewGuid(), CompanyId = companyId, Name = name, Date = request.Date, Location = location, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            count.Lines = assets.Select(item => new FinanceAssetCountLine { Id = Guid.NewGuid(), CountId = count.Id, AssetId = item.Id, Expected = item.Location }).ToList();
            db.FinanceAssetCounts.Add(count);
            await db.SaveChangesAsync();
            return count.Id;
        });

    public Task<Result<Guid>> Write(Guid companyId, Guid id, CountFinanceAssetRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCountFinanceAssets, actor, companyId, async () =>
        {
            var line = await db.FinanceAssetCountLines.Include(item => item.Count).FirstOrDefaultAsync(item => item.CountId == id && item.Count.CompanyId == companyId && item.AssetId == request.AssetId);
            if (line is null) return NoCount;
            if (line.Count.Status != FinanceAssetCountStatus.Counting) return Error.Conflict("FinanceLedger.Decided", "This count is already approved.");
            string location = FinanceAssets.Text(request.Location), note = FinanceAssets.Text(request.Note);
            if (request.Found is not (FinanceAssetFound.Found or FinanceAssetFound.Missing)) return Error.Validation("FinanceLedger.AssetFound", "Say whether it was found.");
            if (location?.Length > 200) return Error.Validation("FinanceLedger.AssetPlace", "Keep the place within 200 characters.");
            if (note?.Length > 500) return Error.Validation("FinanceLedger.Note", "Keep the note within 500 characters.");
            var found = request.Found == FinanceAssetFound.Found;
            if (found && (request.Condition is not { } condition || !Enum.IsDefined(condition))) return Error.Validation("FinanceLedger.AssetCondition", "Say in what condition it is.");
            if (!found && note is null) return Error.Validation("FinanceLedger.Note", "Say where you looked for it.");
            (line.Found, line.Location, line.Condition, line.Note, line.CountedAt, line.CountedById) = (request.Found, found ? location ?? line.Expected : null, found ? request.Condition : null, note, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Approves a finished count. An asset found in another place moves there in the register; no amount changes.</summary>
    public Task<Result<Guid>> Approve(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanApproveFinanceAssetCount, actor, companyId, async () =>
        {
            var count = await db.FinanceAssetCounts.Include(item => item.Lines).ThenInclude(line => line.Asset).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (count is null) return NoCount;
            if (count.Status != FinanceAssetCountStatus.Counting) return Error.Conflict("FinanceLedger.Decided", "This count is already approved.");
            if (count.CreatedById == actor || count.Lines.Any(line => line.CountedById == actor)) return Error.Forbidden("FinanceLedger.OwnWork", "Someone who did not start the count or take part in it must approve it.");
            if (count.Lines.Count(line => line.Found == FinanceAssetFound.NotCounted) is > 0 and var left) return Error.Conflict("FinanceLedger.AssetCount", $"{left} {(left == 1 ? "asset is" : "assets are")} not counted yet.");
            foreach (var line in count.Lines.Where(line => line.Found == FinanceAssetFound.Found && line.Location != line.Expected && line.Asset.Location == line.Expected))
                (line.Asset.Location, line.Asset.Version, line.Asset.UpdatedAt, line.Asset.UpdatedById) = (line.Location, line.Asset.Version + 1, DateTime.UtcNow, actor);
            (count.Status, count.DecidedAt, count.DecidedById) = (FinanceAssetCountStatus.Approved, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });
}
