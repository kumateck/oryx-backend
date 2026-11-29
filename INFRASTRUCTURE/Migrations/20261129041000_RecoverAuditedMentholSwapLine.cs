using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261129041000_RecoverAuditedMentholSwapLine")]
public sealed class RecoverAuditedMentholSwapLine : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        -- The legacy shelf-stock cascade deleted the second line. The approval's audit
        -- transaction records both the depleted original row and the 800 g replacement
        -- received on the asking shelf. Never reconstruct quantities without that evidence.
        INSERT INTO "SwapRequests_SecondSwapShelfMaterialBatches"
            ("SwapRequestId", "ShelfMaterialBatchId", "WarehouseLocationShelfId", "MaterialBatchId", "UoMId", "Quantity")
        SELECT swap."Id", original."Id", original."WarehouseLocationShelfId",
               original."MaterialBatchId", original."UoMId", first."Quantity"
        FROM "SwapRequests" swap
        JOIN "SwapRequests_FirstSwapShelfMaterialBatches" first ON first."SwapRequestId" = swap."Id"
        JOIN "ReportHistoryVersions" depleted
          ON depleted."TransactionId" = 8754199 AND depleted."TableName" = 'ShelfMaterialBatches'
          AND depleted."RecordedAt" BETWEEN swap."ActionedAt" AND swap."ActionedAt" + interval '1 second'
          AND depleted."Payload"->>'Id' = '01a19c78-54cf-75ef-ac76-459d05aa425b'
          AND depleted."Payload"->>'DeletedAt' IS NOT NULL
          AND (depleted."Payload"->>'Quantity')::numeric = 0
        CROSS JOIN LATERAL jsonb_to_record(depleted."Payload")
          AS original("Id" uuid, "WarehouseLocationShelfId" uuid, "MaterialBatchId" uuid, "UoMId" uuid)
        JOIN "WarehouseLocationShelves" shelf ON shelf."Id" = original."WarehouseLocationShelfId"
        JOIN "WarehouseLocationRacks" rack ON rack."Id" = shelf."WarehouseLocationRackId"
        JOIN "WarehouseLocations" location ON location."Id" = rack."WarehouseLocationId"
        JOIN "MaterialBatches" given ON given."Id" = first."MaterialBatchId"
        JOIN "MaterialBatches" taken ON taken."Id" = original."MaterialBatchId"
        WHERE swap."Id" = '01a2242a-2e65-7771-a966-42c6182cd7c7'
          AND swap."Status" = 1 AND swap."DeletedAt" IS NULL
          AND first."MaterialBatchId" = 'ba36593c-1bce-4bf9-a78b-b11b162a81fa'
          AND first."Quantity" = 800000 AND first."UoMId" = original."UoMId"
          AND original."MaterialBatchId" = 'e6c35377-7532-4418-9c0a-176ffa0209f1'
          AND given."MaterialId" = taken."MaterialId" AND location."WarehouseId" = swap."SecondWarehouseId"
          AND NOT EXISTS (
              SELECT 1 FROM "SwapRequests_SecondSwapShelfMaterialBatches" line
              WHERE line."SwapRequestId" = swap."Id"
          )
          AND EXISTS (
              SELECT 1 FROM "ReportHistoryVersions" received
              WHERE received."TransactionId" = depleted."TransactionId"
                AND received."TableName" = 'ShelfMaterialBatches'
                AND received."Payload"->>'Id' = '01a2242b-119e-76bf-a8b0-c1f9a22ae640'
                AND received."Payload"->>'WarehouseLocationShelfId' = first."WarehouseLocationShelfId"::text
                AND received."Payload"->>'MaterialBatchId' = original."MaterialBatchId"::text
                AND received."Payload"->>'UoMId' = original."UoMId"::text
                AND (received."Payload"->>'Quantity')::numeric = first."Quantity"
          );
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The restored audit fact is valid data under both schemas.
    }
}
