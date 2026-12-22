using SHARED.Services.Identity;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.Reports;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using Xunit;

namespace APP.Tests.Reporting;

public sealed class CustomerInvoicesReportTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    private readonly ApplicationDbContext db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor());
    private readonly Guid actor = Guid.NewGuid(), customer = Guid.NewGuid(), dollar = Guid.NewGuid(), cedi = Guid.NewGuid();
    private Guid tablet, syrup;
    private ReportRepository Reports => new(db, null!, null!, NullLogger<ReportRepository>.Instance);
    private static DateTime Utc(int year, int month, int day) => new(year, month, day, 9, 0, 0, DateTimeKind.Utc);

    private async Task Seed(string key = PermissionKeys.CanViewCustomerInvoicesReport)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = "Finance" };
        var claim = new IdentityRoleClaim<Guid> { Id = 1, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
        db.AddRange(role, claim, new User { Id = actor, UserName = "finance" }, new IdentityUserRole<Guid> { UserId = actor, RoleId = role.Id },
            new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = key, Type = "View" },
            new Customer { Id = customer, Name = "International Trade" }, new Currency { Id = dollar, Name = "US Dollar", Symbol = "USD" }, new Currency { Id = cedi, Name = "Cedi", Symbol = "GHS" });
        tablet = Product("Tablet"); syrup = Product("Syrup");
        await db.SaveChangesAsync();
    }

    private Guid Product(string department)
    {
        var made = new Department { Id = Guid.NewGuid(), Name = department, Type = DepartmentType.Production };
        var product = new Product { Id = Guid.NewGuid(), Name = department + " product", Code = department, DepartmentId = made.Id };
        db.AddRange(made, product);
        return product.Id;
    }

    private void Invoice(string code, DateTime at, CommercialTransactionStatus status, params (Guid Product, Guid Currency, decimal Amount)[] lines) =>
        db.CommercialTransactions.Add(new CommercialTransaction
        {
            Id = Guid.NewGuid(), Code = "CT-" + code, CustomerId = customer, Status = status, InvoiceCode = code, InvoiceGeneratedAt = at,
            Lines = lines.Select(line => new CommercialTransactionLine { Id = Guid.NewGuid(), ProductId = line.Product, CurrencyId = line.Currency, Amount = line.Amount, Quantity = 1 }).ToList(),
        });

    private Task<Result<CustomerInvoicesReportDto>> Read(int? year = 2026, int? month = null, Guid? who = null) =>
        Reports.GetCustomerInvoices(new CustomerInvoicesFilter { CustomerId = who ?? customer, Year = year, Month = month }, actor);

    [Fact]
    public async Task A_year_lists_accepted_invoices_by_date_with_each_departments_amount_and_a_month_lists_its_own()
    {
        await Seed();
        Invoice("ENT/NT/0020226", Utc(2026, 2, 4), CommercialTransactionStatus.Approved, (syrup, dollar, 50), (tablet, dollar, 20), (tablet, dollar, 5), (tablet, cedi, 7));
        Invoice("ENT/NT/0010126", Utc(2026, 1, 21), CommercialTransactionStatus.Approved, (tablet, dollar, 18_910));
        Invoice("ENT/NT/0030226", Utc(2026, 2, 5), CommercialTransactionStatus.AwaitingApproval, (tablet, dollar, 1));
        Invoice("ENT/NT/0040226", Utc(2026, 2, 6), CommercialTransactionStatus.Cancelled, (tablet, dollar, 1));
        Invoice("ENT/NT/0000125", Utc(2025, 12, 31), CommercialTransactionStatus.Approved, (tablet, dollar, 1));
        Invoice("ENT/NT/0010127", Utc(2027, 1, 1), CommercialTransactionStatus.Approved, (tablet, dollar, 1));
        await db.SaveChangesAsync();

        var year = (await Read()).Value;
        Assert.Equal("International Trade", year.CustomerName);
        Assert.Equal([("ENT/NT/0010126", "Tablet", 18_910m), ("ENT/NT/0020226", "Syrup", 50m), ("ENT/NT/0020226", "Tablet", 25m), ("ENT/NT/0020226", "Tablet", 7m)],
            year.Rows.Select(row => (row.InvoiceNumber, row.DepartmentName, row.Amount)).OrderBy(row => row.InvoiceNumber).ThenBy(row => row.DepartmentName).ThenByDescending(row => row.Amount));
        Assert.Equal(Utc(2026, 1, 21), year.Rows[0].InvoicedAt);
        Assert.Equal(cedi, year.Rows.Single(row => row.Amount == 7).CurrencyId);

        var february = (await Read(month: 2)).Value;
        Assert.Equal(2, february.Month);
        Assert.Equal(["ENT/NT/0020226"], february.Rows.Select(row => row.InvoiceNumber).Distinct());
        Assert.Empty((await Read(month: 3)).Value.Rows);
    }

    [Fact]
    public async Task Earlier_invoices_count_unless_voided_and_keep_the_amount_saved_on_them()
    {
        await Seed();
        async Task Issue(string code, decimal saved, bool voided)
        {
            var proforma = new ProformaInvoice { Id = Guid.NewGuid(), Code = "PF-" + code, Products = [
                new() { Id = Guid.NewGuid(), ProductId = tablet, Quantity = 2, UnitPrice = 10, PriceCurrencyId = dollar }, new() { Id = Guid.NewGuid(), ProductId = syrup, Quantity = 1, UnitPrice = 5, PriceCurrencyId = dollar }] };
            var invoice = new Invoice { Id = Guid.NewGuid(), Code = code, CustomerId = customer, ProformaInvoiceId = proforma.Id, Voided = voided, Amounts = [new() { Id = Guid.NewGuid(), CurrencyId = dollar, Amount = saved }] };
            db.AddRange(proforma, invoice);
            await db.SaveChangesAsync();
            invoice.CreatedAt = Utc(2026, 6, 1);
            await db.SaveChangesAsync();
        }
        await Issue("OLD-1", 25, false); await Issue("OLD-2", 99, false); await Issue("OLD-3", 25, true);
        var rows = (await Read()).Value.Rows;
        Assert.Equal([("OLD-1", "Syrup", 5m), ("OLD-1", "Tablet", 20m)], rows.Where(row => row.InvoiceNumber == "OLD-1").Select(row => (row.InvoiceNumber, row.DepartmentName, row.Amount)));
        Assert.Equal(99, Assert.Single(rows, row => row.InvoiceNumber == "OLD-2").Amount);
        Assert.DoesNotContain(rows, row => row.InvoiceNumber == "OLD-3");
    }

    [Fact]
    public async Task The_report_needs_its_own_key_a_customer_and_a_year()
    {
        await Seed(PermissionKeys.CanViewInvoicedProductsReport);
        Assert.Equal("Report.Permission", (await Read()).Error.Code);
        db.RoleClaims.Single().ClaimValue = PermissionKeys.CanViewCustomerInvoicesReport;
        db.PermissionTypes.Single().Key = PermissionKeys.CanViewCustomerInvoicesReport;
        await db.SaveChangesAsync();
        Assert.Equal("Report.Scope", (await Read(year: null)).Error.Code);
        Assert.Equal("Report.Scope", (await Read(month: 13)).Error.Code);
        Assert.Equal("Report.Customer", (await Read(who: Guid.NewGuid())).Error.Code);
    }
}
