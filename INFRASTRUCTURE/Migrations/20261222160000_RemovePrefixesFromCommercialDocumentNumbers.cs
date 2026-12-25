using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

/// <summary>A PFI or invoice number is ENT/NT/2351126. "PFI NO." and "INV.NO." belong to the printed page, so the prefixes saved with earlier numbers are removed.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261222160000_RemovePrefixesFromCommercialDocumentNumbers")]
public sealed class RemovePrefixesFromCommercialDocumentNumbers : Migration
{
    private static readonly string[] Tables = ["CommercialTransactions", "CommercialTransactionRevisions"];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var table in Tables)
            migrationBuilder.Sql($$"""
                UPDATE "{{table}}" SET "PfiCode" = substring("PfiCode" FROM 5) WHERE "PfiCode" LIKE 'PFI-%';
                UPDATE "{{table}}" SET "InvoiceCode" = substring("InvoiceCode" FROM 5) WHERE "InvoiceCode" LIKE 'INV-%';
                """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var table in Tables)
            migrationBuilder.Sql($$"""
                UPDATE "{{table}}" SET "PfiCode" = 'PFI-' || "PfiCode" WHERE "PfiCode" IS NOT NULL;
                UPDATE "{{table}}" SET "InvoiceCode" = 'INV-' || "InvoiceCode" WHERE "InvoiceCode" IS NOT NULL;
                """);
    }
}
