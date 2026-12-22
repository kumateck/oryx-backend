using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Reports;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class ReportRepository
{
    private sealed record InvoicedPart(DateTime At, string Number, Guid? ProductId, Guid CurrencyId, decimal Amount);

    /// <summary>
    /// The invoices of one customer. An invoice counts once the customer's purchase order has matched it; invoices of the earlier
    /// proforma route count once issued, unless voided.
    /// </summary>
    public async Task<Result<CustomerInvoicesReportDto>> GetCustomerInvoices(CustomerInvoicesFilter filter, Guid userId, CancellationToken cancellationToken = default)
    {
        async Task<bool> Allowed() => (await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanViewCustomerInvoicesReport);
        var refused = Error.Forbidden("Report.Permission", "The customer invoices report key is required.");
        if (!await Allowed()) return refused;
        if (filter.CustomerId is not { } customerId || customerId == Guid.Empty || filter.Year is not (>= 2000 and <= 2200) || filter.Month is < 1 or > 12)
            return Error.Validation("Report.Scope", "Choose a customer and a year, or a month.");
        var customer = await context.Customers.IgnoreQueryFilters().AsNoTracking().Where(item => item.Id == customerId)
            .Select(item => new { item.Name }).SingleOrDefaultAsync(cancellationToken);
        if (customer is null) return Error.NotFound("Report.Customer", "The customer was not found.");

        var start = new DateTime(filter.Year.Value, filter.Month ?? 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var parts = await InvoicedParts(customerId, start, filter.Month.HasValue ? start.AddMonths(1) : start.AddYears(1), cancellationToken);

        var productIds = parts.Select(part => part.ProductId).OfType<Guid>().Distinct().ToList();
        // A product deleted since, or of another department than the reader's, was still invoiced.
        var departments = await context.Products.IgnoreQueryFilters().AsNoTracking().Where(product => productIds.Contains(product.Id))
            .Select(product => new { product.Id, product.DepartmentId, product.Department.Name }).ToDictionaryAsync(product => product.Id, cancellationToken);
        var currencies = await CustomerPricingResolver.CurrencyLabelsAsync(context);
        var rows = parts.GroupBy(part =>
            {
                var department = part.ProductId is { } id ? departments.GetValueOrDefault(id) : null;
                return (part.At, part.Number, part.CurrencyId, department?.DepartmentId, department?.Name);
            })
            .Select(group => new CustomerInvoiceRowDto
            {
                InvoicedAt = group.Key.At, InvoiceNumber = group.Key.Number, DepartmentId = group.Key.DepartmentId, DepartmentName = group.Key.Name,
                CurrencyId = group.Key.CurrencyId, Currency = CustomerPricingResolver.Label(currencies, group.Key.CurrencyId) is { } currency ? string.IsNullOrWhiteSpace(currency.Symbol) ? currency.Name : currency.Symbol : null,
                Amount = group.Sum(part => part.Amount),
            })
            .OrderBy(row => row.InvoicedAt).ThenBy(row => row.InvoiceNumber, StringComparer.Ordinal).ThenBy(row => row.DepartmentName, StringComparer.Ordinal).ToList();

        if (!await Allowed()) return refused;
        return new CustomerInvoicesReportDto
        {
            CustomerId = customerId, CustomerName = customer.Name, Year = filter.Year.Value, Month = filter.Month, GeneratedAt = DateTime.UtcNow, Rows = rows,
        };
    }

    private async Task<List<InvoicedPart>> InvoicedParts(Guid customerId, DateTime start, DateTime end, CancellationToken cancellationToken)
    {
        var transactions = await context.CommercialTransactions.AsNoTracking()
            .Where(item => item.CustomerId == customerId && item.Status == CommercialTransactionStatus.Approved && item.InvoiceCode != null
                && item.InvoiceGeneratedAt >= start && item.InvoiceGeneratedAt < end)
            .Select(item => new { item.InvoiceCode, item.InvoiceGeneratedAt, Lines = item.Lines.Select(line => new { line.ProductId, line.CurrencyId, line.Amount }).ToList() })
            .ToListAsync(cancellationToken);
        var parts = transactions.SelectMany(item => item.Lines.Select(line =>
            new InvoicedPart(item.InvoiceGeneratedAt.Value, item.InvoiceCode,
                line.ProductId, line.CurrencyId, line.Amount))).ToList();

        var earlier = await context.Invoices.IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.CustomerId == customerId && !item.Voided && item.CreatedAt >= start && item.CreatedAt < end)
            .Select(item => new { item.Code, item.CreatedAt, Amounts = item.Amounts.Select(amount => new { amount.CurrencyId, amount.Amount }).ToList(), item.ProformaInvoiceId })
            .ToListAsync(cancellationToken);
        var proformas = earlier.Select(item => item.ProformaInvoiceId).ToList();
        var lines = (await context.ProformaInvoices.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => proformas.Contains(item.Id))
            .SelectMany(item => item.Products.Where(line => line.DeletedAt == null).Select(line => new { ProformaId = item.Id, line.ProductId, line.PriceCurrencyId, line.UnitPrice, line.Quantity }))
            .ToListAsync(cancellationToken)).ToLookup(line => line.ProformaId);
        foreach (var invoice in earlier)
        {
            var priced = lines[invoice.ProformaInvoiceId].Where(line => line.UnitPrice.HasValue && line.PriceCurrencyId.HasValue)
                .Select(line => new InvoicedPart(invoice.CreatedAt, invoice.Code, line.ProductId, line.PriceCurrencyId.Value, line.UnitPrice.Value * line.Quantity)).ToList();
            // The amount saved on the invoice is what the customer owes. Its lines are used only when they add up to it.
            var agrees = priced.GroupBy(part => part.CurrencyId).ToDictionary(group => group.Key, group => group.Sum(part => part.Amount)) is var sums
                && sums.Count == invoice.Amounts.Count && invoice.Amounts.All(amount => sums.TryGetValue(amount.CurrencyId, out var sum) && Math.Abs(sum - amount.Amount) < 0.01m);
            if (agrees) { parts.AddRange(priced); continue; }
            Guid? product = lines[invoice.ProformaInvoiceId].Select(line => (Guid?)line.ProductId).FirstOrDefault();
            parts.AddRange(invoice.Amounts.Select(amount => new InvoicedPart(invoice.CreatedAt, invoice.Code, product, amount.CurrencyId, amount.Amount)));
        }
        return parts;
    }
}
