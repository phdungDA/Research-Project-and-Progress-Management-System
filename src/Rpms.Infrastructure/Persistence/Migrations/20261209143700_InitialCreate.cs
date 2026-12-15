using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rpms.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AspNetRoles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUsers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SecurityStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumberConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Call",
                columns: table => new
                {
                    call_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    code = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    fiscal_year = table.Column<int>(type: "int", nullable: false),
                    open_date = table.Column<DateOnly>(type: "date", nullable: false),
                    close_date = table.Column<DateOnly>(type: "date", nullable: false),
                    max_budget = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Call", x => x.call_id);
                    table.CheckConstraint("CK_Call_Dates", "[open_date] < [close_date]");
                    table.CheckConstraint("CK_Call_MaxBudget", "[max_budget] > 0");
                });

            migrationBuilder.CreateTable(
                name: "Organisation",
                columns: table => new
                {
                    org_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    parent_org_id = table.Column<int>(type: "int", nullable: true),
                    code = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    org_type = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    is_active = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Organisation", x => x.org_id);
                    table.ForeignKey(
                        name: "FK_Organisation_Organisation_parent_org_id",
                        column: x => x.parent_org_id,
                        principalTable: "Organisation",
                        principalColumn: "org_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AspNetRoleClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoleId = table.Column<int>(type: "int", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoleClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetRoleClaims_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AspNetUserClaims_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserLogins",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UserId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserLogins", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_AspNetUserLogins_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserRoles",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    RoleId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserRoles", x => new { x.UserId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AspNetRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AspNetUserRoles_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserTokens",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "int", nullable: false),
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetUserTokens", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_AspNetUserTokens_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Workflow_Status_History",
                columns: table => new
                {
                    history_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    entity_type = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    entity_id = table.Column<int>(type: "int", nullable: false),
                    from_status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: true),
                    to_status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    changed_by = table.Column<int>(type: "int", nullable: false),
                    changed_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Workflow_Status_History", x => x.history_id);
                    table.ForeignKey(
                        name: "FK_Workflow_Status_History_AspNetUsers_changed_by",
                        column: x => x.changed_by,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Call_Committee",
                columns: table => new
                {
                    call_id = table.Column<int>(type: "int", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Call_Committee", x => new { x.call_id, x.user_id });
                    table.ForeignKey(
                        name: "FK_Call_Committee_AspNetUsers_user_id",
                        column: x => x.user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Call_Committee_Call_call_id",
                        column: x => x.call_id,
                        principalTable: "Call",
                        principalColumn: "call_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Criterion",
                columns: table => new
                {
                    criterion_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    call_id = table.Column<int>(type: "int", nullable: false),
                    name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    weight_percent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    max_score = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Criterion", x => x.criterion_id);
                    table.ForeignKey(
                        name: "FK_Criterion_Call_call_id",
                        column: x => x.call_id,
                        principalTable: "Call",
                        principalColumn: "call_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Proposal",
                columns: table => new
                {
                    proposal_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    call_id = table.Column<int>(type: "int", nullable: false),
                    org_id = table.Column<int>(type: "int", nullable: false),
                    title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    research_field = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    duration_months = table.Column<int>(type: "int", nullable: false),
                    requested_budget = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    round_no = table.Column<int>(type: "int", nullable: false),
                    submitted_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    created_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Proposal", x => x.proposal_id);
                    table.CheckConstraint("CK_Proposal_Duration", "[duration_months] BETWEEN 3 AND 60");
                    table.ForeignKey(
                        name: "FK_Proposal_Call_call_id",
                        column: x => x.call_id,
                        principalTable: "Call",
                        principalColumn: "call_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Proposal_Organisation_org_id",
                        column: x => x.org_id,
                        principalTable: "Organisation",
                        principalColumn: "org_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Researcher",
                columns: table => new
                {
                    researcher_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    user_id = table.Column<int>(type: "int", nullable: true),
                    org_id = table.Column<int>(type: "int", nullable: false),
                    full_name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    academic_title = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    orcid = table.Column<string>(type: "varchar(19)", unicode: false, maxLength: 19, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Researcher", x => x.researcher_id);
                    table.ForeignKey(
                        name: "FK_Researcher_AspNetUsers_user_id",
                        column: x => x.user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Researcher_Organisation_org_id",
                        column: x => x.org_id,
                        principalTable: "Organisation",
                        principalColumn: "org_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Decision",
                columns: table => new
                {
                    decision_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    proposal_id = table.Column<int>(type: "int", nullable: false),
                    round_no = table.Column<int>(type: "int", nullable: false),
                    committee_user_id = table.Column<int>(type: "int", nullable: false),
                    outcome = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    approved_budget = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    project_start_date = table.Column<DateOnly>(type: "date", nullable: true),
                    rationale = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    decided_at = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Decision", x => x.decision_id);
                    table.CheckConstraint("CK_Decision_Approved", "[outcome] <> 'APPROVED' OR ([approved_budget] IS NOT NULL AND [project_start_date] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Decision_AspNetUsers_committee_user_id",
                        column: x => x.committee_user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Decision_Proposal_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "Proposal",
                        principalColumn: "proposal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Project",
                columns: table => new
                {
                    project_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    proposal_id = table.Column<int>(type: "int", nullable: false),
                    org_id = table.Column<int>(type: "int", nullable: false),
                    project_code = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    cancel_reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Project", x => x.project_id);
                    table.CheckConstraint("CK_Project_Dates", "[start_date] < [end_date]");
                    table.ForeignKey(
                        name: "FK_Project_Organisation_org_id",
                        column: x => x.org_id,
                        principalTable: "Organisation",
                        principalColumn: "org_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Project_Proposal_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "Proposal",
                        principalColumn: "proposal_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Proposal_Budget_Item",
                columns: table => new
                {
                    proposal_id = table.Column<int>(type: "int", nullable: false),
                    category = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Proposal_Budget_Item", x => new { x.proposal_id, x.category });
                    table.CheckConstraint("CK_Proposal_Budget_Item_Amount", "[amount] > 0");
                    table.ForeignKey(
                        name: "FK_Proposal_Budget_Item_Proposal_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "Proposal",
                        principalColumn: "proposal_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Proposal_Keyword",
                columns: table => new
                {
                    proposal_id = table.Column<int>(type: "int", nullable: false),
                    keyword = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Proposal_Keyword", x => new { x.proposal_id, x.keyword });
                    table.ForeignKey(
                        name: "FK_Proposal_Keyword_Proposal_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "Proposal",
                        principalColumn: "proposal_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Proposal_Milestone",
                columns: table => new
                {
                    proposal_id = table.Column<int>(type: "int", nullable: false),
                    code = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    target_month = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Proposal_Milestone", x => new { x.proposal_id, x.code });
                    table.CheckConstraint("CK_Proposal_Milestone_TargetMonth", "[target_month] BETWEEN 1 AND 60");
                    table.ForeignKey(
                        name: "FK_Proposal_Milestone_Proposal_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "Proposal",
                        principalColumn: "proposal_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Proposal_Member",
                columns: table => new
                {
                    proposal_id = table.Column<int>(type: "int", nullable: false),
                    researcher_id = table.Column<int>(type: "int", nullable: false),
                    is_pi = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Proposal_Member", x => new { x.proposal_id, x.researcher_id });
                    table.ForeignKey(
                        name: "FK_Proposal_Member_Proposal_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "Proposal",
                        principalColumn: "proposal_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Proposal_Member_Researcher_researcher_id",
                        column: x => x.researcher_id,
                        principalTable: "Researcher",
                        principalColumn: "researcher_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Reviewer",
                columns: table => new
                {
                    reviewer_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    researcher_id = table.Column<int>(type: "int", nullable: false),
                    expertise_areas = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    max_quota = table.Column<int>(type: "int", nullable: false),
                    is_active = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Reviewer", x => x.reviewer_id);
                    table.ForeignKey(
                        name: "FK_Reviewer_Researcher_researcher_id",
                        column: x => x.researcher_id,
                        principalTable: "Researcher",
                        principalColumn: "researcher_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Budget",
                columns: table => new
                {
                    budget_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    project_id = table.Column<int>(type: "int", nullable: false),
                    category = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    planned_amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Budget", x => x.budget_id);
                    table.ForeignKey(
                        name: "FK_Budget_Project_project_id",
                        column: x => x.project_id,
                        principalTable: "Project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Final_Evaluation",
                columns: table => new
                {
                    evaluation_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    project_id = table.Column<int>(type: "int", nullable: false),
                    committee_user_id = table.Column<int>(type: "int", nullable: false),
                    score = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    grade = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    comments = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    evaluated_at = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Final_Evaluation", x => x.evaluation_id);
                    table.CheckConstraint("CK_Final_Evaluation_Score", "[score] BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_Final_Evaluation_AspNetUsers_committee_user_id",
                        column: x => x.committee_user_id,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Final_Evaluation_Project_project_id",
                        column: x => x.project_id,
                        principalTable: "Project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Milestone",
                columns: table => new
                {
                    milestone_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    project_id = table.Column<int>(type: "int", nullable: false),
                    code = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    completion_pct = table.Column<int>(type: "int", nullable: false),
                    status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    completed_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Milestone", x => x.milestone_id);
                    table.CheckConstraint("CK_Milestone_CompletionPct", "[completion_pct] BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_Milestone_Project_project_id",
                        column: x => x.project_id,
                        principalTable: "Project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "COI_Declaration",
                columns: table => new
                {
                    coi_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    reviewer_id = table.Column<int>(type: "int", nullable: false),
                    proposal_id = table.Column<int>(type: "int", nullable: false),
                    reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    declared_at = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_COI_Declaration", x => x.coi_id);
                    table.ForeignKey(
                        name: "FK_COI_Declaration_Proposal_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "Proposal",
                        principalColumn: "proposal_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_COI_Declaration_Reviewer_reviewer_id",
                        column: x => x.reviewer_id,
                        principalTable: "Reviewer",
                        principalColumn: "reviewer_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Review",
                columns: table => new
                {
                    review_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    proposal_id = table.Column<int>(type: "int", nullable: false),
                    reviewer_id = table.Column<int>(type: "int", nullable: false),
                    round_no = table.Column<int>(type: "int", nullable: false),
                    status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    coi_confirmed_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    decline_reason = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: true),
                    decline_note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    total_score = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    recommendation = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: true),
                    comments = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    assigned_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    submitted_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Review", x => x.review_id);
                    table.ForeignKey(
                        name: "FK_Review_Proposal_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "Proposal",
                        principalColumn: "proposal_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Review_Reviewer_reviewer_id",
                        column: x => x.reviewer_id,
                        principalTable: "Reviewer",
                        principalColumn: "reviewer_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Expense",
                columns: table => new
                {
                    expense_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    budget_id = table.Column<int>(type: "int", nullable: false),
                    description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    expense_date = table.Column<DateOnly>(type: "date", nullable: false),
                    invoice_ref = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    created_by = table.Column<int>(type: "int", nullable: false),
                    pi_confirmed_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    approved_by = table.Column<int>(type: "int", nullable: true),
                    approved_at = table.Column<DateTime>(type: "datetime2", nullable: true),
                    reject_reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    row_version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expense", x => x.expense_id);
                    table.CheckConstraint("CK_Expense_Amount", "[amount] > 0");
                    table.ForeignKey(
                        name: "FK_Expense_AspNetUsers_approved_by",
                        column: x => x.approved_by,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expense_AspNetUsers_created_by",
                        column: x => x.created_by,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Expense_Budget_budget_id",
                        column: x => x.budget_id,
                        principalTable: "Budget",
                        principalColumn: "budget_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Deliverable",
                columns: table => new
                {
                    deliverable_id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    project_id = table.Column<int>(type: "int", nullable: false),
                    milestone_id = table.Column<int>(type: "int", nullable: true),
                    title = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    type = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    is_required = table.Column<bool>(type: "bit", nullable: false),
                    blob_name = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    original_file_name = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    status = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    reject_reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    submitted_by = table.Column<int>(type: "int", nullable: false),
                    submitted_at = table.Column<DateTime>(type: "datetime2", nullable: false),
                    verified_by = table.Column<int>(type: "int", nullable: true),
                    verified_at = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Deliverable", x => x.deliverable_id);
                    table.ForeignKey(
                        name: "FK_Deliverable_AspNetUsers_submitted_by",
                        column: x => x.submitted_by,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Deliverable_AspNetUsers_verified_by",
                        column: x => x.verified_by,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Deliverable_Milestone_milestone_id",
                        column: x => x.milestone_id,
                        principalTable: "Milestone",
                        principalColumn: "milestone_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Deliverable_Project_project_id",
                        column: x => x.project_id,
                        principalTable: "Project",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Review_Score",
                columns: table => new
                {
                    review_id = table.Column<int>(type: "int", nullable: false),
                    criterion_id = table.Column<int>(type: "int", nullable: false),
                    score = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    comment = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Review_Score", x => new { x.review_id, x.criterion_id });
                    table.CheckConstraint("CK_Review_Score_Score", "[score] >= 0");
                    table.ForeignKey(
                        name: "FK_Review_Score_Criterion_criterion_id",
                        column: x => x.criterion_id,
                        principalTable: "Criterion",
                        principalColumn: "criterion_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Review_Score_Review_review_id",
                        column: x => x.review_id,
                        principalTable: "Review",
                        principalColumn: "review_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AspNetRoleClaims_RoleId",
                table: "AspNetRoleClaims",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "RoleNameIndex",
                table: "AspNetRoles",
                column: "NormalizedName",
                unique: true,
                filter: "[NormalizedName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserClaims_UserId",
                table: "AspNetUserClaims",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserLogins_UserId",
                table: "AspNetUserLogins",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUserRoles_RoleId",
                table: "AspNetUserRoles",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                table: "AspNetUsers",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "AspNetUsers",
                column: "NormalizedUserName",
                unique: true,
                filter: "[NormalizedUserName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Budget_project_id_category",
                table: "Budget",
                columns: new[] { "project_id", "category" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Call_code",
                table: "Call",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Call_Committee_user_id",
                table: "Call_Committee",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_COI_Declaration_proposal_id",
                table: "COI_Declaration",
                column: "proposal_id");

            migrationBuilder.CreateIndex(
                name: "IX_COI_Declaration_reviewer_id_proposal_id",
                table: "COI_Declaration",
                columns: new[] { "reviewer_id", "proposal_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Criterion_call_id",
                table: "Criterion",
                column: "call_id");

            migrationBuilder.CreateIndex(
                name: "IX_Decision_committee_user_id",
                table: "Decision",
                column: "committee_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_Decision_proposal_id_round_no",
                table: "Decision",
                columns: new[] { "proposal_id", "round_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Deliverable_milestone_id",
                table: "Deliverable",
                column: "milestone_id");

            migrationBuilder.CreateIndex(
                name: "IX_Deliverable_project_id",
                table: "Deliverable",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_Deliverable_submitted_by",
                table: "Deliverable",
                column: "submitted_by");

            migrationBuilder.CreateIndex(
                name: "IX_Deliverable_verified_by",
                table: "Deliverable",
                column: "verified_by");

            migrationBuilder.CreateIndex(
                name: "IX_Expense_approved_by",
                table: "Expense",
                column: "approved_by");

            migrationBuilder.CreateIndex(
                name: "IX_Expense_budget_id_status",
                table: "Expense",
                columns: new[] { "budget_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_Expense_created_by",
                table: "Expense",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_Final_Evaluation_committee_user_id",
                table: "Final_Evaluation",
                column: "committee_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_Final_Evaluation_project_id",
                table: "Final_Evaluation",
                column: "project_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Milestone_project_id_code",
                table: "Milestone",
                columns: new[] { "project_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Organisation_code",
                table: "Organisation",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Organisation_parent_org_id",
                table: "Organisation",
                column: "parent_org_id");

            migrationBuilder.CreateIndex(
                name: "IX_Project_org_id",
                table: "Project",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_Project_project_code",
                table: "Project",
                column: "project_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Project_proposal_id",
                table: "Project",
                column: "proposal_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Proposal_call_id",
                table: "Proposal",
                column: "call_id");

            migrationBuilder.CreateIndex(
                name: "IX_Proposal_org_id",
                table: "Proposal",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_Proposal_status",
                table: "Proposal",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_Proposal_Member_researcher_id",
                table: "Proposal_Member",
                column: "researcher_id");

            migrationBuilder.CreateIndex(
                name: "UX_Proposal_Member_SinglePi",
                table: "Proposal_Member",
                column: "proposal_id",
                unique: true,
                filter: "[is_pi] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Researcher_email",
                table: "Researcher",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Researcher_org_id",
                table: "Researcher",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_Researcher_user_id",
                table: "Researcher",
                column: "user_id",
                unique: true,
                filter: "[user_id] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Review_proposal_id_reviewer_id_round_no",
                table: "Review",
                columns: new[] { "proposal_id", "reviewer_id", "round_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Review_reviewer_id_status",
                table: "Review",
                columns: new[] { "reviewer_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_Review_Score_criterion_id",
                table: "Review_Score",
                column: "criterion_id");

            migrationBuilder.CreateIndex(
                name: "IX_Reviewer_researcher_id",
                table: "Reviewer",
                column: "researcher_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Status_History_changed_by",
                table: "Workflow_Status_History",
                column: "changed_by");

            migrationBuilder.CreateIndex(
                name: "IX_Workflow_Status_History_entity_type_entity_id",
                table: "Workflow_Status_History",
                columns: new[] { "entity_type", "entity_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AspNetRoleClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserClaims");

            migrationBuilder.DropTable(
                name: "AspNetUserLogins");

            migrationBuilder.DropTable(
                name: "AspNetUserRoles");

            migrationBuilder.DropTable(
                name: "AspNetUserTokens");

            migrationBuilder.DropTable(
                name: "Call_Committee");

            migrationBuilder.DropTable(
                name: "COI_Declaration");

            migrationBuilder.DropTable(
                name: "Decision");

            migrationBuilder.DropTable(
                name: "Deliverable");

            migrationBuilder.DropTable(
                name: "Expense");

            migrationBuilder.DropTable(
                name: "Final_Evaluation");

            migrationBuilder.DropTable(
                name: "Proposal_Budget_Item");

            migrationBuilder.DropTable(
                name: "Proposal_Keyword");

            migrationBuilder.DropTable(
                name: "Proposal_Member");

            migrationBuilder.DropTable(
                name: "Proposal_Milestone");

            migrationBuilder.DropTable(
                name: "Review_Score");

            migrationBuilder.DropTable(
                name: "Workflow_Status_History");

            migrationBuilder.DropTable(
                name: "AspNetRoles");

            migrationBuilder.DropTable(
                name: "Milestone");

            migrationBuilder.DropTable(
                name: "Budget");

            migrationBuilder.DropTable(
                name: "Criterion");

            migrationBuilder.DropTable(
                name: "Review");

            migrationBuilder.DropTable(
                name: "Project");

            migrationBuilder.DropTable(
                name: "Reviewer");

            migrationBuilder.DropTable(
                name: "Proposal");

            migrationBuilder.DropTable(
                name: "Researcher");

            migrationBuilder.DropTable(
                name: "Call");

            migrationBuilder.DropTable(
                name: "AspNetUsers");

            migrationBuilder.DropTable(
                name: "Organisation");
        }
    }
}
