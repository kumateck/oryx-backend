using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.Reports;

public class CustomerInvoicesFilter
{
    [Required] public Guid? CustomerId { get; set; }
    [Required, Range(2000, 2200)] public int? Year { get; set; }
    /// <summary>One month of the year. Without it the report covers the whole year.</summary>
    [Range(1, 12)] public int? Month { get; set; }
}

/// <summary>What a customer was invoiced in a year or a month, one row for each invoice and department.</summary>
public class CustomerInvoicesReportDto
{
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public int Year { get; set; }
    public int? Month { get; set; }
    public DateTime GeneratedAt { get; set; }
    /// <summary>Oldest invoice first.</summary>
    public List<CustomerInvoiceRowDto> Rows { get; set; } = [];
}

/// <summary>One department's part of an invoice. Amounts keep the invoice's currency and are never converted.</summary>
public class CustomerInvoiceRowDto
{
    /// <summary>The date on the invoice.</summary>
    public DateTime InvoicedAt { get; set; }
    /// <summary>The number as printed on the invoice, without its INV prefix.</summary>
    public string InvoiceNumber { get; set; }
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Guid CurrencyId { get; set; }
    public string Currency { get; set; }
    public decimal Amount { get; set; }
}
