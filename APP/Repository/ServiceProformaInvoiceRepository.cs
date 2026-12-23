using APP.Services.Approvals;
using DOMAIN.Entities.Approvals;
using APP.Services.Documents;
using APP.IRepository;
using APP.Services.Email;
using APP.Services.Pdf;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class ServiceProformaInvoiceRepository(
    ApplicationDbContext context,
    IMapper mapper,
    UserManager<User> userManager,
    IEmailService emailService,
    IPdfService pdfService) : IServiceProformaInvoiceRepository
{
    public async Task<Result<Guid>> RequestServiceProformaInvoice(RequestServiceProformaInvoiceRequest request, Guid requestedById, bool sendEmail = true)
    {
        var jobOrder = await context.JobOrders
            .AsSplitQuery()
            .Include(j => j.SelectedQuotation)
            .ThenInclude(q => q.Items)
            .Include(j => j.SelectedQuotation)
            .ThenInclude(q => q.ServiceProvider)
            .Include(j => j.JobRequest).Include(jobOrder => jobOrder.Service)
            .FirstOrDefaultAsync(j => j.Id == request.JobOrderId);

        if (jobOrder is null)
            return Error.NotFound("JobOrder.NotFound", "Job order not found");

        if (jobOrder.Status != JobOrderStatus.QuotationSelected)
            return Error.Validation("JobOrder.InvalidStatus", 
                "A quotation must be selected before requesting proforma invoice");

        var quotation = await context.ServiceQuotations
            .AsSplitQuery()
            .Include(q => q.Items)
            .Include(q => q.ServiceProvider)
            .Include(q => q.Currency)
            .FirstOrDefaultAsync(q => q.Id == request.ServiceQuotationId && q.JobOrderId == request.JobOrderId);

        if (quotation is null)
            return Error.NotFound("ServiceQuotation.NotFound", "Service quotation not found");

        if (!quotation.IsSelected)
            return Error.Validation("Quotation.NotSelected", "This quotation has not been selected");

        var requestedBy = await userManager.FindByIdAsync(requestedById.ToString());
        if (requestedBy is null) return Error.Validation("User.Invalid", "User Invalid");

        // Check if proforma invoice already requested
        var existingProforma = await context.ServiceProformaInvoices
            .FirstOrDefaultAsync(p => p.JobOrderId == request.JobOrderId && p.ServiceQuotationId == request.ServiceQuotationId);

        if (existingProforma != null)
            return Error.Validation("ProformaInvoice.AlreadyRequested", "Proforma invoice has already been requested for this quotation");

        // Create proforma invoice request
        var proformaInvoice = new ServiceProformaInvoice
        {
            JobOrderId = request.JobOrderId,
            ServiceQuotationId = request.ServiceQuotationId,
            ServiceProviderId = quotation.ServiceProviderId,
            RequestedDate = DateTime.UtcNow,
            RequestedById = requestedById,
            Notes = request.Notes,
            ServiceCharge = quotation.NegotiatedServiceCharge ?? quotation.TotalServiceCharge,
            CurrencyId = quotation.CurrencyId,
            Status = ServiceProformaInvoiceStatus.Requested,
            // Copy items from quotation
            Items = quotation.Items.Select(item => new ServiceProformaInvoiceItem
            {
                ItemId = item.ItemId,
                Quantity = item.Quantity,
                UnitOfMeasureId = item.UnitOfMeasureId,
                UnitPrice = item.NegotiatedUnitPrice ?? item.UnitPrice,
            }).ToList()
        };

        await context.ServiceProformaInvoices.AddAsync(proformaInvoice);

        // Update job order
        jobOrder.ServiceProformaInvoiceId = proformaInvoice.Id;
        jobOrder.Status = JobOrderStatus.ProformaInvoiceRequested;
        context.JobOrders.Update(jobOrder);

        await context.SaveChangesAsync();
        if (!sendEmail) return proformaInvoice.Id;

        // Send email to service provider requesting proforma invoice
        try
        {
            // Laid out like every other procurement document, in the body and as a PDF.
            var email = ProcurementDocuments.ServiceProformaInvoiceRequest(
                jobOrder,
                quotation.ServiceProvider,
                proformaInvoice.ServiceCharge,
                DocumentText.Currency(quotation.Currency?.Symbol, quotation.Currency?.Name),
                request.Notes,
                proformaInvoice.RequestedDate);

            emailService.SendMail(
                quotation.ServiceProvider.Name,
                quotation.ServiceProvider.Email,
                email.Subject,
                email.RenderBody(),
                email.Attachments(pdfService));
        }
        catch (Exception)
        {
            // Log error but don't fail the operation
            // In production, you might want to log this to a logging service
        }

        return proformaInvoice.Id;
    }

    public async Task<Result> RespondServiceProformaInvoice(RespondServiceProformaInvoiceRequest request)
    {
        var proformaInvoice = await context.ServiceProformaInvoices
            .AsSplitQuery()
            .Include(p => p.JobOrder)
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == request.ServiceProformaInvoiceId);

        if (proformaInvoice is null)
            return Error.NotFound("ServiceProformaInvoice.NotFound",
                "Service proforma invoice not found");

        if (proformaInvoice.Status != ServiceProformaInvoiceStatus.Requested)
            return Error.Validation("ProformaInvoice.InvalidStatus",
                "Proforma invoice has already been responded to");

        foreach (var updated in request.UpdatedItems ?? [])
        {
            if (proformaInvoice.Items.All(i => i.Id != updated.ServiceProformaInvoiceItemId))
                return Error.Validation("ProformaInvoice.UnknownItem", "A changed line does not belong to this proforma invoice.");
            if (updated.UnitPrice is < 0 || updated.Quantity is <= 0)
                return Error.Validation("ProformaInvoice.InvalidItem", "Line prices cannot be negative and quantities must be above zero.");
        }

        proformaInvoice.InvoiceNumber = request.InvoiceNumber;
        proformaInvoice.ResponseReceivedDate = request.ResponseDate;
        proformaInvoice.ResponseNotes = request.ResponseNotes;
        proformaInvoice.ProformaInvoiceDocumentUrl = request.ProformaInvoiceDocumentUrl;
        proformaInvoice.Status = ServiceProformaInvoiceStatus.ResponseReceived;

        // Update items if provided
        if (request.UpdatedItems != null && request.UpdatedItems.Count != 0)
        {
            foreach (var updatedItem in request.UpdatedItems)
            {
                var item = proformaInvoice.Items.FirstOrDefault(i 
                    => i.Id == updatedItem.ServiceProformaInvoiceItemId);
                if (item != null)
                {
                    if (updatedItem.UnitPrice.HasValue)
                        item.UnitPrice = updatedItem.UnitPrice.Value;
                    if (updatedItem.Quantity.HasValue)
                        item.Quantity = updatedItem.Quantity.Value;
                }
            }
        }

        // Update job order status
        proformaInvoice.JobOrder.Status = JobOrderStatus.ProformaInvoiceReceived;
        if (await DirectApprovals.Automatic(context, DirectApprovalTypes.ServiceInvoice, proformaInvoice.Id, null))
            proformaInvoice.Status = ServiceProformaInvoiceStatus.Approved;
        context.ServiceProformaInvoices.Update(proformaInvoice);
        context.JobOrders.Update(proformaInvoice.JobOrder);

        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result> ApproveServiceProformaInvoice(ApproveServiceProformaInvoiceRequest request)
    {
        var proformaInvoice = await context.ServiceProformaInvoices
            .AsSplitQuery()
            .Include(p => p.JobOrder)
            .FirstOrDefaultAsync(p => p.Id == request.ServiceProformaInvoiceId);

        if (proformaInvoice is null)
            return Error.NotFound("ServiceProformaInvoice.NotFound",
                "Service proforma invoice not found");

        if (proformaInvoice.Status != ServiceProformaInvoiceStatus.ResponseReceived)
            return Error.Validation("ProformaInvoice.InvalidStatus",
                "Proforma invoice must have a response before approval");

        var approvedBy = await userManager.FindByIdAsync(request.ApprovedById.ToString());
        if (approvedBy is null) return Error.Validation("User.Invalid",
            "User Invalid");

        var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.ServiceInvoice, proformaInvoice.Id, request.ApprovedById, ApprovalStatus.Approved, request.ApprovalComments);
        if (decided.IsFailure) return decided.Error;
        if (decided.Value) proformaInvoice.Status = ServiceProformaInvoiceStatus.Approved;
        return await DirectApprovals.Save(context);
    }

    public async Task<Result<Paginateable<IEnumerable<ServiceProformaInvoiceDto>>>> GetServiceProformaInvoices(int page, 
        int pageSize,
        ServiceProformaInvoiceStatus? status = null, 
        Guid? jobOrderId = null, 
        Guid? serviceProviderId = null,
        bool memoPending = false)
    {
        var query = context.ServiceProformaInvoices
            .AsSplitQuery()
            .Include(p => p.JobOrder)
                .ThenInclude(p => p.Service)
            .Include(p => p.ServiceQuotation)
                .ThenInclude(p => p.ServiceProvider)
            .Include(p => p.ServiceProvider)
            .Include(p => p.Currency)
            .Include(p => p.Items)
                .ThenInclude(i => i.Item)
            .Include(p => p.Items)
                .ThenInclude(i => i.UnitOfMeasure)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }

        if (jobOrderId.HasValue)
        {
            query = query.Where(p => p.JobOrderId == jobOrderId.Value);
        }

        if (serviceProviderId.HasValue)
        {
            query = query.Where(p => p.ServiceProviderId == serviceProviderId.Value);
        }

        // Approved proformas whose job order has no service memo yet.
        if (memoPending)
        {
            query = query.Where(p => p.Status == ServiceProformaInvoiceStatus.Approved && p.JobOrder.ServiceMemoId == null);
        }

        return await PaginationHelper.GetPaginatedResultAsync(query, page, pageSize,
            mapper.Map<ServiceProformaInvoiceDto>);
    }

    public async Task<Result<ServiceProformaInvoiceDto>> GetServiceProformaInvoice(Guid id)
    {
        var proformaInvoice = await context.ServiceProformaInvoices
            .AsSplitQuery()
            .Include(p => p.JobOrder).ThenInclude(j => j.JobRequest)
            .Include(p => p.ServiceQuotation).ThenInclude(q => q.Items)
            .Include(p => p.ServiceProvider)
            .Include(p => p.Currency)
            .Include(p => p.Items).ThenInclude(i => i.Item)
            .Include(p => p.Items).ThenInclude(i => i.UnitOfMeasure)
            .FirstOrDefaultAsync(p => p.Id == id);

        if (proformaInvoice is null)
            return Error.NotFound("ServiceProformaInvoice.NotFound", "Service proforma invoice not found");

        return mapper.Map<ServiceProformaInvoiceDto>(proformaInvoice);
    }
}

