using APP.Repository;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.CommercialTransactions;

public sealed partial class CommercialTransactionService
{
    /// <summary>Consolidates and prices the chosen packing lists ("Consolidate &amp; price") and gives the new CT code.</summary>
    public Task<Result<CommercialTransactionCreatedDto>> Create(CreateCommercialTransactionRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanCreateCommercialTransaction, null, async () =>
        {
            if (request?.Notes?.Length > 2000) return Error.Validation("CommercialTransaction.Notes", "Keep the note within 2,000 characters.");
            var chosen = await Chosen(request?.PackingListIds);
            if (chosen.IsFailure) return Result.Failure<CommercialTransactionCreatedDto>(chosen.Error);
            var lists = chosen.Value;
            var pricedAt = Now;
            var priced = await PriceLines(lists, pricedAt);
            var blocked = priced.Values.SelectMany(lines => lines).FirstOrDefault(line => line.Row.Problem != null);
            if (blocked is not null)
                return Error.Validation("CommercialTransaction.Price",
                    $"{blocked.Row.PackingListReference}: {blocked.Row.ProductName} ({blocked.Row.PackingStyle}) — {blocked.Row.Problem}");
            var transaction = new CommercialTransaction
            {
                Id = Guid.NewGuid(), Code = await NextCode(pricedAt), CustomerId = lists[0].ProductionOrder.CustomerId,
                Status = CommercialTransactionStatus.Priced, PricedAt = pricedAt, Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                CreatedAt = pricedAt, CreatedById = context.CurrentActorId,
                PackingLists = lists.Select(list => new CommercialTransactionPackingList { Id = Guid.NewGuid(), AllocateProductionOrderId = list.Id }).ToList(),
                Lines = priced.Values.SelectMany(lines => lines).Select(line => new CommercialTransactionLine
                {
                    Id = Guid.NewGuid(), AllocateProductionOrderId = line.Row.PackingListId, ProductId = line.Row.ProductId,
                    ProductPackingId = line.Row.ProductPackingId, Quantity = line.Row.Packs, UnitPrice = line.Row.UnitPrice!.Value,
                    DiscountPercent = line.Row.DiscountPercent, Amount = line.Row.Amount!.Value, CurrencyId = line.Row.CurrencyId!.Value,
                    PriceSource = line.Row.PriceSource!.Value, CustomerPricingAgreementId = line.AgreementId, PriceListRevisionId = line.RevisionId,
                }).ToList(),
            };
            var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanCreateCommercialTransaction);
            if (denied is not null) return denied;
            context.CommercialTransactions.Add(transaction);
            await context.SaveChangesAsync();
            return new CommercialTransactionCreatedDto { Id = transaction.Id, Code = transaction.Code };
        });

    /// <summary>Cancels a transaction; its packing lists return to the pending list. The record and its prices are kept.</summary>
    public Task<Result> Cancel(Guid id, CancelCommercialTransactionRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanCancelCommercialTransaction, null, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrEmpty(reason) || reason.Length > 500)
                return Error.Validation("CommercialTransaction.Reason", "Give the reason for cancelling, within 500 characters.");
            var transaction = await context.CommercialTransactions.Include(item => item.PackingLists).FirstOrDefaultAsync(item => item.Id == id);
            if (transaction is null) return Missing;
            if (transaction.Version != request.Version) return FinishedGoodsStock.Changed;
            if (transaction.Status != CommercialTransactionStatus.Priced)
                return Error.Conflict("CommercialTransaction.Status", "Only a priced transaction can be cancelled.");
            var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanCancelCommercialTransaction);
            if (denied is not null) return denied;
            var now = Now;
            transaction.Status = CommercialTransactionStatus.Cancelled; transaction.CancelledAt = now;
            transaction.CancelledById = context.CurrentActorId; transaction.CancellationReason = reason;
            transaction.Version++; transaction.UpdatedAt = now; transaction.LastUpdatedById = context.CurrentActorId;
            foreach (var list in transaction.PackingLists.Where(list => list.ReleasedAt == null)) list.ReleasedAt = now;
            await context.SaveChangesAsync();
            return Result.Success();
        });

    private async Task<string> NextCode(DateTime at)
    {
        var prefix = $"CT-{at:yyMMdd}-";
        var codes = await context.CommercialTransactions.IgnoreQueryFilters().Where(item => item.Code.StartsWith(prefix))
            .Select(item => item.Code).ToListAsync();
        var last = codes.Select(code => int.TryParse(code[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max();
        return $"{prefix}{last + 1:000}";
    }

    public async Task<Paginateable<IEnumerable<CommercialTransactionSummaryDto>>> List(CommercialTransactionStatus? status, Guid? customerId,
        int page, int pageSize, string search)
    {
        var query = context.CommercialTransactions.AsNoTracking();
        if (status.HasValue) query = query.Where(item => item.Status == status);
        if (customerId.HasValue) query = query.Where(item => item.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.Customer.Name.ToLower().Contains(term));
        }
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync();
        var ids = await query.OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(item => item.Id).ToListAsync();
        var rows = await Summaries(ids);
        return new Paginateable<IEnumerable<CommercialTransactionSummaryDto>>
        {
            Data = ids.Select(id => rows.Single(row => row.Id == id)).ToList(), PageIndex = page,
            PageCount = (int)Math.Ceiling(total / (double)pageSize), TotalRecordCount = total, NumberOfPagesToShow = pageSize,
            StartPageIndex = 1, StopPageIndex = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)),
        };
    }

    public async Task<Result<CommercialTransactionDetailDto>> Get(Guid id)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var summary = (await Summaries([id])).SingleOrDefault();
        if (summary is null) return Missing;
        var transaction = await context.CommercialTransactions.AsNoTracking().Include(item => item.Lines).Include(item => item.PackingLists)
            .SingleAsync(item => item.Id == id);
        var lists = await Load(transaction.PackingLists.Select(item => item.AllocateProductionOrderId).ToList());
        var currencies = await CustomerPricingResolver.CurrencyLabelsAsync(context);
        var revisions = new Dictionary<Guid, string>();
        var lines = new List<CommercialLineDto>();
        foreach (var list in lists.OrderBy(list => list.CreatedAt))
        {
            foreach (var line in transaction.Lines.Where(line => line.AllocateProductionOrderId == list.Id))
            {
                var source = list.Products.FirstOrDefault(item => item.ProductId == line.ProductId && item.ProductPackingId == line.ProductPackingId);
                var currency = CustomerPricingResolver.Label(currencies, line.CurrencyId);
                lines.Add(new CommercialLineDto
                {
                    PackingListId = list.Id, PackingListReference = Reference(list), ProductId = line.ProductId, ProductCode = source?.Product?.Code,
                    ProductName = source?.Product?.Name, ProductPackingId = line.ProductPackingId, PackingStyle = source?.ProductPacking?.Name,
                    DepartmentName = source?.Product?.Department?.Name, Packs = line.Quantity, UnitPrice = line.UnitPrice,
                    DiscountPercent = line.DiscountPercent, Amount = line.Amount, CurrencyId = line.CurrencyId, CurrencySymbol = currency?.Symbol,
                    CurrencyName = currency?.Name, PriceSource = line.PriceSource,
                    PriceSourceReference = await SourceReference(line.PriceSource, line.PriceListRevisionId, revisions),
                    Batches = source?.FulfilledQuantities.GroupBy(quantity => quantity.FinishedGoodsTransferNote?.BatchManufacturingRecord?.BatchNumber)
                        .Select(group => new CommercialBatchDto
                        {
                            BatchNumber = group.Key, Packs = group.Sum(quantity => quantity.Quantity),
                            ManufacturingDate = group.First().FinishedGoodsTransferNote?.BatchManufacturingRecord?.ManufacturingDate,
                            ExpiryDate = group.First().FinishedGoodsTransferNote?.BatchManufacturingRecord?.ExpiryDate,
                        }).OrderBy(batch => batch.ExpiryDate).ThenBy(batch => batch.BatchNumber).ToList() ?? [],
                });
            }
        }
        return new CommercialTransactionDetailDto
        {
            Id = summary.Id, Code = summary.Code, Status = summary.Status, CustomerId = summary.CustomerId, CustomerName = summary.CustomerName,
            CreatedAt = summary.CreatedAt, CreatedBy = summary.CreatedBy, PricedAt = summary.PricedAt, PackingListCount = summary.PackingListCount,
            TotalPacks = summary.TotalPacks, Totals = summary.Totals, Version = summary.Version, Notes = transaction.Notes,
            CancelledAt = transaction.CancelledAt, CancellationReason = transaction.CancellationReason, Lines = lines,
            PackingLists = lists.OrderBy(list => list.CreatedAt).Select(list => new CommercialTransactionPackingListDto
            {
                Id = list.Id, Reference = Reference(list), Departments = Departments(list),
                TotalPacks = transaction.Lines.Where(line => line.AllocateProductionOrderId == list.Id).Sum(line => line.Quantity),
                Changed = transaction.Status == CommercialTransactionStatus.Priced
                    && (list.CancelledAt.HasValue || list.RevisionRequiredAt.HasValue || list.DeletedAt.HasValue),
            }).ToList(),
        };
    }

    private async Task<List<CommercialTransactionSummaryDto>> Summaries(IReadOnlyCollection<Guid> ids)
    {
        var rows = await context.CommercialTransactions.AsNoTracking().Where(item => ids.Contains(item.Id)).Select(item => new
        {
            item.Id, item.Code, item.Status, item.CustomerId, CustomerName = item.Customer.Name, item.CreatedAt, item.PricedAt, item.Version,
            CreatedBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
            PackingListCount = item.PackingLists.Count,
            Lines = item.Lines.Select(line => new { line.Quantity, line.Amount, line.CurrencyId }).ToList(),
        }).ToListAsync();
        var currencies = await CustomerPricingResolver.CurrencyLabelsAsync(context);
        return rows.Select(row => new CommercialTransactionSummaryDto
        {
            Id = row.Id, Code = row.Code, Status = row.Status, CustomerId = row.CustomerId, CustomerName = row.CustomerName,
            CreatedAt = row.CreatedAt, CreatedBy = row.CreatedBy?.Trim(), PricedAt = row.PricedAt, Version = row.Version,
            PackingListCount = row.PackingListCount, TotalPacks = row.Lines.Sum(line => line.Quantity),
            Totals = row.Lines.GroupBy(line => line.CurrencyId).Select(group =>
            {
                var currency = CustomerPricingResolver.Label(currencies, group.Key);
                return new CommercialCurrencyTotalDto
                {
                    CurrencyId = group.Key, CurrencySymbol = currency?.Symbol, CurrencyName = currency?.Name, Amount = group.Sum(line => line.Amount),
                };
            }).OrderBy(total => total.CurrencyName).ToList(),
        }).ToList();
    }
}
