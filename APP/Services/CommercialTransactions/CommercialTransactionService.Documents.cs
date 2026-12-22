using APP.Repository;
using APP.Services.Production;
using APP.Services.Reviews;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Reviews;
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
            var id = Guid.NewGuid();
            var transaction = new CommercialTransaction
            {
                Id = id, Lines = Lines(id, priced), Code = await NextCode(pricedAt), CustomerId = lists[0].ProductionOrder.CustomerId,
                Status = CommercialTransactionStatus.Priced, PricedAt = pricedAt, Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                CreatedAt = pricedAt, CreatedById = context.CurrentActorId,
                PackingLists = lists.Select(list => new CommercialTransactionPackingList { Id = Guid.NewGuid(), AllocateProductionOrderId = list.Id }).ToList(),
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
            // Until the customer's PO is reconciled the transaction can be cancelled; its PFI and invoice are kept as voided records.
            if (transaction.Status is CommercialTransactionStatus.Approved or CommercialTransactionStatus.Cancelled || transaction.CustomerPoReconciledAt.HasValue)
                return Error.Conflict("CommercialTransaction.Status", "Only a transaction whose customer PO has not been reconciled can be cancelled.");
            // Goods may be loaded before the order is approved; they come off the vehicle before the transaction goes.
            if (await context.LoadingRecordLines.Where(line => line.LoadingRecord.CommercialTransactionId == id && line.LoadingRecord.DeletedAt == null && line.LoadedPacks > 0)
                    .Select(line => line.LoadingRecord.Code).Distinct().ToListAsync() is { Count: > 0 } loaded)
                return Error.Conflict("CommercialTransaction.Loaded", $"Its goods are loaded on {string.Join(", ", loaded)}. Unload them before cancelling.");
            var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanCancelCommercialTransaction);
            if (denied is not null) return denied;
            var now = Now;
            transaction.Status = CommercialTransactionStatus.Cancelled; transaction.CancelledAt = now;
            transaction.CancelledById = context.CurrentActorId; transaction.CancellationReason = reason;
            transaction.Version++; transaction.UpdatedAt = now; transaction.LastUpdatedById = context.CurrentActorId;
            var released = transaction.PackingLists.Where(list => list.ReleasedAt == null).ToList();
            foreach (var list in released) list.ReleasedAt = now;
            // Damaged packs not replaced yet are no longer owed: a new transaction prices what each packing list holds.
            var listIds = released.Select(list => list.AllocateProductionOrderId).ToList();
            foreach (var damage in await context.FinishedGoodsRepackagings.Where(item => item.Source == DOMAIN.Entities.FinishedGoods.FinishedGoodsRepackagingSource.Loading
                         && item.AllocateProductionOrderId != null && listIds.Contains(item.AllocateProductionOrderId.Value) && item.DamagedQuantity > item.ReplacedPacks * item.UnitsPerPack).ToListAsync())
                damage.AllocateProductionOrderId = null;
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

    public Task<Paginateable<IEnumerable<CommercialTransactionSummaryDto>>> List(CommercialTransactionStatus? status, Guid? customerId,
        int page, int pageSize, string search)
    {
        var query = context.CommercialTransactions.AsNoTracking();
        if (status.HasValue) query = query.Where(item => item.Status == status);
        return Page(query, customerId, page, pageSize, search, rows => rows.OrderByDescending(item => item.CreatedAt));
    }

    private async Task<Paginateable<IEnumerable<CommercialTransactionSummaryDto>>> Page(IQueryable<CommercialTransaction> query, Guid? customerId,
        int page, int pageSize, string search, Func<IQueryable<CommercialTransaction>, IOrderedQueryable<CommercialTransaction>> order)
    {
        if (customerId.HasValue) query = query.Where(item => item.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.Customer.Name.ToLower().Contains(term)
                || item.PfiCode.ToLower().Contains(term) || item.InvoiceCode.ToLower().Contains(term) || item.CustomerPoNumber.ToLower().Contains(term));
        }
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync();
        var ids = await order(query).ThenBy(item => item.Id).Skip((page - 1) * pageSize).Take(pageSize)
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
                    LineId = line.Id, PackingListId = list.Id, PackingListReference = Reference(list), ProductId = line.ProductId, ProductCode = source?.Product?.Code,
                    ProductName = source?.Product?.Name, ProductPackingId = line.ProductPackingId, PackingStyle = source?.ProductPacking?.Name,
                    PacksPerShipper = PerShipper(source?.ProductPacking),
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
        var people = await People([transaction.PfiGeneratedById, transaction.InvoiceGeneratedById, transaction.PfiSentById, transaction.CustomerPoReconciledById]);
        var customer = await context.Customers.AsNoTracking().IgnoreQueryFilters().Where(item => item.Id == transaction.CustomerId)
            .Select(item => new { item.Address, item.Email, item.Phone, Terms = item.TermsOfPayment.Name, item.TermsOfPayment.DueDays }).SingleOrDefaultAsync();
        var poFile = transaction.CustomerPoAttachmentId is { } fileId
            ? await context.Attachments.AsNoTracking().Where(item => item.Id == fileId).Select(item => new { item.Name, item.Reference }).SingleOrDefaultAsync()
            : null;
        var files = await context.Attachments.AsNoTracking().Where(item => item.ModelId == id && item.ModelType == ModelType)
            .OrderByDescending(item => item.CreatedAt).Select(item => new { item.Id, item.Name, item.Reference }).ToListAsync();
        var authorised = await Authorised(transaction);
        var listSigners = new Dictionary<Guid, List<DocumentSignerDto>>();
        foreach (var list in lists) listSigners[list.Id] = await ListSigners(list);
        return new CommercialTransactionDetailDto
        {
            Attachments = files.Select(file => new DOMAIN.Entities.Attachments.AttachmentDto
            {
                Id = file.Id, Name = file.Name, Reference = file.Reference,
                Link = $"/api/v1/file/{ModelType.ToLower()}/{id}/{Uri.EscapeDataString(file.Reference ?? "")}",
            }).ToList(),
            CustomerAddress = customer?.Address, CustomerEmail = customer?.Email, CustomerPhone = customer?.Phone,
            PaymentTerms = customer?.DueDays is > 0 and var days ? $"Within {days} days after date of invoice" : customer?.Terms,
            PfiCode = summary.PfiCode, InvoiceCode = summary.InvoiceCode, PfiSentAt = summary.PfiSentAt, DocumentsApprovedAt = summary.DocumentsApprovedAt,
            RevisionNumber = summary.RevisionNumber, PfiSentTo = transaction.PfiSentTo, Revisions = await Revisions(id), CustomerPoNumber = summary.CustomerPoNumber,
            CustomerPoDate = summary.CustomerPoDate, ApprovedAt = summary.ApprovedAt, RejectedAt = summary.RejectedAt, RejectionReason = summary.RejectionReason,
            PfiGeneratedAt = transaction.PfiGeneratedAt, PfiGeneratedBy = Name(people, transaction.PfiGeneratedById),
            InvoiceGeneratedAt = transaction.InvoiceGeneratedAt, InvoiceGeneratedBy = Name(people, transaction.InvoiceGeneratedById),
            PfiSigners = await DocumentSigners.Resolve(context, [new(DocumentSignerRole.Prepared, transaction.PfiGeneratedById, transaction.PfiGeneratedAt), authorised]),
            InvoiceSigners = await DocumentSigners.Resolve(context, [new(DocumentSignerRole.Prepared, transaction.InvoiceGeneratedById, transaction.InvoiceGeneratedAt), authorised]),
            PfiSentBy = Name(people, transaction.PfiSentById), CustomerPoAttachmentId = transaction.CustomerPoAttachmentId,
            CustomerPoAttachmentName = poFile?.Name,
            CustomerPoAttachmentLink = poFile is null ? null : $"/api/v1/file/{ModelType.ToLower()}/{transaction.Id}/{Uri.EscapeDataString(poFile.Reference ?? "")}",
            CustomerPoNotes = transaction.CustomerPoNotes, CustomerPoReconciledAt = transaction.CustomerPoReconciledAt,
            CustomerPoReconciledBy = Name(people, transaction.CustomerPoReconciledById),
            Id = summary.Id, Code = summary.Code, Status = summary.Status, CustomerId = summary.CustomerId, CustomerName = summary.CustomerName,
            CreatedAt = summary.CreatedAt, CreatedBy = summary.CreatedBy, PricedAt = summary.PricedAt, PackingListCount = summary.PackingListCount,
            TotalPacks = summary.TotalPacks, Totals = summary.Totals, Version = summary.Version, Notes = transaction.Notes,
            CancelledAt = transaction.CancelledAt, CancellationReason = transaction.CancellationReason, Lines = lines,
            PackingLists = lists.OrderBy(list => list.CreatedAt).Select(list => new CommercialTransactionPackingListDto
            {
                Id = list.Id, Reference = Reference(list), Departments = Departments(list), Signers = listSigners[list.Id],
                TotalPacks = transaction.Lines.Where(line => line.AllocateProductionOrderId == list.Id).Sum(line => line.Quantity),
                Changed = transaction.Status is not (CommercialTransactionStatus.Cancelled or CommercialTransactionStatus.Approved)
                    && (list.CancelledAt.HasValue || list.RevisionRequiredAt.HasValue || list.DeletedAt.HasValue),
                AwaitingApproval = transaction.Status == CommercialTransactionStatus.RecostRequired && (list.SubmittedAt is null || !list.Approved),
            }).ToList(),
        };
    }

    private static decimal? PerShipper(DOMAIN.Entities.Products.ProductPacking style) => style?.PackPerShipper is > 0 and var packs ? packs : null;

    /// <summary>The last person to approve the documents as they stand. Nobody signs before the approval, or for an automatic one.</summary>
    private async Task<SignerEntry> Authorised(CommercialTransaction transaction)
    {
        var made = transaction.InvoiceGeneratedAt;
        if ((transaction.DocumentsApprovedAt ?? transaction.ApprovedAt) is null || made is null) return new(DocumentSignerRole.Approved, null, null);
        var last = await context.ApprovalActionLogs.AsNoTracking()
            .Where(row => row.ModelId == transaction.Id && row.UserId != null && row.Status == ApprovalStatus.Approved && row.CreatedAt >= made)
            .OrderByDescending(row => row.CreatedAt).Select(row => new { row.UserId, row.CreatedAt }).FirstOrDefaultAsync();
        return new(DocumentSignerRole.Approved, last?.UserId, last?.CreatedAt);
    }

    private async Task<List<DocumentSignerDto>> ListSigners(AllocateProductionOrder list)
    {
        var check = await context.DocumentReviews.AsNoTracking()
            .Where(item => item.ModelType == ReviewDocumentTypes.PackingList && item.ModelId == list.Id && item.Status == DocumentReviewStatus.Confirmed)
            .OrderByDescending(item => item.Submission).Select(item => new { item.ReviewedById, item.ReviewedAt }).FirstOrDefaultAsync();
        var approver = await ReviewDocumentTypes.FinalApproverAsync(context, ReviewDocumentTypes.PackingList, list.Id);
        return await DocumentSigners.Resolve(context, [new(DocumentSignerRole.Prepared, list.CreatedById, list.SubmittedAt ?? list.CreatedAt),
            new(DocumentSignerRole.Checked, check?.ReviewedById, check?.ReviewedAt), new(DocumentSignerRole.Approved, approver.UserId, approver.At)]);
    }

    private async Task<Dictionary<Guid, string>> People(IEnumerable<Guid?> ids)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        return await context.Users.AsNoTracking().IgnoreQueryFilters().Where(user => wanted.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => (user.FirstName + " " + user.LastName).Trim());
    }

    private static string Name(Dictionary<Guid, string> people, Guid? id) => id is { } key ? people.GetValueOrDefault(key) : null;

    private async Task<List<CommercialTransactionSummaryDto>> Summaries(IReadOnlyCollection<Guid> ids)
    {
        var rows = await context.CommercialTransactions.AsNoTracking().Where(item => ids.Contains(item.Id)).Select(item => new
        {
            item.Id, item.Code, item.Status, item.CustomerId, CustomerName = item.Customer.Name, CustomerEmail = item.Customer.Email, item.CreatedAt, item.PricedAt, item.Version,
            item.PfiCode, item.InvoiceCode, item.PfiSentAt, item.DocumentsApprovedAt, item.RevisionNumber, item.CustomerPoNumber, item.CustomerPoDate, item.ApprovedAt, item.RejectedAt, item.RejectionReason,
            CreatedBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
            PackingListCount = item.PackingLists.Count,
            Lines = item.Lines.Select(line => new { line.Quantity, line.Amount, line.CurrencyId }).ToList(),
        }).ToListAsync();
        var currencies = await CustomerPricingResolver.CurrencyLabelsAsync(context);
        return rows.Select(row => new CommercialTransactionSummaryDto
        {
            Id = row.Id, Code = row.Code, Status = row.Status, CustomerId = row.CustomerId, CustomerName = row.CustomerName, CustomerEmail = row.CustomerEmail,
            CreatedAt = row.CreatedAt, CreatedBy = row.CreatedBy?.Trim(), PricedAt = row.PricedAt, Version = row.Version,
            PfiCode = row.PfiCode, InvoiceCode = row.InvoiceCode, PfiSentAt = row.PfiSentAt, DocumentsApprovedAt = row.DocumentsApprovedAt, RevisionNumber = row.RevisionNumber, CustomerPoNumber = row.CustomerPoNumber,
            CustomerPoDate = row.CustomerPoDate, ApprovedAt = row.ApprovedAt, RejectedAt = row.RejectedAt, RejectionReason = row.RejectionReason,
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
