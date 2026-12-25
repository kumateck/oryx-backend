using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddEhs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EhsInspections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ChecklistName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    InspectorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DueDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosureRequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosureRequestedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_EhsInspections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsInspections_users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsInspections_users_ClosureRequestedById",
                        column: x => x.ClosureRequestedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsInspections_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsInspections_users_InspectorId",
                        column: x => x.InspectorId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsInspections_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsInspections_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsListItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    NameKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsListItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsListItems_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsListItems_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsListItems_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionsAreChecked = table.Column<bool>(type: "boolean", nullable: false),
                    RootCauseNeeded = table.Column<bool>(type: "boolean", nullable: false),
                    RemindDaysBefore = table.Column<int>(type: "integer", nullable: false),
                    RepeatOverdueDays = table.Column<int>(type: "integer", nullable: false),
                    TellManagerWhenOverdue = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("PK_EhsRules", x => x.Id);
                    table.CheckConstraint("CK_EhsRules_Days", "\"RemindDaysBefore\" BETWEEN 0 AND 60 AND \"RepeatOverdueDays\" BETWEEN 1 AND 60");
                    table.CheckConstraint("CK_EhsRules_OnlyOne", "\"Id\" = '6b1f0f0e-5a5c-4a0c-9d3f-0e4c5e485301'");
                    table.ForeignKey(
                        name: "FK_EhsRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRules_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsRules_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsInspectionQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InspectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Section = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Options = table.Column<List<string>>(type: "text[]", nullable: true),
                    Required = table.Column<bool>(type: "boolean", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Answer = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AnsweredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnsweredById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsInspectionQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsInspectionQuestions_EhsInspections_InspectionId",
                        column: x => x.InspectionId,
                        principalTable: "EhsInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsInspectionQuestions_users_AnsweredById",
                        column: x => x.AnsweredById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsInspectionQuestions_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsInspectionQuestions_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsInspectionQuestions_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsInspectionSites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InspectionId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_EhsInspectionSites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsInspectionSites_EhsInspections_InspectionId",
                        column: x => x.InspectionId,
                        principalTable: "EhsInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsInspectionSites_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsInspectionSites_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsInspectionSites_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsInspectionSites_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Details = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    HappenedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExactPlace = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReportedById = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportedForId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReportedForName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SomebodyHurt = table.Column<bool>(type: "boolean", nullable: false),
                    StillDangerous = table.Column<bool>(type: "boolean", nullable: false),
                    SeverityId = table.Column<Guid>(type: "uuid", nullable: true),
                    WorkRelated = table.Column<int>(type: "integer", nullable: false),
                    RootCause = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ClosureRequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosureRequestedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_EhsReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsReports_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReports_EhsListItems_SeverityId",
                        column: x => x.SeverityId,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReports_Employees_ReportedForId",
                        column: x => x.ReportedForId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReports_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReports_users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReports_users_ClosureRequestedById",
                        column: x => x.ClosureRequestedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReports_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsReports_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsReports_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsReports_users_ReportedById",
                        column: x => x.ReportedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EhsFindings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: true),
                    InspectionId = table.Column<Guid>(type: "uuid", nullable: true),
                    QuestionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cause = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Effect = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Criteria = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Recommendation = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsFindings", x => x.Id);
                    table.CheckConstraint("CK_EhsFindings_OneRecord", "(\"ReportId\" IS NULL) <> (\"InspectionId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_EhsFindings_EhsInspectionQuestions_QuestionId",
                        column: x => x.QuestionId,
                        principalTable: "EhsInspectionQuestions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFindings_EhsInspections_InspectionId",
                        column: x => x.InspectionId,
                        principalTable: "EhsInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFindings_EhsListItems_TypeId",
                        column: x => x.TypeId,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFindings_EhsReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "EhsReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFindings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsFindings_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsFindings_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: true),
                    InspectionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartId = table.Column<Guid>(type: "uuid", nullable: true),
                    Change = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    OldValue = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    NewValue = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Private = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsHistory", x => x.Id);
                    table.CheckConstraint("CK_EhsHistory_OneRecord", "(\"ReportId\" IS NULL) <> (\"InspectionId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_EhsHistory_EhsInspections_InspectionId",
                        column: x => x.InspectionId,
                        principalTable: "EhsInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsHistory_EhsReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "EhsReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsHistory_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsHistory_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsHistory_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsPeople",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Company = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Role = table.Column<int>(type: "integer", nullable: false),
                    Fatal = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsPeople", x => x.Id);
                    table.CheckConstraint("CK_EhsPeople_Named", "\"EmployeeId\" IS NOT NULL OR \"Name\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_EhsPeople_EhsReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "EhsReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsPeople_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsPeople_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsPeople_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsPeople_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsReportTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_EhsReportTypes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsReportTypes_EhsListItems_TypeId",
                        column: x => x.TypeId,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReportTypes_EhsReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "EhsReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReportTypes_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsReportTypes_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsReportTypes_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: true),
                    InspectionId = table.Column<Guid>(type: "uuid", nullable: true),
                    FindingId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ResponsibleId = table.Column<Guid>(type: "uuid", nullable: false),
                    DueDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DoneAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_EhsActions", x => x.Id);
                    table.CheckConstraint("CK_EhsActions_OneRecord", "(\"ReportId\" IS NULL) <> (\"InspectionId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_EhsActions_EhsFindings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "EhsFindings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsActions_EhsInspections_InspectionId",
                        column: x => x.InspectionId,
                        principalTable: "EhsInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsActions_EhsReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "EhsReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsActions_users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsActions_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsActions_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsActions_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsActions_users_ResponsibleId",
                        column: x => x.ResponsibleId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EhsFindingItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FindingId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsFindingItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsFindingItems_EhsFindings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "EhsFindings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFindingItems_EhsListItems_ItemId",
                        column: x => x.ItemId,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFindingItems_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsFindingItems_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsFindingItems_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsFindingSites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FindingId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_EhsFindingSites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsFindingSites_EhsFindings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "EhsFindings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFindingSites_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFindingSites_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsFindingSites_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsFindingSites_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsPersonInjuries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    InjuryTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsPersonInjuries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsPersonInjuries_EhsListItems_InjuryTypeId",
                        column: x => x.InjuryTypeId,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsPersonInjuries_EhsPeople_PersonId",
                        column: x => x.PersonId,
                        principalTable: "EhsPeople",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsPersonInjuries_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsPersonInjuries_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsPersonInjuries_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsComments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsComments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsComments_EhsActions_ActionId",
                        column: x => x.ActionId,
                        principalTable: "EhsActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsComments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsComments_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsComments_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: true),
                    InspectionId = table.Column<Guid>(type: "uuid", nullable: true),
                    FindingId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CommentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    ShowsInjury = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsFiles", x => x.Id);
                    table.CheckConstraint("CK_EhsFiles_OneOwner", "num_nonnulls(\"ReportId\", \"InspectionId\", \"FindingId\", \"ActionId\") = 1");
                    table.ForeignKey(
                        name: "FK_EhsFiles_EhsActions_ActionId",
                        column: x => x.ActionId,
                        principalTable: "EhsActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFiles_EhsComments_CommentId",
                        column: x => x.CommentId,
                        principalTable: "EhsComments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFiles_EhsFindings_FindingId",
                        column: x => x.FindingId,
                        principalTable: "EhsFindings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFiles_EhsInspections_InspectionId",
                        column: x => x.InspectionId,
                        principalTable: "EhsInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFiles_EhsReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "EhsReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsFiles_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsFiles_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsFiles_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_ClosedById",
                table: "EhsActions",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_CreatedById",
                table: "EhsActions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_FindingId",
                table: "EhsActions",
                column: "FindingId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_InspectionId",
                table: "EhsActions",
                column: "InspectionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_LastDeletedById",
                table: "EhsActions",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_LastUpdatedById",
                table: "EhsActions",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_Number",
                table: "EhsActions",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_ReportId",
                table: "EhsActions",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsActions_ResponsibleId_Status_DueDate",
                table: "EhsActions",
                columns: new[] { "ResponsibleId", "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EhsComments_ActionId",
                table: "EhsComments",
                column: "ActionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsComments_CreatedById",
                table: "EhsComments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsComments_LastDeletedById",
                table: "EhsComments",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsComments_LastUpdatedById",
                table: "EhsComments",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_ActionId",
                table: "EhsFiles",
                column: "ActionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_CommentId",
                table: "EhsFiles",
                column: "CommentId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_CreatedById",
                table: "EhsFiles",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_FindingId",
                table: "EhsFiles",
                column: "FindingId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_InspectionId",
                table: "EhsFiles",
                column: "InspectionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_LastDeletedById",
                table: "EhsFiles",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_LastUpdatedById",
                table: "EhsFiles",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_ReportId",
                table: "EhsFiles",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingItems_CreatedById",
                table: "EhsFindingItems",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingItems_FindingId_ItemId",
                table: "EhsFindingItems",
                columns: new[] { "FindingId", "ItemId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingItems_ItemId",
                table: "EhsFindingItems",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingItems_LastDeletedById",
                table: "EhsFindingItems",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingItems_LastUpdatedById",
                table: "EhsFindingItems",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindings_CreatedById",
                table: "EhsFindings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindings_InspectionId",
                table: "EhsFindings",
                column: "InspectionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindings_LastDeletedById",
                table: "EhsFindings",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindings_LastUpdatedById",
                table: "EhsFindings",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindings_QuestionId",
                table: "EhsFindings",
                column: "QuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindings_ReportId",
                table: "EhsFindings",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindings_TypeId",
                table: "EhsFindings",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingSites_CreatedById",
                table: "EhsFindingSites",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingSites_FindingId_SiteId",
                table: "EhsFindingSites",
                columns: new[] { "FindingId", "SiteId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingSites_LastDeletedById",
                table: "EhsFindingSites",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingSites_LastUpdatedById",
                table: "EhsFindingSites",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFindingSites_SiteId",
                table: "EhsFindingSites",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHistory_CreatedById",
                table: "EhsHistory",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHistory_InspectionId",
                table: "EhsHistory",
                column: "InspectionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHistory_LastDeletedById",
                table: "EhsHistory",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHistory_LastUpdatedById",
                table: "EhsHistory",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHistory_ReportId",
                table: "EhsHistory",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionQuestions_AnsweredById",
                table: "EhsInspectionQuestions",
                column: "AnsweredById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionQuestions_CreatedById",
                table: "EhsInspectionQuestions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionQuestions_InspectionId_Order",
                table: "EhsInspectionQuestions",
                columns: new[] { "InspectionId", "Order" });

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionQuestions_LastDeletedById",
                table: "EhsInspectionQuestions",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionQuestions_LastUpdatedById",
                table: "EhsInspectionQuestions",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_ClosedById",
                table: "EhsInspections",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_ClosureRequestedById",
                table: "EhsInspections",
                column: "ClosureRequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_CreatedById",
                table: "EhsInspections",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_InspectorId",
                table: "EhsInspections",
                column: "InspectorId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_LastDeletedById",
                table: "EhsInspections",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_LastUpdatedById",
                table: "EhsInspections",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_Number",
                table: "EhsInspections",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_Status_DueDate",
                table: "EhsInspections",
                columns: new[] { "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionSites_CreatedById",
                table: "EhsInspectionSites",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionSites_InspectionId_SiteId",
                table: "EhsInspectionSites",
                columns: new[] { "InspectionId", "SiteId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionSites_LastDeletedById",
                table: "EhsInspectionSites",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionSites_LastUpdatedById",
                table: "EhsInspectionSites",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspectionSites_SiteId",
                table: "EhsInspectionSites",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsListItems_CreatedById",
                table: "EhsListItems",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsListItems_Kind_NameKey",
                table: "EhsListItems",
                columns: new[] { "Kind", "NameKey" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsListItems_LastDeletedById",
                table: "EhsListItems",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsListItems_LastUpdatedById",
                table: "EhsListItems",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPeople_CreatedById",
                table: "EhsPeople",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPeople_EmployeeId",
                table: "EhsPeople",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPeople_LastDeletedById",
                table: "EhsPeople",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPeople_LastUpdatedById",
                table: "EhsPeople",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPeople_ReportId",
                table: "EhsPeople",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPersonInjuries_CreatedById",
                table: "EhsPersonInjuries",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPersonInjuries_InjuryTypeId",
                table: "EhsPersonInjuries",
                column: "InjuryTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPersonInjuries_LastDeletedById",
                table: "EhsPersonInjuries",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPersonInjuries_LastUpdatedById",
                table: "EhsPersonInjuries",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsPersonInjuries_PersonId_InjuryTypeId",
                table: "EhsPersonInjuries",
                columns: new[] { "PersonId", "InjuryTypeId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_ClosedById",
                table: "EhsReports",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_ClosureRequestedById",
                table: "EhsReports",
                column: "ClosureRequestedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_CreatedById",
                table: "EhsReports",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_DepartmentId",
                table: "EhsReports",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_Kind_Status_HappenedAt",
                table: "EhsReports",
                columns: new[] { "Kind", "Status", "HappenedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_LastDeletedById",
                table: "EhsReports",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_LastUpdatedById",
                table: "EhsReports",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_Number",
                table: "EhsReports",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_ReportedById",
                table: "EhsReports",
                column: "ReportedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_ReportedForId",
                table: "EhsReports",
                column: "ReportedForId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_SeverityId",
                table: "EhsReports",
                column: "SeverityId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReports_SiteId",
                table: "EhsReports",
                column: "SiteId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportTypes_CreatedById",
                table: "EhsReportTypes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportTypes_LastDeletedById",
                table: "EhsReportTypes",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportTypes_LastUpdatedById",
                table: "EhsReportTypes",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportTypes_ReportId_TypeId",
                table: "EhsReportTypes",
                columns: new[] { "ReportId", "TypeId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportTypes_TypeId",
                table: "EhsReportTypes",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRules_CreatedById",
                table: "EhsRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRules_LastDeletedById",
                table: "EhsRules",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsRules_LastUpdatedById",
                table: "EhsRules",
                column: "LastUpdatedById");

            // Usual starting values; the company changes them on the EHS set-up page.
            migrationBuilder.Sql("""
                INSERT INTO "EhsListItems" ("Id", "Kind", "Name", "NameKey", "Order", "Active", "CreatedAt")
                SELECT gen_random_uuid(), start.kind, start.name, upper(start.name), start.place, true, now()
                FROM (VALUES
                    (0, 1, 'Slip, trip or fall'),
                    (0, 2, 'Struck by an object'),
                    (0, 3, 'Cut or graze'),
                    (0, 4, 'Burn'),
                    (0, 5, 'Chemical contact'),
                    (0, 6, 'Electric shock'),
                    (0, 7, 'Vehicle or forklift'),
                    (0, 8, 'Fire'),
                    (0, 9, 'Spill'),
                    (0, 10, 'Near miss'),
                    (0, 11, 'Property damage'),
                    (1, 1, 'Unsafe act'),
                    (1, 2, 'Unsafe condition'),
                    (1, 3, 'Housekeeping'),
                    (1, 4, 'Protective equipment not worn'),
                    (1, 5, 'Good practice'),
                    (2, 1, 'Minor'),
                    (2, 2, 'Moderate'),
                    (2, 3, 'Serious'),
                    (2, 4, 'Critical'),
                    (3, 1, 'Cut or wound'),
                    (3, 2, 'Bruise'),
                    (3, 3, 'Sprain or strain'),
                    (3, 4, 'Fracture'),
                    (3, 5, 'Burn'),
                    (3, 6, 'Eye injury'),
                    (3, 7, 'Poisoning or irritation'),
                    (3, 8, 'Electric shock'),
                    (3, 9, 'Loss of a body part'),
                    (3, 10, 'Other'),
                    (4, 1, 'Non-conformity'),
                    (4, 2, 'Unsafe condition'),
                    (4, 3, 'Improvement'),
                    (5, 1, 'Person'),
                    (5, 2, 'Equipment'),
                    (5, 3, 'Method'),
                    (5, 4, 'Material'),
                    (5, 5, 'Workplace'),
                    (5, 6, 'Supervision or training'),
                    (6, 1, 'Injury or illness'),
                    (6, 2, 'Damage to property'),
                    (6, 3, 'Harm to the environment'),
                    (6, 4, 'Production stopped'),
                    (6, 5, 'Rule or law broken')
                ) AS start (kind, place, name);

                INSERT INTO "EhsRules" ("Id", "ActionsAreChecked", "RootCauseNeeded", "RemindDaysBefore", "RepeatOverdueDays", "TellManagerWhenOverdue", "Version", "CreatedAt")
                VALUES ('6b1f0f0e-5a5c-4a0c-9d3f-0e4c5e485301', true, true, 3, 7, true, 0, now());
                """);

            // Everybody may report and see their own EHS work. All other EHS keys go to nobody until an administrator gives them.
            migrationBuilder.Sql("""
                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT role."Id", 'permission', wanted.key
                FROM "roles" role
                CROSS JOIN unnest(ARRAY['CanReportIncident', 'CanReportObservation', 'CanViewOwnEhsWork', 'CanAddEhsFile', 'CanViewEhsFile', 'CanRemoveEhsFile']) AS wanted (key)
                WHERE role."DeletedAt" IS NULL AND NOT EXISTS (
                    SELECT 1 FROM "roleclaims" existing
                    WHERE existing."RoleId" = role."Id" AND existing."ClaimType" = 'permission' AND existing."ClaimValue" = wanted.key);

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT gen_random_uuid(), claim."ClaimValue", claim."Id", 'Access'
                FROM "roleclaims" claim
                JOIN "roles" role ON role."Id" = claim."RoleId" AND role."DeletedAt" IS NULL
                WHERE claim."ClaimType" = 'permission' AND claim."ClaimValue" IN ('CanReportIncident', 'CanReportObservation', 'CanViewOwnEhsWork', 'CanAddEhsFile', 'CanViewEhsFile', 'CanRemoveEhsFile')
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = claim."Id" AND existing."Key" = claim."ClaimValue" AND existing."Type" = 'Access');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "PermissionTypes" WHERE "Key" IN ('CanReportIncident', 'CanReportObservation', 'CanViewOwnEhsWork', 'CanAddEhsFile', 'CanViewEhsFile', 'CanRemoveEhsFile');
                DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" IN ('CanReportIncident', 'CanReportObservation', 'CanViewOwnEhsWork', 'CanAddEhsFile', 'CanViewEhsFile', 'CanRemoveEhsFile');
                """);

            migrationBuilder.DropTable(
                name: "EhsFiles");

            migrationBuilder.DropTable(
                name: "EhsFindingItems");

            migrationBuilder.DropTable(
                name: "EhsFindingSites");

            migrationBuilder.DropTable(
                name: "EhsHistory");

            migrationBuilder.DropTable(
                name: "EhsInspectionSites");

            migrationBuilder.DropTable(
                name: "EhsPersonInjuries");

            migrationBuilder.DropTable(
                name: "EhsReportTypes");

            migrationBuilder.DropTable(
                name: "EhsRules");

            migrationBuilder.DropTable(
                name: "EhsComments");

            migrationBuilder.DropTable(
                name: "EhsPeople");

            migrationBuilder.DropTable(
                name: "EhsActions");

            migrationBuilder.DropTable(
                name: "EhsFindings");

            migrationBuilder.DropTable(
                name: "EhsInspectionQuestions");

            migrationBuilder.DropTable(
                name: "EhsReports");

            migrationBuilder.DropTable(
                name: "EhsInspections");

            migrationBuilder.DropTable(
                name: "EhsListItems");
        }
    }
}
