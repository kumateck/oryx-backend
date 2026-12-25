using System.Text;
using APP.Services.ErrorLogging;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace APP.Tests.FinanceLedger;

/// <summary>Account numbers, payment files and bank statements must never reach the activity log or the error log.</summary>
public sealed class FinanceBankLogTests
{
    private const string Company = "/api/v1/finance-ledger/companies/7d1f0a53-8f0c-4a55-9a5b-3f7c4b6a1e10/";

    public static TheoryData<string> BankPaths => new()
    {
        "bank-accounts", "bank-accounts/1/number", "bank-details", "bank-details/1/approve", "payment-runs/1/bank-file", "payment-runs/1/bank-file/check", "bank-statements", "bank-statements/preview", "Bank-Statements",
        "bank-lines/1/cost", "bank-matches", "bank-transfers", "bank-reconciliations",
    };

    [Theory, MemberData(nameof(BankPaths))]
    public async Task Neither_log_keeps_the_body_of_a_bank_address(string path)
    {
        // The field names here are ones that hiding by name does not know, and the text is cut in the middle as a long file would be.
        const string body = """{"fileContent":"PAY000001-01,GB33TEST00001111","number":"0099001122""";
        Assert.Equal(ActivityLogContent.BankBody, ActivityLogContent.Body(Company + path, "application/json", body));

        var context = new DefaultHttpContext();
        context.Request.Path = Company + path;
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        Assert.Equal(ActivityLogContent.BankBody, await ErrorLogRequestSnapshot.ReadBodyAsync(context.Request, 4000));
    }

    [Theory]
    [InlineData("/api/v1/finance-ledger/companies/1/payment-runs")]
    [InlineData("/api/v1/finance-ledger/companies/1/entries")]
    [InlineData("/api/v1/bank-holidays")]
    public async Task Other_addresses_are_kept_as_before(string path)
    {
        const string body = """{"reason":"Late bill"}""";
        Assert.Equal(body, ActivityLogContent.Body(path, "application/json", body));
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        Assert.Equal(body, await ErrorLogRequestSnapshot.ReadBodyAsync(context.Request, 4000));
    }
}
