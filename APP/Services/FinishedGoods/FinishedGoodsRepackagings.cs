using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Materials.Batch;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinishedGoods;

/// <summary>
/// Shippers sent back to the department that made them, and what it has sent again. The store creates the record when it
/// receives or adjusts a transfer, or when packs are damaged while loading; the department resends them on an ordinary
/// transfer note that carries the record's id.
/// </summary>
public sealed class FinishedGoodsRepackagings(ApplicationDbContext context)
{
    /// <summary>Creates, changes or removes the record of a receipt so it holds the receipt's damaged and unlabelled packs. The caller saves.</summary>
    internal static async Task<Error> FromReceipt(ApplicationDbContext db, FinishedGoodsTransferNote note, decimal damaged, decimal noLabel, string notes)
    {
        var record = await db.FinishedGoodsRepackagings
            .FirstOrDefaultAsync(item => item.FinishedGoodsTransferNoteId == note.Id && item.Source == FinishedGoodsRepackagingSource.Receipt);
        if (record is null)
        {
            if (damaged + noLabel > 0)
                db.FinishedGoodsRepackagings.Add(await New(db, note, FinishedGoodsRepackagingSource.Receipt, damaged, noLabel, notes));
            return null;
        }
        if (record.DamagedQuantity == damaged && record.NoLabelQuantity == noLabel) return null;
        var resent = await Resent(db, record.Id);
        if (damaged + noLabel < resent)
            return Error.Validation("Repackaging.Resent", $"The department has already sent {resent} of these packs again. The damaged and unlabelled packs cannot be less than that.");
        (record.DamagedQuantity, record.NoLabelQuantity) = (damaged, noLabel);
        if (damaged + noLabel == 0) db.FinishedGoodsRepackagings.Remove(record);
        return null;
    }

    /// <summary>A new record for the note's batch and sending department. Codes made in one save must differ, so <paramref name="offset"/> counts them.</summary>
    internal static async Task<FinishedGoodsRepackaging> New(ApplicationDbContext db, FinishedGoodsTransferNote note, FinishedGoodsRepackagingSource source,
        decimal damaged, decimal noLabel, string notes, int offset = 0)
    {
        var prefix = $"RPK-{DateTime.UtcNow:yyMMdd}-";
        var codes = await db.FinishedGoodsRepackagings.IgnoreQueryFilters().Where(item => item.Code.StartsWith(prefix)).Select(item => item.Code).ToListAsync();
        var last = codes.Select(code => int.TryParse(code[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max();
        return new FinishedGoodsRepackaging
        {
            Id = Guid.NewGuid(), Code = $"{prefix}{last + 1 + offset:000}", Source = source, FinishedGoodsTransferNoteId = note.Id,
            BatchManufacturingRecordId = note.BatchManufacturingRecordId,
            DepartmentId = await db.BatchManufacturingRecords.IgnoreQueryFilters().Where(batch => batch.Id == note.BatchManufacturingRecordId)
                .Select(batch => (Guid?)batch.ProductionScheduleProduct.Product.DepartmentId).FirstOrDefaultAsync(),
            DamagedQuantity = damaged, NoLabelQuantity = noLabel, UnitsPerPack = FinishedGoodsUnits.UnitsPerPack(note) ?? note.QuantityPerPack,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
        };
    }

    /// <summary>What has been sent again, leaving out resends the store returned.</summary>
    private static Task<decimal> Resent(ApplicationDbContext db, Guid id) =>
        db.FinishedGoodsTransferNotes.IgnoreQueryFilters().Where(note => note.RepackagingId == id && note.ReturnedAt == null && note.DeletedAt == null).SumAsync(note => note.TotalQuantity);

    /// <summary>The record a resend is for, once its batch and quantity are checked. The caller has checked the department.</summary>
    internal static async Task<Result<FinishedGoodsRepackaging>> ForResend(ApplicationDbContext db, Guid id, Guid batchId, decimal quantity)
    {
        var record = await db.FinishedGoodsRepackagings.Include(item => item.FinishedGoodsTransferNote).ThenInclude(note => note.ProductPacking)
            .ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom).FirstOrDefaultAsync(item => item.Id == id);
        if (record is null) return Error.NotFound("Repackaging.NotFound", "The returned shippers were not found.");
        if (record.Source == FinishedGoodsRepackagingSource.CustomerReturn)
            return Error.Validation("Repackaging.Customer", $"The packs on {record.Code} go straight back to the customer. Finish the record instead of sending a transfer note.");
        if (record.BatchManufacturingRecordId != batchId) return Error.Validation("Repackaging.Batch", "The returned shippers are not of this batch.");
        var remaining = record.Quantity - await Resent(db, id);
        if (remaining <= 0) return Error.Conflict("Repackaging.Complete", "Everything on this repackaging record has already been sent again.");
        if (quantity <= 0 || quantity > remaining)
            return Error.Validation("Repackaging.Quantity", $"Send only the repackaged items: at most {remaining} is left on {record.Code}.");
        if (FinishedGoodsUnits.UnitsPerPack(record.FinishedGoodsTransferNote) is not { } units || !PackConversion.IsWholePacks(quantity, units))
            return Error.Validation("Repackaging.Quantity", "Send whole packs.");
        return record;
    }

    /// <summary>
    /// The records, newest first. Production sees what came back to its own department; the store sees every department's.
    /// </summary>
    public async Task<Paginateable<IEnumerable<FinishedGoodsRepackagingDto>>> List(bool? open, Guid? departmentId, Division? division, int page, int pageSize, string search)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var query = await Visible();
        if (open.HasValue)
            query = open.Value
                ? query.Where(item => item.CompletedAt == null && item.DamagedQuantity + item.NoLabelQuantity > item.ResentNotes.Where(note => note.ReturnedAt == null).Sum(note => note.TotalQuantity))
                : query.Where(item => item.CompletedAt != null || item.DamagedQuantity + item.NoLabelQuantity <= item.ResentNotes.Where(note => note.ReturnedAt == null).Sum(note => note.TotalQuantity));
        if (departmentId.HasValue) query = query.Where(item => item.DepartmentId == departmentId);
        if (division.HasValue) query = query.Where(item => item.BatchManufacturingRecord.ProductionScheduleProduct.Product.Division == division);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.BatchManufacturingRecord.BatchNumber.ToLower().Contains(term)
                || item.BatchManufacturingRecord.ProductionScheduleProduct.Product.Name.ToLower().Contains(term)
                || item.FinishedGoodsTransferNote.TransferNoteNumber.ToLower().Contains(term));
        }
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var pages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
        return new Paginateable<IEnumerable<FinishedGoodsRepackagingDto>>
        {
            Data = await Describe(rows), PageIndex = page, PageCount = pages, TotalRecordCount = total, NumberOfPagesToShow = pageSize, StartPageIndex = 1, StopPageIndex = pages,
        };
    }

    public async Task<Result<FinishedGoodsRepackagingDto>> Get(Guid id)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var record = await (await Visible()).FirstOrDefaultAsync(item => item.Id == id);
        return record is null ? Error.NotFound("Repackaging.NotFound", "The returned shippers were not found.") : (await Describe([record])).Single();
    }

    /// <summary>A production user of a department other than the record's. The store and others act for every department.</summary>
    internal static async Task<bool> OtherDepartment(ApplicationDbContext db, FinishedGoodsRepackaging record)
    {
        var actor = db.CurrentActorId;
        var department = await db.Users.AsNoTracking().Where(user => user.Id == actor).Select(user => new { user.DepartmentId, Type = (DepartmentType?)user.Department.Type }).FirstOrDefaultAsync();
        return department?.Type == DepartmentType.Production && department.DepartmentId != record.DepartmentId;
    }

    private async Task<IQueryable<FinishedGoodsRepackaging>> Visible()
    {
        var actor = context.CurrentActorId;
        var department = await context.Users.AsNoTracking().Where(user => user.Id == actor).Select(user => new { user.DepartmentId, Type = (DepartmentType?)user.Department.Type }).FirstOrDefaultAsync();
        var query = context.FinishedGoodsRepackagings.AsNoTracking().AsSplitQuery()
            .Include(item => item.FinishedGoodsTransferNote).ThenInclude(note => note.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom)
            .Include(item => item.BatchManufacturingRecord).ThenInclude(batch => batch.ProductionScheduleProduct).ThenInclude(batch => batch.Product)
            .Include(item => item.Department).Include(item => item.CreatedBy).Include(item => item.LoadingRecord).Include(item => item.AllocateProductionOrder).Include(item => item.FinishedGoodsException).ThenInclude(item => item.Customer)
            .Include(item => item.ResentNotes).AsQueryable();
        if (department is null) return query.Where(item => false);
        return department.Type == DepartmentType.Production ? query.Where(item => item.DepartmentId == department.DepartmentId) : query;
    }

    private async Task<List<FinishedGoodsRepackagingDto>> Describe(IReadOnlyCollection<FinishedGoodsRepackaging> records)
    {
        var ids = records.Select(record => record.Id).ToList();
        var batches = records.Select(record => record.BatchManufacturingRecord.ProductionScheduleProductId).Distinct().ToList();
        var runs = await context.ProductionActivities.AsNoTracking().Where(run => batches.Contains(run.ProductionScheduleProductId))
            .OrderBy(run => run.CreatedAt).Select(run => new { run.Id, run.ProductionScheduleProductId }).ToListAsync();
        var materials = await context.ProductionExtraPackings.AsNoTracking().Where(item => item.RepackagingId != null && ids.Contains(item.RepackagingId.Value) && item.DeletedAt == null)
            .OrderBy(item => item.CreatedAt)
            .Select(item => new { item.Id, item.RepackagingId, Material = item.Material.Name, item.Quantity, Unit = item.UoM.Symbol, item.IssuedAt, item.Approved, item.ApprovalRejectedAt }).ToListAsync();
        return records.Select(record =>
        {
            var note = record.FinishedGoodsTransferNote;
            var product = record.BatchManufacturingRecord.ProductionScheduleProduct.Product;
            var resent = record.ResentNotes.Where(item => item.ReturnedAt == null).Sum(item => item.TotalQuantity);
            return new FinishedGoodsRepackagingDto
            {
                Id = record.Id, Code = record.Code, Source = record.Source, FinishedGoodsTransferNoteId = record.FinishedGoodsTransferNoteId, TransferNoteNumber = note?.TransferNoteNumber,
                LoadingRecordCode = record.LoadingRecord?.Code, ExceptionCode = record.FinishedGoodsException?.Code, CustomerName = record.FinishedGoodsException?.Customer?.Name,
                Rework = record.Rework, RepackedQuantity = record.RepackedQuantity, CompletedAt = record.CompletedAt, CompletionNotes = record.CompletionNotes, PackingListCode = record.AllocateProductionOrder?.Code, BatchManufacturingRecordId = record.BatchManufacturingRecordId,
                ProductionScheduleProductId = record.BatchManufacturingRecord.ProductionScheduleProductId,
                ProductionActivityId = runs.FirstOrDefault(run => run.ProductionScheduleProductId == record.BatchManufacturingRecord.ProductionScheduleProductId)?.Id,
                ProductionActivityStepId = note?.ProductionActivityStepId,
                BatchNumber = record.BatchManufacturingRecord.BatchNumber, ProductId = product.Id, ProductName = product.Name, ProductCode = product.Code,
                DepartmentId = record.DepartmentId, DepartmentName = record.Department?.Name, ProductPackingId = note?.ProductPackingId, UoMId = note?.UoMId,
                PackingStyle = note?.ProductPacking?.Name ?? note?.PackingStyleSnapshot, UnitsPerPack = (note is null ? null : FinishedGoodsUnits.UnitsPerPack(note)) ?? record.UnitsPerPack,
                PacksPerShipper = note is null ? null : FinishedGoodsUnits.PacksPerShipper(note), DamagedQuantity = record.DamagedQuantity, NoLabelQuantity = record.NoLabelQuantity,
                ResentQuantity = resent, RemainingQuantity = record.CompletedAt.HasValue ? 0 : Math.Max(0, record.Quantity - resent), Notes = record.Notes, CreatedAt = record.CreatedAt,
                CreatedByName = record.CreatedBy is null ? null : $"{record.CreatedBy.FirstName} {record.CreatedBy.LastName}".Trim(),
                ResentNotes = record.ResentNotes.OrderBy(item => item.CreatedAt).Select(item => new FinishedGoodsRepackagingNoteDto
                {
                    Id = item.Id, TransferNoteNumber = item.TransferNoteNumber, Quantity = item.TotalQuantity, CreatedAt = item.CreatedAt, Received = item.IsApproved, Returned = item.ReturnedAt.HasValue,
                }).ToList(),
                ExtraMaterials = materials.Where(item => item.RepackagingId == record.Id).Select(item => new FinishedGoodsRepackagingMaterialDto
                {
                    Id = item.Id, MaterialName = item.Material, Quantity = item.Quantity, Unit = item.Unit,
                    Status = item.IssuedAt.HasValue ? "Issued" : item.ApprovalRejectedAt.HasValue ? "Rejected" : item.Approved ? "Awaiting issue" : "Awaiting approval",
                }).ToList(),
            };
        }).ToList();
    }
}
