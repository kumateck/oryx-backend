using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddEhsCompliance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsHistory_OneRecord",
                table: "EhsHistory");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsFiles_OneOwner",
                table: "EhsFiles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsActions_OneRecord",
                table: "EhsActions");

            migrationBuilder.AddColumn<int>(
                name: "RemindCheckDaysBefore",
                table: "EhsRules",
                type: "integer",
                nullable: false,
                defaultValue: 14);

            migrationBuilder.AddColumn<int>(
                name: "WarnLicenceDaysBefore",
                table: "EhsRules",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.AddColumn<Guid>(
                name: "LicenceId",
                table: "EhsHistory",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RegulationId",
                table: "EhsHistory",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AssessmentId",
                table: "EhsFiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LicenceTermId",
                table: "EhsFiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RegulationId",
                table: "EhsFiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LicenceId",
                table: "EhsActions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RegulationId",
                table: "EhsActions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EhsRegulations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReferenceKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    GoverningBodyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Requirements = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsRegulations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsRegulations_EhsListItems_GoverningBodyId",
                        column: x => x.GoverningBodyId,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsRegulations_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRegulations_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRegulations_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRegulations_users_ResponsibleId",
                        column: x => x.ResponsibleId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EhsAssessments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegulationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Result = table.Column<int>(type: "integer", nullable: false),
                    Comment = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    NextCheck = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsAssessments", x => x.Id);
                    table.CheckConstraint("CK_EhsAssessments_NextCheck", "\"NextCheck\" > \"Day\"");
                    table.ForeignKey(
                        name: "FK_EhsAssessments_EhsRegulations_RegulationId",
                        column: x => x.RegulationId,
                        principalTable: "EhsRegulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsAssessments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAssessments_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAssessments_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsLicences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RegulationId = table.Column<Guid>(type: "uuid", nullable: true),
                    IssuedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    RenewalAppliedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RenewalNote = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsLicences", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsLicences_EhsListItems_IssuedById",
                        column: x => x.IssuedById,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsLicences_EhsRegulations_RegulationId",
                        column: x => x.RegulationId,
                        principalTable: "EhsRegulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsLicences_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsLicences_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsLicences_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsLicences_users_ResponsibleId",
                        column: x => x.ResponsibleId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EhsRegulationSites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegulationId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsRegulationSites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsRegulationSites_EhsRegulations_RegulationId",
                        column: x => x.RegulationId,
                        principalTable: "EhsRegulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsRegulationSites_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsRegulationSites_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRegulationSites_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRegulationSites_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsRegulationTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RegulationId = table.Column<Guid>(type: "uuid", nullable: false),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsRegulationTypes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsRegulationTypes_EhsListItems_TypeId",
                        column: x => x.TypeId,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsRegulationTypes_EhsRegulations_RegulationId",
                        column: x => x.RegulationId,
                        principalTable: "EhsRegulations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsRegulationTypes_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRegulationTypes_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRegulationTypes_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsLicenceSites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LicenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsLicenceSites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsLicenceSites_EhsLicences_LicenceId",
                        column: x => x.LicenceId,
                        principalTable: "EhsLicences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsLicenceSites_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsLicenceSites_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsLicenceSites_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsLicenceSites_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsLicenceTerms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LicenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FirstDay = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastDay = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WithdrawnAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WithdrawnById = table.Column<Guid>(type: "uuid", nullable: true),
                    WithdrawReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsLicenceTerms", x => x.Id);
                    table.CheckConstraint("CK_EhsLicenceTerms_Days", "\"LastDay\" IS NULL OR \"LastDay\" >= \"FirstDay\"");
                    table.CheckConstraint("CK_EhsLicenceTerms_Withdrawn", "(\"WithdrawnAt\" IS NULL) = (\"WithdrawReason\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_EhsLicenceTerms_EhsLicences_LicenceId",
                        column: x => x.LicenceId,
                        principalTable: "EhsLicences",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsLicenceTerms_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsLicenceTerms_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsLicenceTerms_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsLicenceTerms_users_WithdrawnById",
                        column: x => x.WithdrawnById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsRules_ComplianceDays",
                table: "EhsRules",
                sql: "\"WarnLicenceDaysBefore\" BETWEEN 0 AND 365 AND \"RemindCheckDaysBefore\" BETWEEN 0 AND 365");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHistory_LicenceId",
                table: "EhsHistory",
                column: "LicenceId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHistory_RegulationId",
                table: "EhsHistory",
                column: "RegulationId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsHistory_OneRecord",
                table: "EhsHistory",
                sql: "num_nonnulls(\"ReportId\", \"InspectionId\", \"ChecklistId\", \"RegulationId\", \"LicenceId\") = 1");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_AssessmentId",
                table: "EhsFiles",
                column: "AssessmentId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_LicenceTermId",
                table: "EhsFiles",
                column: "LicenceTermId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_RegulationId",
                table: "EhsFiles",
                column: "RegulationId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsFiles_OneOwner",
                table: "EhsFiles",
                sql: "num_nonnulls(\"ReportId\", \"InspectionId\", \"FindingId\", \"ActionId\", \"RegulationId\", \"AssessmentId\", \"LicenceTermId\") = 1");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_LicenceId",
                table: "EhsActions",
                column: "LicenceId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_RegulationId",
                table: "EhsActions",
                column: "RegulationId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsActions_OneRecord",
                table: "EhsActions",
                sql: "num_nonnulls(\"ReportId\", \"InspectionId\", \"RegulationId\", \"LicenceId\") = 1");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAssessments_CreatedById",
                table: "EhsAssessments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAssessments_LastDeletedById",
                table: "EhsAssessments",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAssessments_LastUpdatedById",
                table: "EhsAssessments",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAssessments_RegulationId_Day",
                table: "EhsAssessments",
                columns: new[] { "RegulationId", "Day" });

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicences_CreatedById",
                table: "EhsLicences",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicences_IssuedById",
                table: "EhsLicences",
                column: "IssuedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicences_LastDeletedById",
                table: "EhsLicences",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicences_LastUpdatedById",
                table: "EhsLicences",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicences_RegulationId",
                table: "EhsLicences",
                column: "RegulationId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicences_ResponsibleId",
                table: "EhsLicences",
                column: "ResponsibleId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceSites_CreatedById",
                table: "EhsLicenceSites",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceSites_LastDeletedById",
                table: "EhsLicenceSites",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceSites_LastUpdatedById",
                table: "EhsLicenceSites",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceSites_LicenceId_SiteId",
                table: "EhsLicenceSites",
                columns: new[] { "LicenceId", "SiteId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceSites_SiteId",
                table: "EhsLicenceSites",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceTerms_CreatedById",
                table: "EhsLicenceTerms",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceTerms_LastDeletedById",
                table: "EhsLicenceTerms",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceTerms_LastUpdatedById",
                table: "EhsLicenceTerms",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceTerms_LicenceId_FirstDay",
                table: "EhsLicenceTerms",
                columns: new[] { "LicenceId", "FirstDay" });

            migrationBuilder.CreateIndex(
                name: "IX_EhsLicenceTerms_WithdrawnById",
                table: "EhsLicenceTerms",
                column: "WithdrawnById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulations_CreatedById",
                table: "EhsRegulations",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulations_GoverningBodyId",
                table: "EhsRegulations",
                column: "GoverningBodyId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulations_LastDeletedById",
                table: "EhsRegulations",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulations_LastUpdatedById",
                table: "EhsRegulations",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulations_ReferenceKey",
                table: "EhsRegulations",
                column: "ReferenceKey",
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulations_ResponsibleId",
                table: "EhsRegulations",
                column: "ResponsibleId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationSites_CreatedById",
                table: "EhsRegulationSites",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationSites_LastDeletedById",
                table: "EhsRegulationSites",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationSites_LastUpdatedById",
                table: "EhsRegulationSites",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationSites_RegulationId_SiteId",
                table: "EhsRegulationSites",
                columns: new[] { "RegulationId", "SiteId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationSites_SiteId",
                table: "EhsRegulationSites",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationTypes_CreatedById",
                table: "EhsRegulationTypes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationTypes_LastDeletedById",
                table: "EhsRegulationTypes",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationTypes_LastUpdatedById",
                table: "EhsRegulationTypes",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationTypes_RegulationId_TypeId",
                table: "EhsRegulationTypes",
                columns: new[] { "RegulationId", "TypeId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRegulationTypes_TypeId",
                table: "EhsRegulationTypes",
                column: "TypeId");

            migrationBuilder.AddForeignKey(
                name: "FK_EhsActions_EhsLicences_LicenceId",
                table: "EhsActions",
                column: "LicenceId",
                principalTable: "EhsLicences",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EhsActions_EhsRegulations_RegulationId",
                table: "EhsActions",
                column: "RegulationId",
                principalTable: "EhsRegulations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EhsFiles_EhsAssessments_AssessmentId",
                table: "EhsFiles",
                column: "AssessmentId",
                principalTable: "EhsAssessments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EhsFiles_EhsLicenceTerms_LicenceTermId",
                table: "EhsFiles",
                column: "LicenceTermId",
                principalTable: "EhsLicenceTerms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EhsFiles_EhsRegulations_RegulationId",
                table: "EhsFiles",
                column: "RegulationId",
                principalTable: "EhsRegulations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EhsHistory_EhsLicences_LicenceId",
                table: "EhsHistory",
                column: "LicenceId",
                principalTable: "EhsLicences",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EhsHistory_EhsRegulations_RegulationId",
                table: "EhsHistory",
                column: "RegulationId",
                principalTable: "EhsRegulations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Usual types to start with. Governing bodies depend on the country, so that list starts empty.
            migrationBuilder.Sql("""
                INSERT INTO "EhsListItems" ("Id", "Kind", "Name", "NameKey", "Order", "Active", "CreatedAt")
                SELECT gen_random_uuid(), 7, start.name, upper(start.name), start.place, true, now()
                FROM (VALUES (1, 'Health and safety'), (2, 'Environment'), (3, 'Fire safety'), (4, 'Chemicals and waste'), (5, 'Building and equipment')) AS start (place, name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Their actions, files and history would be left without a record.
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM "EhsRegulations") OR EXISTS (SELECT 1 FROM "EhsLicences") THEN RAISE EXCEPTION 'EHS regulations or licences exist, so this migration cannot be undone.'; END IF; END $$;""");
            migrationBuilder.Sql("""DELETE FROM "EhsListItems" WHERE "Kind" IN (7, 8);""");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsActions_EhsLicences_LicenceId",
                table: "EhsActions");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsActions_EhsRegulations_RegulationId",
                table: "EhsActions");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsFiles_EhsAssessments_AssessmentId",
                table: "EhsFiles");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsFiles_EhsLicenceTerms_LicenceTermId",
                table: "EhsFiles");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsFiles_EhsRegulations_RegulationId",
                table: "EhsFiles");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsHistory_EhsLicences_LicenceId",
                table: "EhsHistory");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsHistory_EhsRegulations_RegulationId",
                table: "EhsHistory");

            migrationBuilder.DropTable(
                name: "EhsAssessments");

            migrationBuilder.DropTable(
                name: "EhsLicenceSites");

            migrationBuilder.DropTable(
                name: "EhsLicenceTerms");

            migrationBuilder.DropTable(
                name: "EhsRegulationSites");

            migrationBuilder.DropTable(
                name: "EhsRegulationTypes");

            migrationBuilder.DropTable(
                name: "EhsLicences");

            migrationBuilder.DropTable(
                name: "EhsRegulations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsRules_ComplianceDays",
                table: "EhsRules");

            migrationBuilder.DropIndex(
                name: "IX_EhsHistory_LicenceId",
                table: "EhsHistory");

            migrationBuilder.DropIndex(
                name: "IX_EhsHistory_RegulationId",
                table: "EhsHistory");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsHistory_OneRecord",
                table: "EhsHistory");

            migrationBuilder.DropIndex(
                name: "IX_EhsFiles_AssessmentId",
                table: "EhsFiles");

            migrationBuilder.DropIndex(
                name: "IX_EhsFiles_LicenceTermId",
                table: "EhsFiles");

            migrationBuilder.DropIndex(
                name: "IX_EhsFiles_RegulationId",
                table: "EhsFiles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsFiles_OneOwner",
                table: "EhsFiles");

            migrationBuilder.DropIndex(
                name: "IX_EhsActions_LicenceId",
                table: "EhsActions");

            migrationBuilder.DropIndex(
                name: "IX_EhsActions_RegulationId",
                table: "EhsActions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsActions_OneRecord",
                table: "EhsActions");

            migrationBuilder.DropColumn(
                name: "RemindCheckDaysBefore",
                table: "EhsRules");

            migrationBuilder.DropColumn(
                name: "WarnLicenceDaysBefore",
                table: "EhsRules");

            migrationBuilder.DropColumn(
                name: "LicenceId",
                table: "EhsHistory");

            migrationBuilder.DropColumn(
                name: "RegulationId",
                table: "EhsHistory");

            migrationBuilder.DropColumn(
                name: "AssessmentId",
                table: "EhsFiles");

            migrationBuilder.DropColumn(
                name: "LicenceTermId",
                table: "EhsFiles");

            migrationBuilder.DropColumn(
                name: "RegulationId",
                table: "EhsFiles");

            migrationBuilder.DropColumn(
                name: "LicenceId",
                table: "EhsActions");

            migrationBuilder.DropColumn(
                name: "RegulationId",
                table: "EhsActions");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsHistory_OneRecord",
                table: "EhsHistory",
                sql: "num_nonnulls(\"ReportId\", \"InspectionId\", \"ChecklistId\") = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsFiles_OneOwner",
                table: "EhsFiles",
                sql: "num_nonnulls(\"ReportId\", \"InspectionId\", \"FindingId\", \"ActionId\") = 1");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsActions_OneRecord",
                table: "EhsActions",
                sql: "(\"ReportId\" IS NULL) <> (\"InspectionId\" IS NULL)");
        }
    }
}
