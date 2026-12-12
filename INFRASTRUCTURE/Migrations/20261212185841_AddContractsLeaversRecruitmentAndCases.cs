using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddContractsLeaversRecruitmentAndCases : Migration
    {
        /// <summary>
        /// People who change employee records keep contracts and leavers, people who may register staff recruit, and only those
        /// who already see private details see discipline and grievance cases. Whoever sees their own leave may ask for it.
        /// </summary>
        public static readonly (string Existing, string Granted)[] Grants =
        [
            ("CanViewEmployeePrivateDetails", "CanViewEmploymentContracts"),
            ("CanViewEmployeePrivateDetails", "CanViewStaffCases"),
            ("CanViewEmployeePrivateDetails", "CanCreateStaffCase"),
            ("CanViewEmployeePrivateDetails", "CanEditStaffCase"),
            ("CanViewEmployeePrivateDetails", "CanDecideStaffCase"),
            ("CanUpdateEmployeeInfo", "CanCreateEmploymentContract"),
            ("CanUpdateEmployeeInfo", "CanEditEmploymentContract"),
            ("CanUpdateEmployeeInfo", "CanConfirmProbation"),
            ("CanUpdateEmployeeInfo", "CanViewEmploymentRules"),
            ("CanUpdateEmployeeInfo", "CanManageEmploymentRules"),
            ("CanUpdateEmployeeInfo", "CanViewLeavers"),
            ("CanUpdateEmployeeInfo", "CanCreateLeaver"),
            ("CanUpdateEmployeeInfo", "CanEditLeaver"),
            ("CanUpdateEmployeeInfo", "CanClearLeaverItem"),
            ("CanUpdateEmployeeInfo", "CanCompleteLeaver"),
            ("CanUpdateEmployeeInfo", "CanViewLeaverChecklist"),
            ("CanUpdateEmployeeInfo", "CanManageLeaverChecklist"),
            ("CanRegisterEmployee", "CanViewVacancies"),
            ("CanRegisterEmployee", "CanCreateVacancy"),
            ("CanRegisterEmployee", "CanEditVacancy"),
            ("CanRegisterEmployee", "CanViewCandidates"),
            ("CanRegisterEmployee", "CanCreateCandidate"),
            ("CanRegisterEmployee", "CanEditCandidate"),
            ("CanRegisterEmployee", "CanRecordInterview"),
            ("CanRegisterEmployee", "CanMakeJobOffer"),
            ("CanRegisterEmployee", "CanHireCandidate"),
            ("CanRegisterEmployee", "CanDeleteCandidate"),
            ("CanViewOwnLeave", "CanRequestOwnLeave")
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmploymentContracts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    StartDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ProbationEndDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConfirmedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConfirmedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmploymentContracts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmploymentContracts_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmploymentContracts_users_ConfirmedById",
                        column: x => x.ConfirmedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmploymentContracts_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmploymentContracts_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmploymentContracts_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EmploymentRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProbationMonths = table.Column<int>(type: "integer", nullable: false),
                    FixedTermMonths = table.Column<int>(type: "integer", nullable: false),
                    TemporaryMonths = table.Column<int>(type: "integer", nullable: false),
                    TemporaryLimitMonths = table.Column<int>(type: "integer", nullable: false),
                    ReminderDays = table.Column<int>(type: "integer", nullable: false),
                    NoticeDays = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmploymentRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmploymentRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmploymentRules_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmploymentRules_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "JobHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    What = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    From = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    To = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobHistory", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JobHistory_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JobHistory_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_JobHistory_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_JobHistory_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LeaverCases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<int>(type: "integer", nullable: false),
                    NoticeDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastDay = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    LeaveDaysToPay = table.Column<decimal>(type: "numeric", nullable: true),
                    FinalPayNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    LeaveLeft = table.Column<decimal>(type: "numeric", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaverCases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaverCases_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeaverCases_users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeaverCases_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaverCases_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaverCases_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LeaverChecklist",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaverChecklist", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaverChecklist_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeaverChecklist_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaverChecklist_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaverChecklist_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StaffCases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Details = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    HappenedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    HearingAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    HearingPlace = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Outcome = table.Column<int>(type: "integer", nullable: true),
                    OutcomeReason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    OutcomeUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OutcomeFrom = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OutcomeEndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AppealReason = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    AppealedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AppealOutcome = table.Column<int>(type: "integer", nullable: true),
                    AppealAnswer = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    AppealDecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AppealDecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffCases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffCases_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffCases_users_AppealDecidedById",
                        column: x => x.AppealDecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffCases_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffCases_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffCases_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffCases_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Vacancies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffRequisitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    DesignationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Positions = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ClosingDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CloseReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Vacancies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Vacancies_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Vacancies_Designations_DesignationId",
                        column: x => x.DesignationId,
                        principalTable: "Designations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Vacancies_StaffRequisitions_StaffRequisitionId",
                        column: x => x.StaffRequisitionId,
                        principalTable: "StaffRequisitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Vacancies_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vacancies_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Vacancies_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LeaverItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaverCaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClearedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClearedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaverItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaverItems_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeaverItems_LeaverCases_LeaverCaseId",
                        column: x => x.LeaverCaseId,
                        principalTable: "LeaverCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LeaverItems_users_ClearedById",
                        column: x => x.ClearedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StaffCaseNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffCaseId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_StaffCaseNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffCaseNotes_StaffCases_StaffCaseId",
                        column: x => x.StaffCaseId,
                        principalTable: "StaffCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StaffCaseNotes_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffCaseNotes_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffCaseNotes_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Candidates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VacancyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: true),
                    PhoneNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Summary = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Stage = table.Column<int>(type: "integer", nullable: false),
                    InterviewAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    InterviewPlace = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    OfferType = table.Column<int>(type: "integer", nullable: true),
                    OfferSalary = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    OfferStartDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OfferedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    OfferNote = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CloseReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    InvitedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Candidates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Candidates_Vacancies_VacancyId",
                        column: x => x.VacancyId,
                        principalTable: "Vacancies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Candidates_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Candidates_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Candidates_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "InterviewNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CandidateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_InterviewNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InterviewNotes_Candidates_CandidateId",
                        column: x => x.CandidateId,
                        principalTable: "Candidates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_InterviewNotes_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_InterviewNotes_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_InterviewNotes_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_CreatedById",
                table: "Candidates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_LastDeletedById",
                table: "Candidates",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_LastUpdatedById",
                table: "Candidates",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Candidates_VacancyId",
                table: "Candidates",
                column: "VacancyId");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_ConfirmedById",
                table: "EmploymentContracts",
                column: "ConfirmedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_CreatedById",
                table: "EmploymentContracts",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_EmployeeId",
                table: "EmploymentContracts",
                column: "EmployeeId",
                unique: true,
                filter: "\"ClosedOn\" IS NULL AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_EmployeeId_StartDate",
                table: "EmploymentContracts",
                columns: new[] { "EmployeeId", "StartDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_LastDeletedById",
                table: "EmploymentContracts",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentContracts_LastUpdatedById",
                table: "EmploymentContracts",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentRules_CreatedById",
                table: "EmploymentRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentRules_LastDeletedById",
                table: "EmploymentRules",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmploymentRules_LastUpdatedById",
                table: "EmploymentRules",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_InterviewNotes_CandidateId",
                table: "InterviewNotes",
                column: "CandidateId");

            migrationBuilder.CreateIndex(
                name: "IX_InterviewNotes_CreatedById",
                table: "InterviewNotes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_InterviewNotes_LastDeletedById",
                table: "InterviewNotes",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_InterviewNotes_LastUpdatedById",
                table: "InterviewNotes",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_JobHistory_CreatedById",
                table: "JobHistory",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_JobHistory_EmployeeId_Date",
                table: "JobHistory",
                columns: new[] { "EmployeeId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_JobHistory_LastDeletedById",
                table: "JobHistory",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_JobHistory_LastUpdatedById",
                table: "JobHistory",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverCases_ClosedById",
                table: "LeaverCases",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverCases_CreatedById",
                table: "LeaverCases",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverCases_EmployeeId",
                table: "LeaverCases",
                column: "EmployeeId",
                unique: true,
                filter: "\"Status\" = 0 AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverCases_LastDeletedById",
                table: "LeaverCases",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverCases_LastUpdatedById",
                table: "LeaverCases",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverChecklist_CreatedById",
                table: "LeaverChecklist",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverChecklist_DepartmentId",
                table: "LeaverChecklist",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverChecklist_LastDeletedById",
                table: "LeaverChecklist",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverChecklist_LastUpdatedById",
                table: "LeaverChecklist",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverItems_ClearedById",
                table: "LeaverItems",
                column: "ClearedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverItems_DepartmentId",
                table: "LeaverItems",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_LeaverItems_LeaverCaseId",
                table: "LeaverItems",
                column: "LeaverCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCaseNotes_CreatedById",
                table: "StaffCaseNotes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCaseNotes_LastDeletedById",
                table: "StaffCaseNotes",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCaseNotes_LastUpdatedById",
                table: "StaffCaseNotes",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCaseNotes_StaffCaseId",
                table: "StaffCaseNotes",
                column: "StaffCaseId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCases_AppealDecidedById",
                table: "StaffCases",
                column: "AppealDecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCases_CreatedById",
                table: "StaffCases",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCases_DecidedById",
                table: "StaffCases",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCases_EmployeeId_OutcomeUntil",
                table: "StaffCases",
                columns: new[] { "EmployeeId", "OutcomeUntil" });

            migrationBuilder.CreateIndex(
                name: "IX_StaffCases_LastDeletedById",
                table: "StaffCases",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffCases_LastUpdatedById",
                table: "StaffCases",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_CreatedById",
                table: "Vacancies",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_DepartmentId",
                table: "Vacancies",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_DesignationId",
                table: "Vacancies",
                column: "DesignationId");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_LastDeletedById",
                table: "Vacancies",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_LastUpdatedById",
                table: "Vacancies",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_Vacancies_StaffRequisitionId",
                table: "Vacancies",
                column: "StaffRequisitionId",
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.Sql("""
                INSERT INTO "Alerts" ("Id", "Title", "NotificationType", "AlertTypes", "TimeFrame", "IsConfigurable", "IsDisabled", "CreatedAt")
                SELECT gen_random_uuid(), added.title, added.type, ARRAY[1], INTERVAL '0', TRUE, FALSE, now()
                FROM (VALUES ('Contract or probation ending', 28), ('Someone is leaving', 29)) AS added(title, type)
                WHERE NOT EXISTS (SELECT 1 FROM "Alerts" WHERE "NotificationType" = added.type);

                INSERT INTO "LeaverChecklist" ("Id", "Order", "Name", "CreatedAt")
                SELECT gen_random_uuid(), line.position, line.name, now()
                FROM (VALUES (0, 'Work handed over'), (1, 'Identity card, keys and uniform returned'), (2, 'Laptop, phone and tools returned'),
                    (3, 'Advances and loans settled'), (4, 'Exit interview held')) AS line(position, name)
                WHERE NOT EXISTS (SELECT 1 FROM "LeaverChecklist");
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
            migrationBuilder.Sql("""DELETE FROM "Alerts" WHERE "NotificationType" IN (28, 29);""");

            foreach (var (_, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{granted}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{granted}';
                    """);
            }

            migrationBuilder.DropTable(
                name: "EmploymentContracts");

            migrationBuilder.DropTable(
                name: "EmploymentRules");

            migrationBuilder.DropTable(
                name: "InterviewNotes");

            migrationBuilder.DropTable(
                name: "JobHistory");

            migrationBuilder.DropTable(
                name: "LeaverChecklist");

            migrationBuilder.DropTable(
                name: "LeaverItems");

            migrationBuilder.DropTable(
                name: "StaffCaseNotes");

            migrationBuilder.DropTable(
                name: "Candidates");

            migrationBuilder.DropTable(
                name: "LeaverCases");

            migrationBuilder.DropTable(
                name: "StaffCases");

            migrationBuilder.DropTable(
                name: "Vacancies");
        }
    }
}
