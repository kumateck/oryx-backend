using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddProductionStaffingLink : Migration
    {
        /// <summary>
        /// People who may change employee records keep training. Whoever sets the roster rules sets staffing needs and the
        /// batch-step check, and decides exceptions until the company names someone else. People who sign steps write and
        /// receive handovers.
        /// </summary>
        public static readonly (string Existing, string Granted)[] Grants =
        [
            ("CanViewActiveEmployee", "CanViewSkills"), ("CanViewActiveEmployee", "CanViewTrainingRecords"),
            ("CanUpdateEmployeeInfo", "CanCreateSkill"), ("CanUpdateEmployeeInfo", "CanEditSkill"), ("CanUpdateEmployeeInfo", "CanDeleteSkill"),
            ("CanUpdateEmployeeInfo", "CanCreateTrainingRecord"), ("CanUpdateEmployeeInfo", "CanWithdrawTrainingRecord"),
            ("CanViewShiftSchedule", "CanViewStaffingNeeds"), ("CanManageShiftRosterRules", "CanCreateStaffingNeed"),
            ("CanManageShiftRosterRules", "CanEditStaffingNeed"), ("CanManageShiftRosterRules", "CanDeleteStaffingNeed"),
            ("CanViewShiftRosterRules", "CanViewStepSigningRules"), ("CanManageShiftRosterRules", "CanManageStepSigningRules"),
            ("CanManageShiftRosterRules", "CanViewStepExceptions"), ("CanManageShiftRosterRules", "CanApproveStepException"),
            ("CanUpdateProductionStep", "CanViewShiftHandovers"), ("CanUpdateProductionStep", "CanWriteShiftHandover"),
            ("CanUpdateProductionStep", "CanReceiveShiftHandover")
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "StopShortRosters",
                table: "ShiftRosterRules",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ShiftHandovers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftCategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    OutgoingShiftTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    IncomingShiftTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkDone = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Problems = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Equipment = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Safety = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    HandedOverById = table.Column<Guid>(type: "uuid", nullable: true),
                    HandedOverAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReceivedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReceivedComment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftHandovers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_ShiftCategories_ShiftCategoryId",
                        column: x => x.ShiftCategoryId,
                        principalTable: "ShiftCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_ShiftTypes_IncomingShiftTypeId",
                        column: x => x.IncomingShiftTypeId,
                        principalTable: "ShiftTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_ShiftTypes_OutgoingShiftTypeId",
                        column: x => x.OutgoingShiftTypeId,
                        principalTable: "ShiftTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_users_HandedOverById",
                        column: x => x.HandedOverById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftHandovers_users_ReceivedById",
                        column: x => x.ReceivedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Skills",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ValidMonths = table.Column<int>(type: "integer", nullable: true),
                    IsSupervisory = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Skills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Skills_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Skills_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Skills_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StaffingNeeds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftCategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                    MinimumPeople = table.Column<int>(type: "integer", nullable: false),
                    MinimumSupervisors = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffingNeeds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffingNeeds_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StaffingNeeds_ShiftCategories_ShiftCategoryId",
                        column: x => x.ShiftCategoryId,
                        principalTable: "ShiftCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffingNeeds_ShiftTypes_ShiftTypeId",
                        column: x => x.ShiftTypeId,
                        principalTable: "ShiftTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffingNeeds_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffingNeeds_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffingNeeds_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StepExceptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionActivityStepId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    OffShift = table.Column<bool>(type: "boolean", nullable: false),
                    Untrained = table.Column<bool>(type: "boolean", nullable: false),
                    Problems = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Comment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StepExceptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StepExceptions_ProductionActivitySteps_ProductionActivitySt~",
                        column: x => x.ProductionActivityStepId,
                        principalTable: "ProductionActivitySteps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StepExceptions_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StepExceptions_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StepExceptions_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StepExceptions_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StepExceptions_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StepSigningRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<int>(type: "integer", nullable: false),
                    StopFrom = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CheckShift = table.Column<bool>(type: "boolean", nullable: false),
                    CheckTraining = table.Column<bool>(type: "boolean", nullable: false),
                    GraceMinutes = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StepSigningRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StepSigningRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StepSigningRules_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StepSigningRules_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ShiftHandoverBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftHandoverId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionActivityId = table.Column<Guid>(type: "uuid", nullable: false),
                    StepName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftHandoverBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftHandoverBatches_ProductionActivities_ProductionActivit~",
                        column: x => x.ProductionActivityId,
                        principalTable: "ProductionActivities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftHandoverBatches_ShiftHandovers_ShiftHandoverId",
                        column: x => x.ShiftHandoverId,
                        principalTable: "ShiftHandovers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SkillOperation",
                columns: table => new
                {
                    SkillId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SkillOperation", x => new { x.SkillId, x.OperationId });
                    table.ForeignKey(
                        name: "FK_SkillOperation_Operations_OperationId",
                        column: x => x.OperationId,
                        principalTable: "Operations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SkillOperation_Skills_SkillId",
                        column: x => x.SkillId,
                        principalTable: "Skills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrainingRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    SkillId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompletedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Trainer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    WithdrawnAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WithdrawnById = table.Column<Guid>(type: "uuid", nullable: true),
                    WithdrawnReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrainingRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrainingRecords_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TrainingRecords_Skills_SkillId",
                        column: x => x.SkillId,
                        principalTable: "Skills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TrainingRecords_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TrainingRecords_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TrainingRecords_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StaffingNeedSkill",
                columns: table => new
                {
                    StaffingNeedId = table.Column<Guid>(type: "uuid", nullable: false),
                    SkillId = table.Column<Guid>(type: "uuid", nullable: false),
                    MinimumPeople = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffingNeedSkill", x => new { x.StaffingNeedId, x.SkillId });
                    table.ForeignKey(
                        name: "FK_StaffingNeedSkill_Skills_SkillId",
                        column: x => x.SkillId,
                        principalTable: "Skills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffingNeedSkill_StaffingNeeds_StaffingNeedId",
                        column: x => x.StaffingNeedId,
                        principalTable: "StaffingNeeds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandoverBatches_ProductionActivityId",
                table: "ShiftHandoverBatches",
                column: "ProductionActivityId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandoverBatches_ShiftHandoverId",
                table: "ShiftHandoverBatches",
                column: "ShiftHandoverId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_CreatedById",
                table: "ShiftHandovers",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_DepartmentId_ShiftCategoryId_Date_OutgoingSh~",
                table: "ShiftHandovers",
                columns: new[] { "DepartmentId", "ShiftCategoryId", "Date", "OutgoingShiftTypeId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_HandedOverById",
                table: "ShiftHandovers",
                column: "HandedOverById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_IncomingShiftTypeId",
                table: "ShiftHandovers",
                column: "IncomingShiftTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_LastDeletedById",
                table: "ShiftHandovers",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_LastUpdatedById",
                table: "ShiftHandovers",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_OutgoingShiftTypeId",
                table: "ShiftHandovers",
                column: "OutgoingShiftTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_ReceivedById",
                table: "ShiftHandovers",
                column: "ReceivedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftHandovers_ShiftCategoryId",
                table: "ShiftHandovers",
                column: "ShiftCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_SkillOperation_OperationId",
                table: "SkillOperation",
                column: "OperationId");

            migrationBuilder.CreateIndex(
                name: "IX_Skills_CreatedById",
                table: "Skills",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Skills_LastDeletedById",
                table: "Skills",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_Skills_LastUpdatedById",
                table: "Skills",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffingNeeds_CreatedById",
                table: "StaffingNeeds",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffingNeeds_DepartmentId_ShiftCategoryId_ShiftTypeId",
                table: "StaffingNeeds",
                columns: new[] { "DepartmentId", "ShiftCategoryId", "ShiftTypeId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_StaffingNeeds_LastDeletedById",
                table: "StaffingNeeds",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffingNeeds_LastUpdatedById",
                table: "StaffingNeeds",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffingNeeds_ShiftCategoryId",
                table: "StaffingNeeds",
                column: "ShiftCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffingNeeds_ShiftTypeId",
                table: "StaffingNeeds",
                column: "ShiftTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffingNeedSkill_SkillId",
                table: "StaffingNeedSkill",
                column: "SkillId");

            migrationBuilder.CreateIndex(
                name: "IX_StepExceptions_CreatedById",
                table: "StepExceptions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StepExceptions_DecidedById",
                table: "StepExceptions",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_StepExceptions_LastDeletedById",
                table: "StepExceptions",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_StepExceptions_LastUpdatedById",
                table: "StepExceptions",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StepExceptions_ProductionActivityStepId_UserId",
                table: "StepExceptions",
                columns: new[] { "ProductionActivityStepId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_StepExceptions_Status",
                table: "StepExceptions",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_StepExceptions_UserId",
                table: "StepExceptions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_StepSigningRules_CreatedById",
                table: "StepSigningRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StepSigningRules_LastDeletedById",
                table: "StepSigningRules",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_StepSigningRules_LastUpdatedById",
                table: "StepSigningRules",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingRecords_CreatedById",
                table: "TrainingRecords",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingRecords_EmployeeId_SkillId",
                table: "TrainingRecords",
                columns: new[] { "EmployeeId", "SkillId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrainingRecords_ExpiresOn",
                table: "TrainingRecords",
                column: "ExpiresOn");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingRecords_LastDeletedById",
                table: "TrainingRecords",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingRecords_LastUpdatedById",
                table: "TrainingRecords",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_TrainingRecords_SkillId",
                table: "TrainingRecords",
                column: "SkillId");

            migrationBuilder.Sql("""
                INSERT INTO "Alerts" ("Id", "Title", "NotificationType", "AlertTypes", "TimeFrame", "IsConfigurable", "IsDisabled", "CreatedAt")
                SELECT gen_random_uuid(), added.title, added.type, ARRAY[1], INTERVAL '0', TRUE, FALSE, now()
                FROM (VALUES ('Training is running out', 25), ('Batch step exception', 26), ('Shift handed over', 27)) AS added(title, type)
                WHERE NOT EXISTS (SELECT 1 FROM "Alerts" WHERE "NotificationType" = added.type);
                """);

            foreach (var (existing, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                    SELECT DISTINCT source."RoleId", 'permission', '{granted}'
                    FROM "roleclaims" source
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                      AND NOT EXISTS (
                          SELECT 1 FROM "roleclaims" target
                          WHERE target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                            AND target."ClaimValue" = '{granted}');

                    INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                    SELECT DISTINCT ON (target."Id", held."Type") gen_random_uuid(), '{granted}', target."Id", held."Type"
                    FROM "roleclaims" source
                    JOIN "PermissionTypes" held ON held."RoleClaimId" = source."Id"
                    JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                         AND target."ClaimValue" = '{granted}'
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                      AND NOT EXISTS (
                          SELECT 1 FROM "PermissionTypes" current
                          WHERE current."RoleClaimId" = target."Id" AND current."Type" = held."Type");
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DELETE FROM "Alerts" WHERE "NotificationType" IN (25, 26, 27);""");

            foreach (var (_, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{granted}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{granted}';
                    """);
            }

            migrationBuilder.DropTable(
                name: "ShiftHandoverBatches");

            migrationBuilder.DropTable(
                name: "SkillOperation");

            migrationBuilder.DropTable(
                name: "StaffingNeedSkill");

            migrationBuilder.DropTable(
                name: "StepExceptions");

            migrationBuilder.DropTable(
                name: "StepSigningRules");

            migrationBuilder.DropTable(
                name: "TrainingRecords");

            migrationBuilder.DropTable(
                name: "ShiftHandovers");

            migrationBuilder.DropTable(
                name: "StaffingNeeds");

            migrationBuilder.DropTable(
                name: "Skills");

            migrationBuilder.DropColumn(
                name: "StopShortRosters",
                table: "ShiftRosterRules");
        }
    }
}
