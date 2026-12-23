using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.FinishedGoods;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinishedGoods;

/// <summary>
/// Packs customers pass to one another. A log only: no stock moves and nobody is charged or credited, but returns and recalls
/// follow the packs. See docs/returns-and-customer-transfers.md.
/// </summary>
public sealed class CustomerStockTransfers(ApplicationDbContext db)
{
    private const int HoldingChoices = 50;

    public Task<Result<Guid>> Log(LogCustomerStockTransferRequest request) => FinishedGoodsStock.Write<Guid>(db, PermissionKeys.CanLogCustomerStockTransfer, null, async () =>
    {
        if (request is null || request.FromCustomerId == request.ToCustomerId) return Error.Validation("CustomerTransfer.Customers", "Choose two different customers.");
        if (request.Packs <= 0 || request.Packs != decimal.Truncate(request.Packs)) return Error.Validation("CustomerTransfer.Packs", "Enter a whole number of packs above zero.");
        var reference = request.Reference?.Trim(); var notes = request.Notes?.Trim();
        if (reference?.Length > 100) return Error.Validation("CustomerTransfer.Reference", "Keep the reference within 100 characters.");
        if (notes?.Length > 2000) return Error.Validation("CustomerTransfer.Notes", "Keep the notes within 2,000 characters.");
        if (request.TransferredAt == default || request.TransferredAt.Date > DateTime.UtcNow.Date) return Error.Validation("CustomerTransfer.Date", "Enter the date of the transfer, not later than today.");
        var ids = new[] { request.FromCustomerId, request.ToCustomerId };
        var customers = await db.Customers.AsNoTracking().Where(item => ids.Contains(item.Id)).Select(item => new { item.Id, item.Name }).ToDictionaryAsync(item => item.Id, item => item.Name);
        if (customers.Count != 2) return Error.NotFound("CustomerTransfer.Customers", "A chosen customer was not found.");
        var note = await CustomerHoldings.Notes(db).AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.FinishedGoodsTransferNoteId);
        if (note is null) return Error.NotFound("CustomerTransfer.Batch", "The batch was not found in finished goods.");
        var held = (await CustomerHoldings.Load(db, [note.Id])).FirstOrDefault(item => item.CustomerId == request.FromCustomerId)?.Held ?? 0;
        if (request.Packs > held) return Error.Validation("CustomerTransfer.Packs", CustomerHoldings.NotHeld(customers[request.FromCustomerId], note.BatchManufacturingRecord.BatchNumber, held));
        var transfer = new CustomerStockTransfer
        {
            Id = Guid.NewGuid(), Code = await CustomerHoldings.NextCode("CTR", db.CustomerStockTransfers.IgnoreQueryFilters().Select(item => item.Code)),
            BatchManufacturingRecordId = note.BatchManufacturingRecordId, FinishedGoodsTransferNoteId = note.Id, FromCustomerId = request.FromCustomerId, ToCustomerId = request.ToCustomerId, Packs = request.Packs,
            TransferredAt = DateTime.SpecifyKind(request.TransferredAt.Date, DateTimeKind.Utc), Reference = string.IsNullOrEmpty(reference) ? null : reference, Notes = string.IsNullOrEmpty(notes) ? null : notes,
            CreatedById = db.CurrentActorId, CreatedAt = DateTime.UtcNow,
        };
        db.CustomerStockTransfers.Add(transfer);
        await db.SaveChangesAsync();
        return transfer.Id;
    });

    /// <summary>The customers who have packs of a batch, found by its number.</summary>
    public async Task<List<CustomerHoldingDto>> Holdings(string search)
    {
        if (string.IsNullOrWhiteSpace(search)) return [];
        using var allProducts = db.SeeProductsOfAllDepartments();
        var term = search.Trim().ToLower();
        var notes = await CustomerHoldings.Notes(db).AsNoTracking().Where(item => item.IsApproved && item.BatchManufacturingRecord.BatchNumber.ToLower().Contains(term))
            .OrderBy(item => item.BatchManufacturingRecord.BatchNumber).ThenBy(item => item.Id).Take(HoldingChoices).ToListAsync();
        var byId = notes.ToDictionary(item => item.Id);
        var holdings = (await CustomerHoldings.Load(db, byId.Keys)).Where(item => item.Held > 0).ToList();
        var ids = holdings.Select(item => item.CustomerId).Distinct().ToList();
        var customers = await db.Customers.IgnoreQueryFilters().AsNoTracking().Where(item => ids.Contains(item.Id)).Select(item => new { item.Id, item.Name }).ToDictionaryAsync(item => item.Id, item => item.Name);
        return holdings.Select(item => FinishedGoodsExceptions.Describe(item, byId[item.NoteId], customers))
            .OrderBy(item => item.BatchNumber, StringComparer.Ordinal).ThenBy(item => item.CustomerName, StringComparer.Ordinal).ToList();
    }

    /// <summary>Customers by name, to receive the packs.</summary>
    public Task<List<TransferCustomerDto>> Customers(string search)
    {
        var query = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Name.ToLower().Contains(term));
        }
        return query.OrderBy(item => item.Name).ThenBy(item => item.Id).Take(HoldingChoices).Select(item => new TransferCustomerDto { Id = item.Id, Name = item.Name }).ToListAsync();
    }

    public async Task<Paginateable<IEnumerable<CustomerStockTransferDto>>> List(Guid? customerId, int page, int pageSize, string search)
    {
        using var allProducts = db.SeeProductsOfAllDepartments();
        var query = db.CustomerStockTransfers.AsQueryable();
        if (customerId.HasValue) query = query.Where(item => item.FromCustomerId == customerId || item.ToCustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.BatchManufacturingRecord.BatchNumber.ToLower().Contains(term) || item.FromCustomer.Name.ToLower().Contains(term)
                || item.ToCustomer.Name.ToLower().Contains(term) || item.Reference.ToLower().Contains(term));
        }
        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        var total = await query.CountAsync();
        var rows = await Describe(db, query.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Skip((page - 1) * pageSize).Take(pageSize));
        return FinishedGoodsExceptions.Paged(rows, total, page, pageSize);
    }

    internal static async Task<List<CustomerStockTransferDto>> Describe(ApplicationDbContext db, IQueryable<CustomerStockTransfer> query)
    {
        var transfers = await query.AsNoTracking().Include(item => item.FromCustomer).Include(item => item.ToCustomer).Include(item => item.CreatedBy).ToListAsync();
        var noteIds = transfers.Select(item => item.FinishedGoodsTransferNoteId).Distinct().ToList();
        var notes = await CustomerHoldings.Notes(db).AsNoTracking().Where(item => noteIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        return transfers.Select(item =>
        {
            var note = notes.GetValueOrDefault(item.FinishedGoodsTransferNoteId);
            return new CustomerStockTransferDto
            {
                Id = item.Id, Code = item.Code, BatchManufacturingRecordId = item.BatchManufacturingRecordId, BatchNumber = note?.BatchManufacturingRecord?.BatchNumber,
                ProductName = note?.BatchManufacturingRecord?.ProductionScheduleProduct?.Product?.Name, PackingStyle = CustomerHoldings.Style(note), PacksPerShipper = FinishedGoodsExceptions.Shipper(note),
                FromCustomerId = item.FromCustomerId, FromCustomerName = item.FromCustomer?.Name, ToCustomerId = item.ToCustomerId, ToCustomerName = item.ToCustomer?.Name,
                ToCustomerContact = string.Join(" / ", new[] { item.ToCustomer?.Email, item.ToCustomer?.Phone }.Where(text => !string.IsNullOrWhiteSpace(text))),
                Packs = item.Packs, TransferredAt = item.TransferredAt, Reference = item.Reference, Notes = item.Notes, CreatedAt = item.CreatedAt,
                CreatedByName = item.CreatedBy is null ? null : $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}".Trim(),
            };
        }).ToList();
    }
}
