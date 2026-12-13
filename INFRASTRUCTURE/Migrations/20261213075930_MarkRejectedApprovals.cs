using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <summary>
    /// Marks documents whose own status has no word for a rejection, and opens required stages that were held up by an optional one.
    /// </summary>
    public partial class MarkRejectedApprovals : Migration
    {
        /// <summary>The document's table, its stage table and the column that links them.</summary>
        private static readonly (string Documents, string Stages, string Key)[] Marked =
        [
            ("PurchaseOrders", "PurchaseOrderApprovals", "PurchaseOrderId"),
            ("BillingSheets", "BillingSheetApprovals", "BillingSheetId"),
            ("ProformaInvoices", "ProformaInvoiceApprovals", "ProformaInvoiceId"),
            ("ShipmentDocuments", "ShipmentDocumentApprovals", "ShipmentDocumentId"),
            ("JobRequests", "JobRequestApprovals", "JobRequestId"),
            ("ProductionExtraPackings", "ProductionExtraPackingApprovals", "ProductionExtraPackingId"),
            ("FinishedGoodsTransferNotes", "FinishedGoodsTransferNoteApprovals", "FinishedGoodsTransferNoteId"),
            ("Requisitions", "RequisitionApprovals", "RequisitionId"),
            ("RndProjects", "RndProjectApprovals", "RndProjectId"),
            ("AllocateProductionOrders", "AllocateProductionOrderApprovals", "AllocateProductionOrderId"),
            ("ProductionOrders", "ProductionOrderApprovals", "ProductionOrderId"),
        ];

        /// <summary>
        /// Every stage table with the columns that make one round. Test results were repaired by LinkStockTransferIssueSource, and a
        /// stock adjustment's alternatives are opened by its next decision.
        /// </summary>
        private static readonly (string Stages, string[] Round)[] Rounds =
        [
            .. Array.ConvertAll(Marked, item => (item.Stages, item.Stages == "RequisitionApprovals" ? new[] { item.Key, "ContentRevision" } : new[] { item.Key })),
            ("ApprovedVendorListApprovals", ["ApprovedVendorListId", "ReviewSubmission"]),
            ("CostingPriceListApprovals", ["CostingPriceListId"]),
            ("CustomerQuotationApprovals", ["CustomerQuotationId"]),
            ("LeaveRequestApprovals", ["LeaveRequestId"]),
            ("OvertimeRequestApprovals", ["OvertimeRequestId"]),
            ("PaymentApprovals", ["PaymentId"]),
            ("PayrollRunApprovals", ["PayrollRunId"]),
            ("PerformanceReviewApprovals", ["PerformanceReviewId"]),
            ("SupplierPricingAgreementApprovals", ["SupplierPricingAgreementId"]),
            ("QcApprovals", ["EntityType", "EntityId", "ApprovalRound"]),
            ("StockRequisitionIssueApprovals", ["StockRequisitionIssueId"]),
            ("RndFormulationApprovals", ["RndFormulationId"]),
            ("RndTechnologyTransferApprovals", ["RndTechnologyTransferId"]),
            ("ShipmentDiscrepancyApprovals", ["ShipmentDiscrepancyId"]),
            ("StaffRequisitionApprovals", ["StaffRequisitionId"]),
            ("StockDiscrepancyApprovals", ["StockDiscrepancyId"]),
            ("StpRevisionApprovals", ["StpRevisionId"]),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Writes report history left waiting by an earlier migration in the same transaction, so these tables may be changed.
            migrationBuilder.Sql("SET CONSTRAINTS ALL IMMEDIATE; SET CONSTRAINTS ALL DEFERRED;");

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "ShipmentDocuments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "RndProjects",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "Requisitions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "PurchaseOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "ProformaInvoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "ProductionOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "ProductionExtraPackings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "JobRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "FinishedGoodsTransferNotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "BillingSheets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovalRejectedAt",
                table: "AllocateProductionOrders",
                type: "timestamp with time zone",
                nullable: true);

            foreach (var (documents, stages, key) in Marked)
            {
                // A requisition repaired after its rejection has a newer revision, and a purchase order being checked again (4) or
                // revised (10), or any document back in review, is no longer rejected.
                var current = documents switch
                {
                    "Requisitions" => """AND stage."ContentRevision" = document."ContentRevision" """,
                    "PurchaseOrders" => """AND document."Status" NOT IN (4, 10)""",
                    _ => "",
                };
                migrationBuilder.Sql($"""
                    UPDATE "{documents}" document
                    SET "ApprovalRejectedAt" = rejected.at
                    FROM (
                        SELECT document."Id" AS id, MAX(COALESCE(stage."ApprovalTime", stage."CreatedAt", now())) AS at
                        FROM "{documents}" document
                        JOIN "{stages}" stage ON stage."{key}" = document."Id" AND stage."Status" = 2 {current}
                        WHERE NOT document."Approved"
                          AND NOT EXISTS (SELECT 1 FROM "DocumentReviews" review
                              WHERE review."ModelId" = document."Id" AND review."Status" IN (0, 1))
                        GROUP BY document."Id"
                    ) rejected
                    WHERE document."Id" = rejected.id;
                    """);
            }

            foreach (var (stages, round) in Rounds)
            {
                var columns = string.Join(", ", Array.ConvertAll(round, column => $"stage.\"{column}\""));
                var same = string.Join(" AND ", Array.ConvertAll(round, column => $"stage.\"{column}\" = held.\"{column}\""));
                // Held up: an optional stage is open, no required stage is, and one is still needed.
                migrationBuilder.Sql($"""
                    UPDATE "{stages}" stage
                    SET "ActivatedAt" = now()
                    FROM (
                        SELECT {columns}, MIN(stage."Order") FILTER (WHERE stage."Required" AND stage."Status" = 0) AS next_order
                        FROM "{stages}" stage
                        GROUP BY {columns}
                        HAVING BOOL_OR(NOT stage."Required" AND stage."Status" = 0 AND stage."ActivatedAt" IS NOT NULL)
                           AND NOT BOOL_OR(stage."Required" AND stage."Status" = 0 AND stage."ActivatedAt" IS NOT NULL)
                           AND NOT BOOL_OR(stage."Status" = 2)
                    ) held
                    WHERE {same} AND stage."Required" AND stage."Status" = 0
                      AND stage."Order" = held.next_order;
                    """);
            }

            migrationBuilder.Sql("SET CONSTRAINTS ALL IMMEDIATE; SET CONSTRAINTS ALL DEFERRED;");

            migrationBuilder.Sql("""
                INSERT INTO "Alerts" ("Id", "Title", "NotificationType", "AlertTypes", "TimeFrame", "IsConfigurable", "IsDisabled", "CreatedAt")
                SELECT gen_random_uuid(), 'Document rejected', 30, ARRAY[1], INTERVAL '0', TRUE, FALSE, now()
                WHERE NOT EXISTS (SELECT 1 FROM "Alerts" WHERE "NotificationType" = 30);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DELETE FROM "Alerts" WHERE "NotificationType" = 30;""");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "ShipmentDocuments");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "RndProjects");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "Requisitions");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "ProformaInvoices");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "ProductionOrders");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "ProductionExtraPackings");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "JobRequests");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "BillingSheets");

            migrationBuilder.DropColumn(
                name: "ApprovalRejectedAt",
                table: "AllocateProductionOrders");
        }
    }
}
