using System.Linq;
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class RebuildRnd : Migration
    {
        /// <summary>Tables that hold raw entries. Rows can be added and never changed.</summary>
        private static readonly string[] AddOnly =
        [
            "RndEvents", "RndSignatures", "RndTestResults", "RndTrialFormulaLines", "RndStageEntries", "RndWeighings", "RndWeighingChecks", "RndMethodResults"
        ];

        /// <summary>Old shapes that cannot become the new ones. Parents come before their children.</summary>
        private static readonly string[] Replaced =
            ["RndTechnologyTransfers", "RndTechnologyTransferApprovals", "RndStabilityStudies", "RndStabilityPullPoints"];

        /// <summary>
        /// New tasks, given to the roles that already did the nearest existing one. Keys for the second person, for QC, for the
        /// store and for approval are given to nobody: the customer decides who holds them.
        /// </summary>
        private static readonly (string Existing, string[] Added)[] Grants =
        [
            ("CanEditRndTrialBatch",
            [
                "CanStartRndTrial", "CanRecordRndTrialStage", "CanHoldRndTrial", "CanEndRndTrial", "CanAbortRndTrial", "CanViewRndTestRequests",
                "CanRequestRndTest", "CanCancelRndTest", "CanRequestRndMaterial", "CanWeighRndMaterial",
                "CanReconcileRndMaterial", "CanViewRndDeviations", "CanRaiseRndDeviation", "CanAssessRndDeviation", "CanViewRndProductDesigns",
                "CanCreateRndProductDesign", "CanEditRndProductDesign", "CanViewRndProcedures", "CanCreateRndProcedure", "CanEditRndProcedure",
                "CanViewRndStabilityProtocols", "CanCreateRndStabilityProtocol", "CanEditRndStabilityProtocol", "CanViewRndTransferProtocols",
                "CanCreateRndTransferProtocol", "CanEditRndTransferProtocol", "CanViewRndTransferReports", "CanCreateRndTransferReport",
                "CanEditRndTransferReport", "CanViewRndDevelopmentReports", "CanCreateRndDevelopmentReport", "CanEditRndDevelopmentReport"
            ]),
            ("CanViewRndProjects",
            [
                "CanViewRndDossier"
            ]),
            ("CanUpdateRndProjectStatus",
            [
                "CanLinkRndProjectProduct"
            ]),
            ("CanEditRndAnalyticalMethod",
            [
                "CanRecordRndMethodResult"
            ]),
            ("CanCreateRndStabilityStudy",
            [
                "CanPullRndStabilitySample"
            ]),
            ("CanCreateRndTechnologyTransfer",
            [
                "CanStartRndTechnologyTransfer", "CanCancelRndTechnologyTransfer", "CanViewRndProductionDrafts"
            ])
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A stability study now needs an approved protocol and a transfer needs a procedure, so old rows cannot be converted. They are
            // kept, whole, in RndArchive. Repeated versions and codes, which old code could create, are numbered apart.
            migrationBuilder.Sql("""
                CREATE TABLE "RndArchive" ("Id" bigserial PRIMARY KEY, "TableName" text NOT NULL, "Row" jsonb NOT NULL, "ArchivedAt" timestamptz NOT NULL DEFAULT now());
                """);
            foreach (var table in Replaced)
                migrationBuilder.Sql($"""INSERT INTO "RndArchive" ("TableName", "Row") SELECT '{table}', to_jsonb(old) FROM "{table}" old;""");
            foreach (var table in Replaced.Reverse())
                migrationBuilder.Sql($"""DELETE FROM "{table}";""");
            migrationBuilder.Sql("""
                UPDATE "Approvals" SET "DeletedAt" = now() WHERE "ItemType" = 'RndTechnologyTransfer' AND "DeletedAt" IS NULL;

                UPDATE "RndProjects" project SET "Code" = project."Code" || '-' || numbered.repeat
                FROM (SELECT "Id", row_number() OVER (PARTITION BY "Code" ORDER BY "CreatedAt", "Id") AS repeat FROM "RndProjects") numbered
                WHERE numbered."Id" = project."Id" AND numbered.repeat > 1;

                UPDATE "RndFormulations" formula SET "Version" = numbered.version
                FROM (SELECT "Id", row_number() OVER (PARTITION BY "RndProjectId" ORDER BY "Version", "CreatedAt", "Id") AS version FROM "RndFormulations") numbered
                WHERE numbered."Id" = formula."Id" AND formula."RndProjectId" IN (
                    SELECT "RndProjectId" FROM "RndFormulations" GROUP BY "RndProjectId", "Version" HAVING count(*) > 1);

                UPDATE "RndTrialBatches" batch SET "BatchCode" = batch."BatchCode" || '-' || numbered.repeat
                FROM (SELECT "Id", row_number() OVER (PARTITION BY "BatchCode" ORDER BY "CreatedAt", "Id") AS repeat FROM "RndTrialBatches") numbered
                WHERE numbered."Id" = batch."Id" AND numbered.repeat > 1;

                -- A trial marked as running has no stages yet, so it goes back to planned and is started properly.
                UPDATE "RndTrialBatches" SET "Status" = 0 WHERE "Status" = 1;

                -- Reporting captures these tables with deferred triggers. Run them now: a table with waiting triggers cannot be altered.
                SET CONSTRAINTS ALL IMMEDIATE;
                SET CONSTRAINTS ALL DEFERRED;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityPullPoints_RndStabilityStudies_RndStabilityStud~",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityStudies_Forms_ProtocolFormId",
                table: "RndStabilityStudies");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityStudies_RndProjects_RndProjectId",
                table: "RndStabilityStudies");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityStudies_RndStabilityChambers_RndStabilityChambe~",
                table: "RndStabilityStudies");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTechnologyTransfers_Forms_GapAnalysisFormId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTechnologyTransfers_RndProjects_RndProjectId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTechnologyTransfers_users_ProtocolApprovedById",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropTable(
                name: "RndTechnologyTransferApprovals");

            migrationBuilder.DropIndex(
                name: "IX_RndTechnologyTransfers_GapAnalysisFormId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropIndex(
                name: "IX_RndTechnologyTransfers_ProtocolApprovedById",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropIndex(
                name: "IX_RndStabilityPullPoints_RndStabilityStudyId",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropIndex(
                name: "IX_RndFormulations_RndProjectId",
                table: "RndFormulations");

            migrationBuilder.DropColumn(
                name: "Approved",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "BillOfMaterialId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "GapAnalysisFormId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "ProtocolApprovalComments",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "ProtocolApprovedAt",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "ProtocolApprovedById",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "ResultsSummary",
                table: "RndStabilityPullPoints");

            migrationBuilder.RenameColumn(
                name: "RndStabilityChamberId",
                table: "RndStabilityStudies",
                newName: "ProtocolId");

            migrationBuilder.RenameColumn(
                name: "ProtocolFormId",
                table: "RndStabilityStudies",
                newName: "ClosedById");

            migrationBuilder.RenameIndex(
                name: "IX_RndStabilityStudies_RndStabilityChamberId",
                table: "RndStabilityStudies",
                newName: "IX_RndStabilityStudies_ProtocolId");

            migrationBuilder.RenameIndex(
                name: "IX_RndStabilityStudies_ProtocolFormId",
                table: "RndStabilityStudies",
                newName: "IX_RndStabilityStudies_ClosedById");

            migrationBuilder.RenameColumn(
                name: "Status",
                table: "RndStabilityPullPoints",
                newName: "WindowDays");

            migrationBuilder.AddColumn<string>(
                name: "AbortReason",
                table: "RndTrialBatches",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualYield",
                table: "RndTrialBatches",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Conclusion",
                table: "RndTrialBatches",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DevelopmentUseOnly",
                table: "RndTrialBatches",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DevelopmentUseReason",
                table: "RndTrialBatches",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EndedAt",
                table: "RndTrialBatches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EndedById",
                table: "RndTrialBatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FormulaVersion",
                table: "RndTrialBatches",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HoldReason",
                table: "RndTrialBatches",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Outcome",
                table: "RndTrialBatches",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProcedureId",
                table: "RndTrialBatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProductDisposition",
                table: "RndTrialBatches",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProductDispositionNote",
                table: "RndTrialBatches",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Purpose",
                table: "RndTrialBatches",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "RecordReviewComment",
                table: "RndTrialBatches",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecordReviewedAt",
                table: "RndTrialBatches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RecordReviewedById",
                table: "RndTrialBatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RndTechnologyTransferId",
                table: "RndTrialBatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartedAt",
                table: "RndTrialBatches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StartedById",
                table: "RndTrialBatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "RndTechnologyTransfers",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "RndTechnologyTransfers",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProcedureId",
                table: "RndTechnologyTransfers",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAt",
                table: "RndStabilityStudies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "RndStabilityStudies",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ConcludedShelfLifeMonths",
                table: "RndStabilityStudies",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Conclusion",
                table: "RndStabilityStudies",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConditionKey",
                table: "RndStabilityPullPoints",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MissedReason",
                table: "RndStabilityPullPoints",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RndStabilityChamberId",
                table: "RndStabilityPullPoints",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "RndTestRequestId",
                table: "RndStabilityPullPoints",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BaselineAt",
                table: "RndProjects",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BaselineJson",
                table: "RndProjects",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Purpose",
                table: "RndProjects",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestingDepartmentId",
                table: "RndProjects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StatusBeforeHold",
                table: "RndProjects",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                table: "RndProjects",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChangeReason",
                table: "RndFormulations",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LockedAt",
                table: "RndFormulations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SupersedesId",
                table: "RndFormulations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Function",
                table: "RndFormulationItems",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "OveragePercent",
                table: "RndFormulationItems",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OverageReason",
                table: "RndFormulationItems",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "RndAnalyticalMethods",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Technique",
                table: "RndAnalyticalMethods",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RndDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ChangeReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SupersedesId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndFormulationId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTechnologyTransferId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: true),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    LockedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SubmittedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndDocuments_RndDocuments_SupersedesId",
                        column: x => x.SupersedesId,
                        principalTable: "RndDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDocuments_RndFormulations_RndFormulationId",
                        column: x => x.RndFormulationId,
                        principalTable: "RndFormulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDocuments_RndProjects_RndProjectId",
                        column: x => x.RndProjectId,
                        principalTable: "RndProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDocuments_RndTechnologyTransfers_RndTechnologyTransferId",
                        column: x => x.RndTechnologyTransferId,
                        principalTable: "RndTechnologyTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDocuments_users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDocuments_users_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDocuments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndDocuments_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndDocuments_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndDocuments_users_ReviewedById",
                        column: x => x.ReviewedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDocuments_users_SubmittedById",
                        column: x => x.SubmittedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndMaterialLots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTrialBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    MaterialBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceShelfId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    UoMId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialName = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    MaterialCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LotNumber = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    Unit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    UsableUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IssuedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IssuedById = table.Column<Guid>(type: "uuid", nullable: true),
                    RefusalReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ReturnedQuantity = table.Column<decimal>(type: "numeric", nullable: true),
                    DestroyedQuantity = table.Column<decimal>(type: "numeric", nullable: true),
                    Variance = table.Column<decimal>(type: "numeric", nullable: true),
                    ReconciliationNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ReconciledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReconciledById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndMaterialLots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_MaterialBatches_MaterialBatchId",
                        column: x => x.MaterialBatchId,
                        principalTable: "MaterialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_Materials_MaterialId",
                        column: x => x.MaterialId,
                        principalTable: "Materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_RndTrialBatches_RndTrialBatchId",
                        column: x => x.RndTrialBatchId,
                        principalTable: "RndTrialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_ShelfMaterialBatches_SourceShelfId",
                        column: x => x.SourceShelfId,
                        principalTable: "ShelfMaterialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_UnitOfMeasures_UoMId",
                        column: x => x.UoMId,
                        principalTable: "UnitOfMeasures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_users_IssuedById",
                        column: x => x.IssuedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_users_ReconciledById",
                        column: x => x.ReconciledById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMaterialLots_users_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndMethodRequirements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndAnalyticalMethodId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Criterion = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Lower = table.Column<decimal>(type: "numeric", nullable: true),
                    Upper = table.Column<decimal>(type: "numeric", nullable: true),
                    Unit = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndMethodRequirements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndMethodRequirements_RndAnalyticalMethods_RndAnalyticalMet~",
                        column: x => x.RndAnalyticalMethodId,
                        principalTable: "RndAnalyticalMethods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMethodRequirements_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndMethodRequirements_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndMethodRequirements_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RndProductionDrafts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTechnologyTransferId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: true),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProductionApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ProductionApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    QualityApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    QualityApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    RejectedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RejectedById = table.Column<Guid>(type: "uuid", nullable: true),
                    RejectReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    BillOfMaterialId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndProductionDrafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_BillOfMaterials_BillOfMaterialId",
                        column: x => x.BillOfMaterialId,
                        principalTable: "BillOfMaterials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_RndTechnologyTransfers_RndTechnologyTra~",
                        column: x => x.RndTechnologyTransferId,
                        principalTable: "RndTechnologyTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_users_ProductionApprovedById",
                        column: x => x.ProductionApprovedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_users_QualityApprovedById",
                        column: x => x.QualityApprovedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndProductionDrafts_users_RejectedById",
                        column: x => x.RejectedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndTrialFormulaLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTrialBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    MaterialName = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    MaterialType = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Grade = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    BaseQuantity = table.Column<decimal>(type: "numeric", nullable: false),
                    PrescribedQuantity = table.Column<decimal>(type: "numeric", nullable: false),
                    Unit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Percentage = table.Column<decimal>(type: "numeric", nullable: true),
                    Function = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    OveragePercent = table.Column<decimal>(type: "numeric", nullable: true),
                    OverageReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndTrialFormulaLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndTrialFormulaLines_Materials_MaterialId",
                        column: x => x.MaterialId,
                        principalTable: "Materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTrialFormulaLines_RndTrialBatches_RndTrialBatchId",
                        column: x => x.RndTrialBatchId,
                        principalTable: "RndTrialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndTrialStages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTrialBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Instructions = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    NeedsRelease = table.Column<bool>(type: "boolean", nullable: false),
                    DefinitionJson = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AddedReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RepeatsStageId = table.Column<Guid>(type: "uuid", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    StartedById = table.Column<Guid>(type: "uuid", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FinishedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Notes = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: true),
                    SkipReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndTrialStages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndTrialStages_RndTrialBatches_RndTrialBatchId",
                        column: x => x.RndTrialBatchId,
                        principalTable: "RndTrialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTrialStages_RndTrialStages_RepeatsStageId",
                        column: x => x.RepeatsStageId,
                        principalTable: "RndTrialStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTrialStages_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTrialStages_users_FinishedById",
                        column: x => x.FinishedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTrialStages_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTrialStages_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTrialStages_users_StartedById",
                        column: x => x.StartedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndWeighings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndMaterialLotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Gross = table.Column<decimal>(type: "numeric", nullable: false),
                    Tare = table.Column<decimal>(type: "numeric", nullable: false),
                    Net = table.Column<decimal>(type: "numeric", nullable: false),
                    Balance = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CalibrationValidUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CorrectsId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    WeighedById = table.Column<Guid>(type: "uuid", nullable: false),
                    WeighedByName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    WeighedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndWeighings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndWeighings_RndMaterialLots_RndMaterialLotId",
                        column: x => x.RndMaterialLotId,
                        principalTable: "RndMaterialLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndWeighings_RndWeighings_CorrectsId",
                        column: x => x.CorrectsId,
                        principalTable: "RndWeighings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndWeighings_users_WeighedById",
                        column: x => x.WeighedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndMethodResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndMethodRequirementId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryNumber = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<decimal>(type: "numeric", nullable: true),
                    Observation = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Passed = table.Column<bool>(type: "boolean", nullable: false),
                    RawDataReference = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RecordedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedByName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndMethodResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndMethodResults_RndMethodRequirements_RndMethodRequirement~",
                        column: x => x.RndMethodRequirementId,
                        principalTable: "RndMethodRequirements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndMethodResults_users_RecordedById",
                        column: x => x.RecordedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndDeviations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTrialBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTrialStageId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndStabilityStudyId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTechnologyTransferId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Severity = table.Column<int>(type: "integer", nullable: true),
                    RaisedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RaisedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RootCause = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Impact = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CorrectiveAction = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    LimitsToDevelopment = table.Column<bool>(type: "boolean", nullable: false),
                    AssessedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AssessedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosureNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndDeviations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndDeviations_RndProjects_RndProjectId",
                        column: x => x.RndProjectId,
                        principalTable: "RndProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDeviations_RndStabilityStudies_RndStabilityStudyId",
                        column: x => x.RndStabilityStudyId,
                        principalTable: "RndStabilityStudies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDeviations_RndTechnologyTransfers_RndTechnologyTransferId",
                        column: x => x.RndTechnologyTransferId,
                        principalTable: "RndTechnologyTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDeviations_RndTrialBatches_RndTrialBatchId",
                        column: x => x.RndTrialBatchId,
                        principalTable: "RndTrialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDeviations_RndTrialStages_RndTrialStageId",
                        column: x => x.RndTrialStageId,
                        principalTable: "RndTrialStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDeviations_users_AssessedById",
                        column: x => x.AssessedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDeviations_users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndDeviations_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndDeviations_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndDeviations_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndDeviations_users_RaisedById",
                        column: x => x.RaisedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndStageEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTrialStageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Key = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Value = table.Column<decimal>(type: "numeric", nullable: true),
                    Unit = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ValidUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WithinLimits = table.Column<bool>(type: "boolean", nullable: true),
                    CorrectsId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RecordedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedByName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndStageEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndStageEntries_RndStageEntries_CorrectsId",
                        column: x => x.CorrectsId,
                        principalTable: "RndStageEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndStageEntries_RndTrialStages_RndTrialStageId",
                        column: x => x.RndTrialStageId,
                        principalTable: "RndTrialStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndStageEntries_users_RecordedById",
                        column: x => x.RecordedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndTestRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTrialBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTrialStageId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ArNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SampleType = table.Column<int>(type: "integer", nullable: false),
                    RndStabilityStudyId = table.Column<Guid>(type: "uuid", nullable: true),
                    HoldsTrial = table.Column<bool>(type: "boolean", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: false),
                    SampleQuantity = table.Column<decimal>(type: "numeric", nullable: true),
                    SampleUoMId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContainersSampled = table.Column<int>(type: "integer", nullable: true),
                    SamplingNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SampledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SampledById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReceivedById = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SubmittedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndTestRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_RndStabilityStudies_RndStabilityStudyId",
                        column: x => x.RndStabilityStudyId,
                        principalTable: "RndStabilityStudies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_RndTrialBatches_RndTrialBatchId",
                        column: x => x.RndTrialBatchId,
                        principalTable: "RndTrialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_RndTrialStages_RndTrialStageId",
                        column: x => x.RndTrialStageId,
                        principalTable: "RndTrialStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_UnitOfMeasures_SampleUoMId",
                        column: x => x.SampleUoMId,
                        principalTable: "UnitOfMeasures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTestRequests_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTestRequests_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTestRequests_users_ReceivedById",
                        column: x => x.ReceivedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_users_RequestedById",
                        column: x => x.RequestedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_users_SampledById",
                        column: x => x.SampledById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequests_users_SubmittedById",
                        column: x => x.SubmittedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndWeighingChecks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndWeighingId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckedByName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CheckedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndWeighingChecks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndWeighingChecks_RndWeighings_RndWeighingId",
                        column: x => x.RndWeighingId,
                        principalTable: "RndWeighings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndWeighingChecks_users_CheckedById",
                        column: x => x.CheckedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Subject = table.Column<int>(type: "integer", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTrialBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTrialStageId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTestRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    Detail = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndEvents_RndProjects_RndProjectId",
                        column: x => x.RndProjectId,
                        principalTable: "RndProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndEvents_RndTestRequests_RndTestRequestId",
                        column: x => x.RndTestRequestId,
                        principalTable: "RndTestRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndEvents_RndTrialBatches_RndTrialBatchId",
                        column: x => x.RndTrialBatchId,
                        principalTable: "RndTrialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndEvents_RndTrialStages_RndTrialStageId",
                        column: x => x.RndTrialStageId,
                        principalTable: "RndTrialStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndEvents_users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndSignatures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Subject = table.Column<int>(type: "integer", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTrialBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTestRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    Meaning = table.Column<int>(type: "integer", nullable: false),
                    SignedById = table.Column<Guid>(type: "uuid", nullable: false),
                    SignerName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    SignedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SignedContent = table.Column<string>(type: "text", nullable: true),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndSignatures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndSignatures_RndProjects_RndProjectId",
                        column: x => x.RndProjectId,
                        principalTable: "RndProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndSignatures_RndTestRequests_RndTestRequestId",
                        column: x => x.RndTestRequestId,
                        principalTable: "RndTestRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndSignatures_RndTrialBatches_RndTrialBatchId",
                        column: x => x.RndTrialBatchId,
                        principalTable: "RndTrialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndSignatures_users_SignedById",
                        column: x => x.SignedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RndTestRequestTests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTestRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RndAnalyticalMethodId = table.Column<Guid>(type: "uuid", nullable: true),
                    Method = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LimitType = table.Column<int>(type: "integer", nullable: false),
                    LowerLimit = table.Column<decimal>(type: "numeric", nullable: true),
                    UpperLimit = table.Column<decimal>(type: "numeric", nullable: true),
                    Requirement = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Unit = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndTestRequestTests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndTestRequestTests_RndAnalyticalMethods_RndAnalyticalMetho~",
                        column: x => x.RndAnalyticalMethodId,
                        principalTable: "RndAnalyticalMethods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequestTests_RndTestRequests_RndTestRequestId",
                        column: x => x.RndTestRequestId,
                        principalTable: "RndTestRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestRequestTests_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTestRequestTests_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTestRequestTests_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RndTestResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RndTestRequestTestId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryNumber = table.Column<int>(type: "integer", nullable: false),
                    Value = table.Column<decimal>(type: "numeric", nullable: true),
                    Observation = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Passed = table.Column<bool>(type: "boolean", nullable: true),
                    Instrument = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    RawDataReference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AnalysedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CorrectsResultId = table.Column<Guid>(type: "uuid", nullable: true),
                    CorrectionReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    RecordedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedByName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndTestResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndTestResults_RndTestRequestTests_RndTestRequestTestId",
                        column: x => x.RndTestRequestTestId,
                        principalTable: "RndTestRequestTests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestResults_RndTestResults_CorrectsResultId",
                        column: x => x.CorrectsResultId,
                        principalTable: "RndTestResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RndTestResults_users_RecordedById",
                        column: x => x.RecordedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialBatches_BatchCode",
                table: "RndTrialBatches",
                column: "BatchCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialBatches_EndedById",
                table: "RndTrialBatches",
                column: "EndedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialBatches_ProcedureId",
                table: "RndTrialBatches",
                column: "ProcedureId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialBatches_RecordReviewedById",
                table: "RndTrialBatches",
                column: "RecordReviewedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialBatches_RndTechnologyTransferId",
                table: "RndTrialBatches",
                column: "RndTechnologyTransferId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialBatches_StartedById",
                table: "RndTrialBatches",
                column: "StartedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransfers_Code",
                table: "RndTechnologyTransfers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransfers_ProcedureId",
                table: "RndTechnologyTransfers",
                column: "ProcedureId");

            migrationBuilder.CreateIndex(
                name: "IX_RndStabilityStudies_Code",
                table: "RndStabilityStudies",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndStabilityPullPoints_DueDate",
                table: "RndStabilityPullPoints",
                column: "DueDate");

            migrationBuilder.CreateIndex(
                name: "IX_RndStabilityPullPoints_RndStabilityChamberId",
                table: "RndStabilityPullPoints",
                column: "RndStabilityChamberId");

            migrationBuilder.CreateIndex(
                name: "IX_RndStabilityPullPoints_RndStabilityStudyId_ConditionKey_Tim~",
                table: "RndStabilityPullPoints",
                columns: new[] { "RndStabilityStudyId", "ConditionKey", "TimePointMonths" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndStabilityPullPoints_RndTestRequestId",
                table: "RndStabilityPullPoints",
                column: "RndTestRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_RndProjects_Code",
                table: "RndProjects",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndProjects_RequestingDepartmentId",
                table: "RndProjects",
                column: "RequestingDepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_RndFormulations_RndProjectId_Version",
                table: "RndFormulations",
                columns: new[] { "RndProjectId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndFormulations_SupersedesId",
                table: "RndFormulations",
                column: "SupersedesId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_AssessedById",
                table: "RndDeviations",
                column: "AssessedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_ClosedById",
                table: "RndDeviations",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_Code",
                table: "RndDeviations",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_CreatedById",
                table: "RndDeviations",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_LastDeletedById",
                table: "RndDeviations",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_LastUpdatedById",
                table: "RndDeviations",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_RaisedById",
                table: "RndDeviations",
                column: "RaisedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_RndProjectId",
                table: "RndDeviations",
                column: "RndProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_RndStabilityStudyId",
                table: "RndDeviations",
                column: "RndStabilityStudyId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_RndTechnologyTransferId",
                table: "RndDeviations",
                column: "RndTechnologyTransferId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_RndTrialBatchId",
                table: "RndDeviations",
                column: "RndTrialBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDeviations_RndTrialStageId",
                table: "RndDeviations",
                column: "RndTrialStageId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_ApprovedById",
                table: "RndDocuments",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_AuthorId",
                table: "RndDocuments",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_Code_Version",
                table: "RndDocuments",
                columns: new[] { "Code", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_CreatedById",
                table: "RndDocuments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_LastDeletedById",
                table: "RndDocuments",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_LastUpdatedById",
                table: "RndDocuments",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_OneOpen",
                table: "RndDocuments",
                column: "Code",
                unique: true,
                filter: "\"Status\" IN (0, 1, 2) AND \"LockedAt\" IS NULL AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_ReviewedById",
                table: "RndDocuments",
                column: "ReviewedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_RndFormulationId",
                table: "RndDocuments",
                column: "RndFormulationId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_RndProjectId_Kind",
                table: "RndDocuments",
                columns: new[] { "RndProjectId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_RndTechnologyTransferId",
                table: "RndDocuments",
                column: "RndTechnologyTransferId");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_SubmittedById",
                table: "RndDocuments",
                column: "SubmittedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndDocuments_SupersedesId",
                table: "RndDocuments",
                column: "SupersedesId");

            migrationBuilder.CreateIndex(
                name: "IX_RndEvents_ActorId",
                table: "RndEvents",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_RndEvents_RndProjectId",
                table: "RndEvents",
                column: "RndProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_RndEvents_RndTestRequestId",
                table: "RndEvents",
                column: "RndTestRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_RndEvents_RndTrialBatchId_OccurredAt",
                table: "RndEvents",
                columns: new[] { "RndTrialBatchId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RndEvents_RndTrialStageId",
                table: "RndEvents",
                column: "RndTrialStageId");

            migrationBuilder.CreateIndex(
                name: "IX_RndEvents_Subject_SubjectId",
                table: "RndEvents",
                columns: new[] { "Subject", "SubjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_CreatedById",
                table: "RndMaterialLots",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_IssuedById",
                table: "RndMaterialLots",
                column: "IssuedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_LastDeletedById",
                table: "RndMaterialLots",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_LastUpdatedById",
                table: "RndMaterialLots",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_MaterialBatchId",
                table: "RndMaterialLots",
                column: "MaterialBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_MaterialId",
                table: "RndMaterialLots",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_ReconciledById",
                table: "RndMaterialLots",
                column: "ReconciledById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_RequestedById",
                table: "RndMaterialLots",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_RndTrialBatchId",
                table: "RndMaterialLots",
                column: "RndTrialBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_SourceShelfId",
                table: "RndMaterialLots",
                column: "SourceShelfId");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_Status",
                table: "RndMaterialLots",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_UoMId",
                table: "RndMaterialLots",
                column: "UoMId");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_WarehouseId",
                table: "RndMaterialLots",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_RndMethodRequirements_CreatedById",
                table: "RndMethodRequirements",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMethodRequirements_LastDeletedById",
                table: "RndMethodRequirements",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMethodRequirements_LastUpdatedById",
                table: "RndMethodRequirements",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMethodRequirements_RndAnalyticalMethodId",
                table: "RndMethodRequirements",
                column: "RndAnalyticalMethodId");

            migrationBuilder.CreateIndex(
                name: "IX_RndMethodResults_RecordedById",
                table: "RndMethodResults",
                column: "RecordedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndMethodResults_RndMethodRequirementId_EntryNumber",
                table: "RndMethodResults",
                columns: new[] { "RndMethodRequirementId", "EntryNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_BillOfMaterialId",
                table: "RndProductionDrafts",
                column: "BillOfMaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_CreatedById",
                table: "RndProductionDrafts",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_LastDeletedById",
                table: "RndProductionDrafts",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_LastUpdatedById",
                table: "RndProductionDrafts",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_ProductId",
                table: "RndProductionDrafts",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_ProductionApprovedById",
                table: "RndProductionDrafts",
                column: "ProductionApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_QualityApprovedById",
                table: "RndProductionDrafts",
                column: "QualityApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_RejectedById",
                table: "RndProductionDrafts",
                column: "RejectedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndProductionDrafts_RndTechnologyTransferId_Kind",
                table: "RndProductionDrafts",
                columns: new[] { "RndTechnologyTransferId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndSignatures_RndProjectId",
                table: "RndSignatures",
                column: "RndProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_RndSignatures_RndTestRequestId",
                table: "RndSignatures",
                column: "RndTestRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_RndSignatures_RndTrialBatchId",
                table: "RndSignatures",
                column: "RndTrialBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_RndSignatures_SignedById",
                table: "RndSignatures",
                column: "SignedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndSignatures_Subject_SubjectId",
                table: "RndSignatures",
                columns: new[] { "Subject", "SubjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_RndStageEntries_CorrectsId",
                table: "RndStageEntries",
                column: "CorrectsId");

            migrationBuilder.CreateIndex(
                name: "IX_RndStageEntries_RecordedById",
                table: "RndStageEntries",
                column: "RecordedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndStageEntries_RndTrialStageId_Number",
                table: "RndStageEntries",
                columns: new[] { "RndTrialStageId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_ArNumber",
                table: "RndTestRequests",
                column: "ArNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_Code",
                table: "RndTestRequests",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_CreatedById",
                table: "RndTestRequests",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_DecidedById",
                table: "RndTestRequests",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_LastDeletedById",
                table: "RndTestRequests",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_LastUpdatedById",
                table: "RndTestRequests",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_ReceivedById",
                table: "RndTestRequests",
                column: "ReceivedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_RequestedById",
                table: "RndTestRequests",
                column: "RequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_RndStabilityStudyId",
                table: "RndTestRequests",
                column: "RndStabilityStudyId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_RndTrialBatchId",
                table: "RndTestRequests",
                column: "RndTrialBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_RndTrialStageId",
                table: "RndTestRequests",
                column: "RndTrialStageId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_SampledById",
                table: "RndTestRequests",
                column: "SampledById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_SampleUoMId",
                table: "RndTestRequests",
                column: "SampleUoMId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_Status",
                table: "RndTestRequests",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequests_SubmittedById",
                table: "RndTestRequests",
                column: "SubmittedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequestTests_CreatedById",
                table: "RndTestRequestTests",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequestTests_LastDeletedById",
                table: "RndTestRequestTests",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequestTests_LastUpdatedById",
                table: "RndTestRequestTests",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequestTests_RndAnalyticalMethodId",
                table: "RndTestRequestTests",
                column: "RndAnalyticalMethodId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestRequestTests_RndTestRequestId",
                table: "RndTestRequestTests",
                column: "RndTestRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestResults_CorrectsResultId",
                table: "RndTestResults",
                column: "CorrectsResultId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestResults_RecordedById",
                table: "RndTestResults",
                column: "RecordedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTestResults_RndTestRequestTestId_EntryNumber",
                table: "RndTestResults",
                columns: new[] { "RndTestRequestTestId", "EntryNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialFormulaLines_MaterialId",
                table: "RndTrialFormulaLines",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialFormulaLines_RndTrialBatchId",
                table: "RndTrialFormulaLines",
                column: "RndTrialBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialStages_CreatedById",
                table: "RndTrialStages",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialStages_FinishedById",
                table: "RndTrialStages",
                column: "FinishedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialStages_LastDeletedById",
                table: "RndTrialStages",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialStages_LastUpdatedById",
                table: "RndTrialStages",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialStages_OneRunning",
                table: "RndTrialStages",
                column: "RndTrialBatchId",
                unique: true,
                filter: "\"Status\" = 1 AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialStages_RepeatsStageId",
                table: "RndTrialStages",
                column: "RepeatsStageId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialStages_StartedById",
                table: "RndTrialStages",
                column: "StartedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndWeighingChecks_CheckedById",
                table: "RndWeighingChecks",
                column: "CheckedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndWeighingChecks_RndWeighingId",
                table: "RndWeighingChecks",
                column: "RndWeighingId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndWeighings_CorrectsId",
                table: "RndWeighings",
                column: "CorrectsId");

            migrationBuilder.CreateIndex(
                name: "IX_RndWeighings_RndMaterialLotId",
                table: "RndWeighings",
                column: "RndMaterialLotId");

            migrationBuilder.CreateIndex(
                name: "IX_RndWeighings_WeighedById",
                table: "RndWeighings",
                column: "WeighedById");

            migrationBuilder.AddForeignKey(
                name: "FK_RndFormulations_RndFormulations_SupersedesId",
                table: "RndFormulations",
                column: "SupersedesId",
                principalTable: "RndFormulations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndProjects_Departments_RequestingDepartmentId",
                table: "RndProjects",
                column: "RequestingDepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityPullPoints_RndStabilityChambers_RndStabilityCha~",
                table: "RndStabilityPullPoints",
                column: "RndStabilityChamberId",
                principalTable: "RndStabilityChambers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityPullPoints_RndStabilityStudies_RndStabilityStud~",
                table: "RndStabilityPullPoints",
                column: "RndStabilityStudyId",
                principalTable: "RndStabilityStudies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityPullPoints_RndTestRequests_RndTestRequestId",
                table: "RndStabilityPullPoints",
                column: "RndTestRequestId",
                principalTable: "RndTestRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityStudies_RndDocuments_ProtocolId",
                table: "RndStabilityStudies",
                column: "ProtocolId",
                principalTable: "RndDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityStudies_RndProjects_RndProjectId",
                table: "RndStabilityStudies",
                column: "RndProjectId",
                principalTable: "RndProjects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityStudies_users_ClosedById",
                table: "RndStabilityStudies",
                column: "ClosedById",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTechnologyTransfers_RndDocuments_ProcedureId",
                table: "RndTechnologyTransfers",
                column: "ProcedureId",
                principalTable: "RndDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTechnologyTransfers_RndProjects_RndProjectId",
                table: "RndTechnologyTransfers",
                column: "RndProjectId",
                principalTable: "RndProjects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTrialBatches_RndDocuments_ProcedureId",
                table: "RndTrialBatches",
                column: "ProcedureId",
                principalTable: "RndDocuments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTrialBatches_RndTechnologyTransfers_RndTechnologyTransfe~",
                table: "RndTrialBatches",
                column: "RndTechnologyTransferId",
                principalTable: "RndTechnologyTransfers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTrialBatches_users_EndedById",
                table: "RndTrialBatches",
                column: "EndedById",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTrialBatches_users_RecordReviewedById",
                table: "RndTrialBatches",
                column: "RecordReviewedById",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTrialBatches_users_StartedById",
                table: "RndTrialBatches",
                column: "StartedById",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // A project that is on hold returns to where it was. Approval is what moved it into development.
            migrationBuilder.Sql("""UPDATE "RndProjects" SET "StatusBeforeHold" = CASE WHEN "Approved" THEN 2 ELSE 0 END WHERE "Status" = 5;""");

            migrationBuilder.Sql("""
                CREATE FUNCTION public.oryx_rnd_add_only() RETURNS trigger LANGUAGE plpgsql AS $guard$
                BEGIN RAISE EXCEPTION '% can only be added to', TG_TABLE_NAME USING ERRCODE = '23514'; END; $guard$;
                """);
            foreach (var table in AddOnly)
                migrationBuilder.Sql($"""
                    CREATE TRIGGER rnd_add_only BEFORE UPDATE OR DELETE ON public."{table}"
                      FOR EACH ROW EXECUTE FUNCTION public.oryx_rnd_add_only();
                    CREATE TRIGGER rnd_no_truncate BEFORE TRUNCATE ON public."{table}"
                      FOR EACH STATEMENT EXECUTE FUNCTION public.oryx_rnd_add_only();
                    """);

            foreach (var (existing, added) in Grants)
            foreach (var key in added)
                migrationBuilder.Sql($"""
                    INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                    SELECT DISTINCT source."RoleId", 'permission', '{key}'
                    FROM "roleclaims" source
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                      AND NOT EXISTS (
                          SELECT 1 FROM "roleclaims" present
                          WHERE present."RoleId" = source."RoleId" AND present."ClaimType" = 'permission' AND present."ClaimValue" = '{key}');

                    INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                    SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), '{key}', target."Id", granted."Type"
                    FROM "roleclaims" source
                    JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                    JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission' AND target."ClaimValue" = '{key}'
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                      AND NOT EXISTS (
                          SELECT 1 FROM "PermissionTypes" present
                          WHERE present."RoleClaimId" = target."Id" AND present."Type" = granted."Type");
                    """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var key in Grants.SelectMany(item => item.Added))
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{key}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{key}';
                    """);
            foreach (var table in AddOnly)
                migrationBuilder.Sql($"""
                    DROP TRIGGER IF EXISTS rnd_add_only ON public."{table}";
                    DROP TRIGGER IF EXISTS rnd_no_truncate ON public."{table}";
                    """);
            // Rows written since the upgrade have no place in the old tables.
            migrationBuilder.Sql("""
                UPDATE "RndTrialBatches" SET "RndTechnologyTransferId" = NULL, "ProcedureId" = NULL;
                DELETE FROM "RndEvents"; DELETE FROM "RndSignatures"; DELETE FROM "RndDeviations"; DELETE FROM "RndProductionDrafts"; DELETE FROM "RndStabilityPullPoints";
                DELETE FROM "RndTestResults"; DELETE FROM "RndTestRequestTests"; DELETE FROM "RndTestRequests"; DELETE FROM "RndStabilityStudies";
                UPDATE "RndDocuments" SET "SupersedesId" = NULL, "RndTechnologyTransferId" = NULL;
                DELETE FROM "RndTechnologyTransfers"; DELETE FROM "RndDocuments";
                DROP FUNCTION public.oryx_rnd_add_only();
                SET CONSTRAINTS ALL IMMEDIATE;
                SET CONSTRAINTS ALL DEFERRED;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_RndFormulations_RndFormulations_SupersedesId",
                table: "RndFormulations");

            migrationBuilder.DropForeignKey(
                name: "FK_RndProjects_Departments_RequestingDepartmentId",
                table: "RndProjects");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityPullPoints_RndStabilityChambers_RndStabilityCha~",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityPullPoints_RndStabilityStudies_RndStabilityStud~",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityPullPoints_RndTestRequests_RndTestRequestId",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityStudies_RndDocuments_ProtocolId",
                table: "RndStabilityStudies");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityStudies_RndProjects_RndProjectId",
                table: "RndStabilityStudies");

            migrationBuilder.DropForeignKey(
                name: "FK_RndStabilityStudies_users_ClosedById",
                table: "RndStabilityStudies");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTechnologyTransfers_RndDocuments_ProcedureId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTechnologyTransfers_RndProjects_RndProjectId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTrialBatches_RndDocuments_ProcedureId",
                table: "RndTrialBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTrialBatches_RndTechnologyTransfers_RndTechnologyTransfe~",
                table: "RndTrialBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTrialBatches_users_EndedById",
                table: "RndTrialBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTrialBatches_users_RecordReviewedById",
                table: "RndTrialBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTrialBatches_users_StartedById",
                table: "RndTrialBatches");

            migrationBuilder.DropTable(
                name: "RndDeviations");

            migrationBuilder.DropTable(
                name: "RndDocuments");

            migrationBuilder.DropTable(
                name: "RndEvents");

            migrationBuilder.DropTable(
                name: "RndMethodResults");

            migrationBuilder.DropTable(
                name: "RndProductionDrafts");

            migrationBuilder.DropTable(
                name: "RndSignatures");

            migrationBuilder.DropTable(
                name: "RndStageEntries");

            migrationBuilder.DropTable(
                name: "RndTestResults");

            migrationBuilder.DropTable(
                name: "RndTrialFormulaLines");

            migrationBuilder.DropTable(
                name: "RndWeighingChecks");

            migrationBuilder.DropTable(
                name: "RndMethodRequirements");

            migrationBuilder.DropTable(
                name: "RndTestRequestTests");

            migrationBuilder.DropTable(
                name: "RndWeighings");

            migrationBuilder.DropTable(
                name: "RndTestRequests");

            migrationBuilder.DropTable(
                name: "RndMaterialLots");

            migrationBuilder.DropTable(
                name: "RndTrialStages");

            migrationBuilder.DropIndex(
                name: "IX_RndTrialBatches_BatchCode",
                table: "RndTrialBatches");

            migrationBuilder.DropIndex(
                name: "IX_RndTrialBatches_EndedById",
                table: "RndTrialBatches");

            migrationBuilder.DropIndex(
                name: "IX_RndTrialBatches_ProcedureId",
                table: "RndTrialBatches");

            migrationBuilder.DropIndex(
                name: "IX_RndTrialBatches_RecordReviewedById",
                table: "RndTrialBatches");

            migrationBuilder.DropIndex(
                name: "IX_RndTrialBatches_RndTechnologyTransferId",
                table: "RndTrialBatches");

            migrationBuilder.DropIndex(
                name: "IX_RndTrialBatches_StartedById",
                table: "RndTrialBatches");

            migrationBuilder.DropIndex(
                name: "IX_RndTechnologyTransfers_Code",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropIndex(
                name: "IX_RndTechnologyTransfers_ProcedureId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropIndex(
                name: "IX_RndStabilityStudies_Code",
                table: "RndStabilityStudies");

            migrationBuilder.DropIndex(
                name: "IX_RndStabilityPullPoints_DueDate",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropIndex(
                name: "IX_RndStabilityPullPoints_RndStabilityChamberId",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropIndex(
                name: "IX_RndStabilityPullPoints_RndStabilityStudyId_ConditionKey_Tim~",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropIndex(
                name: "IX_RndStabilityPullPoints_RndTestRequestId",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropIndex(
                name: "IX_RndProjects_Code",
                table: "RndProjects");

            migrationBuilder.DropIndex(
                name: "IX_RndProjects_RequestingDepartmentId",
                table: "RndProjects");

            migrationBuilder.DropIndex(
                name: "IX_RndFormulations_RndProjectId_Version",
                table: "RndFormulations");

            migrationBuilder.DropIndex(
                name: "IX_RndFormulations_SupersedesId",
                table: "RndFormulations");

            migrationBuilder.DropColumn(
                name: "AbortReason",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "ActualYield",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "Conclusion",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "DevelopmentUseOnly",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "DevelopmentUseReason",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "EndedAt",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "EndedById",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "FormulaVersion",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "HoldReason",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "ProcedureId",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "ProductDisposition",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "ProductDispositionNote",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "RecordReviewComment",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "RecordReviewedAt",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "RecordReviewedById",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "RndTechnologyTransferId",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "StartedAt",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "StartedById",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "ProcedureId",
                table: "RndTechnologyTransfers");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "RndStabilityStudies");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "RndStabilityStudies");

            migrationBuilder.DropColumn(
                name: "ConcludedShelfLifeMonths",
                table: "RndStabilityStudies");

            migrationBuilder.DropColumn(
                name: "Conclusion",
                table: "RndStabilityStudies");

            migrationBuilder.DropColumn(
                name: "ConditionKey",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropColumn(
                name: "MissedReason",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropColumn(
                name: "RndStabilityChamberId",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropColumn(
                name: "RndTestRequestId",
                table: "RndStabilityPullPoints");

            migrationBuilder.DropColumn(
                name: "BaselineAt",
                table: "RndProjects");

            migrationBuilder.DropColumn(
                name: "BaselineJson",
                table: "RndProjects");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "RndProjects");

            migrationBuilder.DropColumn(
                name: "RequestingDepartmentId",
                table: "RndProjects");

            migrationBuilder.DropColumn(
                name: "StatusBeforeHold",
                table: "RndProjects");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                table: "RndProjects");

            migrationBuilder.DropColumn(
                name: "ChangeReason",
                table: "RndFormulations");

            migrationBuilder.DropColumn(
                name: "LockedAt",
                table: "RndFormulations");

            migrationBuilder.DropColumn(
                name: "SupersedesId",
                table: "RndFormulations");

            migrationBuilder.DropColumn(
                name: "Function",
                table: "RndFormulationItems");

            migrationBuilder.DropColumn(
                name: "OveragePercent",
                table: "RndFormulationItems");

            migrationBuilder.DropColumn(
                name: "OverageReason",
                table: "RndFormulationItems");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "RndAnalyticalMethods");

            migrationBuilder.DropColumn(
                name: "Technique",
                table: "RndAnalyticalMethods");

            migrationBuilder.RenameColumn(
                name: "ProtocolId",
                table: "RndStabilityStudies",
                newName: "RndStabilityChamberId");

            migrationBuilder.RenameColumn(
                name: "ClosedById",
                table: "RndStabilityStudies",
                newName: "ProtocolFormId");

            migrationBuilder.RenameIndex(
                name: "IX_RndStabilityStudies_ProtocolId",
                table: "RndStabilityStudies",
                newName: "IX_RndStabilityStudies_RndStabilityChamberId");

            migrationBuilder.RenameIndex(
                name: "IX_RndStabilityStudies_ClosedById",
                table: "RndStabilityStudies",
                newName: "IX_RndStabilityStudies_ProtocolFormId");

            migrationBuilder.RenameColumn(
                name: "WindowDays",
                table: "RndStabilityPullPoints",
                newName: "Status");

            migrationBuilder.AddColumn<bool>(
                name: "Approved",
                table: "RndTechnologyTransfers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "BillOfMaterialId",
                table: "RndTechnologyTransfers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GapAnalysisFormId",
                table: "RndTechnologyTransfers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtocolApprovalComments",
                table: "RndTechnologyTransfers",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ProtocolApprovedAt",
                table: "RndTechnologyTransfers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProtocolApprovedById",
                table: "RndTechnologyTransfers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResultsSummary",
                table: "RndStabilityPullPoints",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RndTechnologyTransferApprovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovalId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    RndTechnologyTransferId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActivatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovalTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Comments = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Required = table.Column<bool>(type: "boolean", nullable: false),
                    StageStartTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RndTechnologyTransferApprovals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RndTechnologyTransferApprovals_Approvals_ApprovalId",
                        column: x => x.ApprovalId,
                        principalTable: "Approvals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RndTechnologyTransferApprovals_RndTechnologyTransfers_RndTe~",
                        column: x => x.RndTechnologyTransferId,
                        principalTable: "RndTechnologyTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RndTechnologyTransferApprovals_roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "roles",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTechnologyTransferApprovals_users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RndTechnologyTransferApprovals_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransfers_GapAnalysisFormId",
                table: "RndTechnologyTransfers",
                column: "GapAnalysisFormId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransfers_ProtocolApprovedById",
                table: "RndTechnologyTransfers",
                column: "ProtocolApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndStabilityPullPoints_RndStabilityStudyId",
                table: "RndStabilityPullPoints",
                column: "RndStabilityStudyId");

            migrationBuilder.CreateIndex(
                name: "IX_RndFormulations_RndProjectId",
                table: "RndFormulations",
                column: "RndProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransferApprovals_ApprovalId_RndTechnologyTran~",
                table: "RndTechnologyTransferApprovals",
                columns: new[] { "ApprovalId", "RndTechnologyTransferId", "Order", "UserId", "RoleId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransferApprovals_ApprovedById",
                table: "RndTechnologyTransferApprovals",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransferApprovals_RndTechnologyTransferId",
                table: "RndTechnologyTransferApprovals",
                column: "RndTechnologyTransferId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransferApprovals_RoleId",
                table: "RndTechnologyTransferApprovals",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_RndTechnologyTransferApprovals_UserId",
                table: "RndTechnologyTransferApprovals",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityPullPoints_RndStabilityStudies_RndStabilityStud~",
                table: "RndStabilityPullPoints",
                column: "RndStabilityStudyId",
                principalTable: "RndStabilityStudies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityStudies_Forms_ProtocolFormId",
                table: "RndStabilityStudies",
                column: "ProtocolFormId",
                principalTable: "Forms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityStudies_RndProjects_RndProjectId",
                table: "RndStabilityStudies",
                column: "RndProjectId",
                principalTable: "RndProjects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RndStabilityStudies_RndStabilityChambers_RndStabilityChambe~",
                table: "RndStabilityStudies",
                column: "RndStabilityChamberId",
                principalTable: "RndStabilityChambers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTechnologyTransfers_Forms_GapAnalysisFormId",
                table: "RndTechnologyTransfers",
                column: "GapAnalysisFormId",
                principalTable: "Forms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTechnologyTransfers_RndProjects_RndProjectId",
                table: "RndTechnologyTransfers",
                column: "RndProjectId",
                principalTable: "RndProjects",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTechnologyTransfers_users_ProtocolApprovedById",
                table: "RndTechnologyTransfers",
                column: "ProtocolApprovedById",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            foreach (var table in Replaced)
                migrationBuilder.Sql($"""
                    INSERT INTO "{table}" SELECT (jsonb_populate_record(NULL::"{table}", "Row")).* FROM "RndArchive" WHERE "TableName" = '{table}' ORDER BY "Id";
                    """);
            migrationBuilder.Sql("""
                UPDATE "Approvals" SET "DeletedAt" = NULL WHERE "ItemType" = 'RndTechnologyTransfer';
                DROP TABLE "RndArchive";
                """);
        }
    }
}
