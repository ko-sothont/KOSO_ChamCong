using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KDSO.ChamCong.Data.Migrations
{
    /// <inheritdoc />
    public partial class Init : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AspNetRoles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AspNetRoles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "company_settings",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false),
                    work_start = table.Column<TimeSpan>(type: "time", nullable: false),
                    work_end = table.Column<TimeSpan>(type: "time", nullable: false),
                    lunch_start = table.Column<TimeSpan>(type: "time", nullable: false),
                    lunch_end = table.Column<TimeSpan>(type: "time", nullable: false),
                    grace_min = table.Column<int>(type: "int", nullable: false),
                    late_makeup_max = table.Column<int>(type: "int", nullable: false),
                    saturday_mode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    night_start = table.Column<TimeSpan>(type: "time", nullable: false),
                    night_end = table.Column<TimeSpan>(type: "time", nullable: false),
                    ot_min = table.Column<int>(type: "int", nullable: false),
                    ot_cap_month = table.Column<int>(type: "int", nullable: false),
                    ot_rates_day = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ot_rates_night = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    annual_leave_days = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    ot_req_day = table.Column<int>(type: "int", nullable: false),
                    ot_close_day = table.Column<int>(type: "int", nullable: false),
                    categories = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    job_titles = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    holidays = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    sub_day = table.Column<int>(type: "int", nullable: false),
                    sub_from = table.Column<int>(type: "int", nullable: false),
                    ot_req_days = table.Column<int>(type: "int", nullable: false),
                    ot_appr_days = table.Column<int>(type: "int", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_settings", x => x.id);
                    table.CheckConstraint("ck_company_settings_id", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "leave_types",
                columns: table => new
                {
                    code = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    symbol = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    paid = table.Column<bool>(type: "bit", nullable: false),
                    negative = table.Column<bool>(type: "bit", nullable: false),
                    max_days = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: true),
                    need_note = table.Column<bool>(type: "bit", nullable: false),
                    bhxh = table.Column<bool>(type: "bit", nullable: false),
                    hint = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    active = table.Column<bool>(type: "bit", nullable: false),
                    sort = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_leave_types", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "owners",
                columns: table => new
                {
                    email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_owners", x => x.email);
                });

            migrationBuilder.CreateTable(
                name: "roles",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    builtin = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    name = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    permissions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    position = table.Column<int>(type: "int", nullable: true),
                    type = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    admin = table.Column<int>(type: "int", nullable: false),
                    first_login = table.Column<int>(type: "int", nullable: false),
                    firstname = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    force_password_change = table.Column<int>(type: "int", nullable: false),
                    last_login_on = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    lastname = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    login = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    login_normalized = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    mail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    mail_normalized = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    security_stamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    status = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    type = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    hashed_password = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    salt = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    password_type = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    password_set_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "AspNetRoleClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                name: "employee_profiles",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    phone = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    dob = table.Column<DateTime>(type: "date", nullable: true),
                    dept = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    job_title = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    manager_user_id = table.Column<int>(type: "int", nullable: true),
                    is_gm = table.Column<bool>(type: "bit", nullable: false),
                    is_pm = table.Column<bool>(type: "bit", nullable: false),
                    default_work = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    join_date = table.Column<DateTime>(type: "date", nullable: true),
                    contract_type = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    contract_signed = table.Column<DateTime>(type: "date", nullable: true),
                    contract_end = table.Column<DateTime>(type: "date", nullable: true),
                    sort = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    left_on = table.Column<DateTime>(type: "date", nullable: true),
                    left_kind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    left_reason = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_profiles", x => x.user_id);
                    table.ForeignKey(
                        name: "FK_employee_profiles_users_manager_user_id",
                        column: x => x.manager_user_id,
                        principalTable: "users",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "FK_employee_profiles_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AspNetUsers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActivationCodeHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ActivationExpires = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastLoginAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    user_id = table.Column<int>(type: "int", nullable: true),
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
                    table.ForeignKey(
                        name: "FK_AspNetUsers_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "data_edits",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    by_emp = table.Column<int>(type: "int", nullable: true),
                    by_email = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    table_name = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    row_key = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    action = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    changes = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_data_edits", x => x.id);
                    table.CheckConstraint("ck_data_edits_action", "action in ('insert','update','delete')");
                    table.ForeignKey(
                        name: "FK_data_edits_employee_profiles_by_emp",
                        column: x => x.by_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "employee_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    by_emp = table.Column<int>(type: "int", nullable: true),
                    action = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    changes = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    reason = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_history", x => x.id);
                    table.ForeignKey(
                        name: "FK_employee_history_employee_profiles_by_emp",
                        column: x => x.by_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_employee_history_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "employee_pauses",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    from_date = table.Column<DateTime>(type: "date", nullable: false),
                    to_date = table.Column<DateTime>(type: "date", nullable: true),
                    ended_on = table.Column<DateTime>(type: "date", nullable: true),
                    reason = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    created_by = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employee_pauses", x => x.id);
                    table.ForeignKey(
                        name: "FK_employee_pauses_employee_profiles_created_by",
                        column: x => x.created_by,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_employee_pauses_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "group_feed",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    by_emp = table.Column<int>(type: "int", nullable: true),
                    kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    @ref = table.Column<string>(name: "ref", type: "nvarchar(max)", nullable: true),
                    text = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_feed", x => x.id);
                    table.ForeignKey(
                        name: "FK_group_feed_employee_profiles_by_emp",
                        column: x => x.by_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "group_users",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    group_id = table.Column<int>(type: "int", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_group_users", x => x.id);
                    table.ForeignKey(
                        name: "FK_group_users_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "leave_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    type_code = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    from_date = table.Column<DateTime>(type: "date", nullable: false),
                    to_date = table.Column<DateTime>(type: "date", nullable: false),
                    part = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    from_time = table.Column<TimeSpan>(type: "time", nullable: true),
                    to_time = table.Column<TimeSpan>(type: "time", nullable: true),
                    days = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    approver_id = table.Column<int>(type: "int", nullable: true),
                    created_by = table.Column<int>(type: "int", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    decided_by = table.Column<int>(type: "int", nullable: true),
                    decided_as = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    decided_reason = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_leave_requests", x => x.id);
                    table.CheckConstraint("ck_leave_part", "part in ('full','am','pm','hours')");
                    table.CheckConstraint("ck_leave_status", "status in ('wait','ok','no','revoked')");
                    table.ForeignKey(
                        name: "FK_leave_requests_employee_profiles_approver_id",
                        column: x => x.approver_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_leave_requests_employee_profiles_created_by",
                        column: x => x.created_by,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_leave_requests_employee_profiles_decided_by",
                        column: x => x.decided_by,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_leave_requests_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_leave_requests_leave_types_type_code",
                        column: x => x.type_code,
                        principalTable: "leave_types",
                        principalColumn: "code");
                });

            migrationBuilder.CreateTable(
                name: "month_close_history",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ym = table.Column<string>(type: "char(7)", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    by_emp = table.Column<int>(type: "int", nullable: true),
                    action = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    changes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    reason = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_month_close_history", x => x.id);
                    table.ForeignKey(
                        name: "FK_month_close_history_employee_profiles_by_emp",
                        column: x => x.by_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_month_close_history_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "month_closes",
                columns: table => new
                {
                    ym = table.Column<string>(type: "char(7)", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    closed_by = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_month_closes", x => x.ym);
                    table.ForeignKey(
                        name: "FK_month_closes_employee_profiles_closed_by",
                        column: x => x.closed_by,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "month_reopens",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    ym = table.Column<string>(type: "char(7)", nullable: false),
                    until_date = table.Column<DateTime>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    by_emp = table.Column<int>(type: "int", nullable: true),
                    closed_early_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_month_reopens", x => new { x.user_id, x.ym });
                    table.ForeignKey(
                        name: "FK_month_reopens_employee_profiles_by_emp",
                        column: x => x.by_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_month_reopens_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "month_submissions",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    ym = table.Column<string>(type: "char(7)", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    auto = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_month_submissions", x => new { x.user_id, x.ym });
                    table.ForeignKey(
                        name: "FK_month_submissions_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    to_emp = table.Column<int>(type: "int", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    by_emp = table.Column<int>(type: "int", nullable: true),
                    kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    @ref = table.Column<string>(name: "ref", type: "nvarchar(max)", nullable: true),
                    text = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    read_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notifications", x => x.id);
                    table.ForeignKey(
                        name: "FK_notifications_employee_profiles_by_emp",
                        column: x => x.by_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_notifications_employee_profiles_to_emp",
                        column: x => x.to_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "ot_feed",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ym = table.Column<string>(type: "char(7)", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    by_emp = table.Column<int>(type: "int", nullable: true),
                    kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    @ref = table.Column<string>(name: "ref", type: "nvarchar(max)", nullable: true),
                    text = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ot_feed", x => x.id);
                    table.ForeignKey(
                        name: "FK_ot_feed_employee_profiles_by_emp",
                        column: x => x.by_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "AspNetUserClaims",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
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
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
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
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                name: "attendance",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    work_date = table.Column<DateTime>(type: "date", nullable: false),
                    check_in = table.Column<TimeSpan>(type: "time", nullable: true),
                    check_out = table.Column<TimeSpan>(type: "time", nullable: true),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    leave_part = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    leave_from = table.Column<TimeSpan>(type: "time", nullable: true),
                    leave_to = table.Column<TimeSpan>(type: "time", nullable: true),
                    leave_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    note = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    staff_edit = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    updated_by = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attendance", x => new { x.user_id, x.work_date });
                    table.CheckConstraint("ck_attendance_leave_part", "leave_part in ('full','am','pm','half','hours')");
                    table.ForeignKey(
                        name: "FK_attendance_employee_profiles_updated_by",
                        column: x => x.updated_by,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_attendance_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_attendance_leave_requests_leave_id",
                        column: x => x.leave_id,
                        principalTable: "leave_requests",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "month_close_rows",
                columns: table => new
                {
                    ym = table.Column<string>(type: "char(7)", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    staff_edits = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_month_close_rows", x => new { x.ym, x.user_id });
                    table.ForeignKey(
                        name: "FK_month_close_rows_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_month_close_rows_month_closes_ym",
                        column: x => x.ym,
                        principalTable: "month_closes",
                        principalColumn: "ym",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "attendance_adjustments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    work_date = table.Column<DateTime>(type: "date", nullable: false),
                    kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    from_text = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    to_text = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    reason = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    by_emp = table.Column<int>(type: "int", nullable: true),
                    at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_attendance_adjustments", x => x.id);
                    table.CheckConstraint("ck_adj_kind", "kind in ('edit','proxy')");
                    table.ForeignKey(
                        name: "FK_attendance_adjustments_attendance_user_id_work_date",
                        columns: x => new { x.user_id, x.work_date },
                        principalTable: "attendance",
                        principalColumns: new[] { "user_id", "work_date" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_attendance_adjustments_employee_profiles_by_emp",
                        column: x => x.by_emp,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "members",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    entity_id = table.Column<int>(type: "int", nullable: true),
                    entity_type = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    project_id = table.Column<int>(type: "int", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    role_id = table.Column<int>(type: "int", nullable: false),
                    inherited_from = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_members", x => x.id);
                    table.ForeignKey(
                        name: "FK_members_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_members_roles_role_id",
                        column: x => x.role_id,
                        principalTable: "roles",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "ot_requests",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "int", nullable: false),
                    work_date = table.Column<DateTime>(type: "date", nullable: false),
                    from_time = table.Column<TimeSpan>(type: "time", nullable: false),
                    to_time = table.Column<TimeSpan>(type: "time", nullable: false),
                    project_id = table.Column<int>(type: "int", nullable: true),
                    approver_id = table.Column<int>(type: "int", nullable: true),
                    reason = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    requested_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    reminded_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    pay_mode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    decided_by = table.Column<int>(type: "int", nullable: true),
                    decided_as = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ot_requests", x => new { x.user_id, x.work_date });
                    table.CheckConstraint("ck_ot_pay_mode", "pay_mode in ('pay','bank')");
                    table.CheckConstraint("ck_ot_status", "status in ('wait','ok','no')");
                    table.ForeignKey(
                        name: "FK_ot_requests_attendance_user_id_work_date",
                        columns: x => new { x.user_id, x.work_date },
                        principalTable: "attendance",
                        principalColumns: new[] { "user_id", "work_date" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ot_requests_employee_profiles_approver_id",
                        column: x => x.approver_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_ot_requests_employee_profiles_decided_by",
                        column: x => x.decided_by,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                });

            migrationBuilder.CreateTable(
                name: "project_profiles",
                columns: table => new
                {
                    project_id = table.Column<int>(type: "int", nullable: false),
                    client = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    budget = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_profiles", x => x.project_id);
                });

            migrationBuilder.CreateTable(
                name: "projects",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    project_group_id = table.Column<int>(type: "int", nullable: true),
                    active = table.Column<int>(type: "int", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false, defaultValueSql: "sysdatetimeoffset()"),
                    description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    identifier = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    name = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    enabled_modules = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    enabled_types = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    parent_id = table.Column<int>(type: "int", nullable: true),
                    @public = table.Column<int>(name: "public", type: "int", nullable: false),
                    settings = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    status_code = table.Column<int>(type: "int", nullable: true),
                    status_explanation = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    templated = table.Column<int>(type: "int", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    workspace_type = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    wp_sequence_counter = table.Column<int>(type: "int", nullable: false),
                    start_date = table.Column<DateTime>(type: "date", nullable: true),
                    end_date = table.Column<DateTime>(type: "date", nullable: true),
                    manager_id = table.Column<int>(type: "int", nullable: true),
                    progress_mode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    done_ratio = table.Column<int>(type: "int", nullable: true),
                    done_ratio_updated_at = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    rfi_sequence_counter = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_projects", x => x.id);
                    table.ForeignKey(
                        name: "FK_projects_employee_profiles_manager_id",
                        column: x => x.manager_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id");
                    table.ForeignKey(
                        name: "FK_projects_project_profiles_parent_id",
                        column: x => x.parent_id,
                        principalTable: "project_profiles",
                        principalColumn: "project_id");
                });

            migrationBuilder.CreateTable(
                name: "tasks",
                columns: table => new
                {
                    id = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    project_id = table.Column<int>(type: "int", nullable: true),
                    title = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    stage = table.Column<int>(type: "int", nullable: false),
                    due = table.Column<DateTime>(type: "date", nullable: true),
                    est_hours = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: true),
                    category = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    priority = table.Column<int>(type: "int", nullable: true),
                    tags = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    checklist = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    stage_log = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    created_on = table.Column<DateTime>(type: "date", nullable: true),
                    done_at = table.Column<DateTime>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tasks", x => x.id);
                    table.ForeignKey(
                        name: "FK_tasks_project_profiles_project_id",
                        column: x => x.project_id,
                        principalTable: "project_profiles",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "time_allocations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false),
                    work_date = table.Column<DateTime>(type: "date", nullable: false),
                    project_id = table.Column<int>(type: "int", nullable: true),
                    category = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    hours = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_allocations", x => x.id);
                    table.CheckConstraint("ck_alloc_hours", "hours >= 0");
                    table.ForeignKey(
                        name: "FK_time_allocations_attendance_user_id_work_date",
                        columns: x => new { x.user_id, x.work_date },
                        principalTable: "attendance",
                        principalColumns: new[] { "user_id", "work_date" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_time_allocations_project_profiles_project_id",
                        column: x => x.project_id,
                        principalTable: "project_profiles",
                        principalColumn: "project_id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "task_assignees",
                columns: table => new
                {
                    task_id = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    user_id = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_task_assignees", x => new { x.task_id, x.user_id });
                    table.ForeignKey(
                        name: "FK_task_assignees_employee_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "employee_profiles",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_task_assignees_tasks_task_id",
                        column: x => x.task_id,
                        principalTable: "tasks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "id", "builtin", "created_at", "name", "permissions", "position", "type", "updated_at" },
                values: new object[] { 1, 1, new DateTimeOffset(new DateTime(2026, 12, 15, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 7, 0, 0, 0)), "Quản lý dự án", null, 1, "ProjectRole", null });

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
                name: "IX_AspNetUsers_user_id",
                table: "AspNetUsers",
                column: "user_id",
                unique: true,
                filter: "[UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                table: "AspNetUsers",
                column: "NormalizedUserName",
                unique: true,
                filter: "[NormalizedUserName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_attendance_leave_id",
                table: "attendance",
                column: "leave_id");

            migrationBuilder.CreateIndex(
                name: "IX_attendance_updated_by",
                table: "attendance",
                column: "updated_by");

            migrationBuilder.CreateIndex(
                name: "IX_attendance_work_date",
                table: "attendance",
                column: "work_date");

            migrationBuilder.CreateIndex(
                name: "IX_attendance_adjustments_by_emp",
                table: "attendance_adjustments",
                column: "by_emp");

            migrationBuilder.CreateIndex(
                name: "IX_attendance_adjustments_user_id_work_date",
                table: "attendance_adjustments",
                columns: new[] { "user_id", "work_date" });

            migrationBuilder.CreateIndex(
                name: "IX_data_edits_by_emp",
                table: "data_edits",
                column: "by_emp");

            migrationBuilder.CreateIndex(
                name: "IX_data_edits_table_name_at",
                table: "data_edits",
                columns: new[] { "table_name", "at" });

            migrationBuilder.CreateIndex(
                name: "IX_employee_history_by_emp",
                table: "employee_history",
                column: "by_emp");

            migrationBuilder.CreateIndex(
                name: "IX_employee_history_user_id",
                table: "employee_history",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_employee_pauses_created_by",
                table: "employee_pauses",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_employee_pauses_user_id",
                table: "employee_pauses",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_employee_profiles_code",
                table: "employee_profiles",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_employee_profiles_manager_user_id",
                table: "employee_profiles",
                column: "manager_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_group_feed_by_emp",
                table: "group_feed",
                column: "by_emp");

            migrationBuilder.CreateIndex(
                name: "IX_group_users_user_id",
                table: "group_users",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_approver_id",
                table: "leave_requests",
                column: "approver_id");

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_created_by",
                table: "leave_requests",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_decided_by",
                table: "leave_requests",
                column: "decided_by");

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_type_code",
                table: "leave_requests",
                column: "type_code");

            migrationBuilder.CreateIndex(
                name: "IX_leave_requests_user_id_from_date",
                table: "leave_requests",
                columns: new[] { "user_id", "from_date" });

            migrationBuilder.CreateIndex(
                name: "IX_members_project_id_user_id_role_id",
                table: "members",
                columns: new[] { "project_id", "user_id", "role_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_members_role_id",
                table: "members",
                column: "role_id");

            migrationBuilder.CreateIndex(
                name: "IX_members_user_id",
                table: "members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_month_close_history_by_emp",
                table: "month_close_history",
                column: "by_emp");

            migrationBuilder.CreateIndex(
                name: "IX_month_close_history_user_id",
                table: "month_close_history",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_month_close_rows_user_id",
                table: "month_close_rows",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_month_closes_closed_by",
                table: "month_closes",
                column: "closed_by");

            migrationBuilder.CreateIndex(
                name: "IX_month_reopens_by_emp",
                table: "month_reopens",
                column: "by_emp");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_by_emp",
                table: "notifications",
                column: "by_emp");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_to_emp_read_at",
                table: "notifications",
                columns: new[] { "to_emp", "read_at" });

            migrationBuilder.CreateIndex(
                name: "IX_ot_feed_by_emp",
                table: "ot_feed",
                column: "by_emp");

            migrationBuilder.CreateIndex(
                name: "IX_ot_requests_approver_id",
                table: "ot_requests",
                column: "approver_id");

            migrationBuilder.CreateIndex(
                name: "IX_ot_requests_decided_by",
                table: "ot_requests",
                column: "decided_by");

            migrationBuilder.CreateIndex(
                name: "IX_ot_requests_project_id",
                table: "ot_requests",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_projects_identifier",
                table: "projects",
                column: "identifier",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_projects_manager_id",
                table: "projects",
                column: "manager_id");

            migrationBuilder.CreateIndex(
                name: "IX_projects_parent_id",
                table: "projects",
                column: "parent_id");

            migrationBuilder.CreateIndex(
                name: "IX_roles_name",
                table: "roles",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_task_assignees_user_id",
                table: "task_assignees",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_tasks_project_id",
                table: "tasks",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_time_allocations_project_id",
                table: "time_allocations",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_time_allocations_user_id_work_date",
                table: "time_allocations",
                columns: new[] { "user_id", "work_date" });

            migrationBuilder.CreateIndex(
                name: "IX_users_login_normalized",
                table: "users",
                column: "login_normalized",
                unique: true,
                filter: "[login_normalized] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_users_mail_normalized",
                table: "users",
                column: "mail_normalized",
                unique: true,
                filter: "[mail_normalized] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_members_project_profiles_project_id",
                table: "members",
                column: "project_id",
                principalTable: "project_profiles",
                principalColumn: "project_id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ot_requests_project_profiles_project_id",
                table: "ot_requests",
                column: "project_id",
                principalTable: "project_profiles",
                principalColumn: "project_id");

            migrationBuilder.AddForeignKey(
                name: "FK_project_profiles_projects_project_id",
                table: "project_profiles",
                column: "project_id",
                principalTable: "projects",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
            // Not expressible on a split table in the EF model (see AppDbContext.OnConfiguring).
            migrationBuilder.Sql("ALTER TABLE [project_profiles] ADD CONSTRAINT [ck_project_profiles_status] CHECK (status in ('active','hold','done'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_projects_employee_profiles_manager_id",
                table: "projects");

            migrationBuilder.DropForeignKey(
                name: "FK_projects_project_profiles_parent_id",
                table: "projects");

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
                name: "attendance_adjustments");

            migrationBuilder.DropTable(
                name: "company_settings");

            migrationBuilder.DropTable(
                name: "data_edits");

            migrationBuilder.DropTable(
                name: "employee_history");

            migrationBuilder.DropTable(
                name: "employee_pauses");

            migrationBuilder.DropTable(
                name: "group_feed");

            migrationBuilder.DropTable(
                name: "group_users");

            migrationBuilder.DropTable(
                name: "members");

            migrationBuilder.DropTable(
                name: "month_close_history");

            migrationBuilder.DropTable(
                name: "month_close_rows");

            migrationBuilder.DropTable(
                name: "month_reopens");

            migrationBuilder.DropTable(
                name: "month_submissions");

            migrationBuilder.DropTable(
                name: "notifications");

            migrationBuilder.DropTable(
                name: "ot_feed");

            migrationBuilder.DropTable(
                name: "ot_requests");

            migrationBuilder.DropTable(
                name: "owners");

            migrationBuilder.DropTable(
                name: "task_assignees");

            migrationBuilder.DropTable(
                name: "time_allocations");

            migrationBuilder.DropTable(
                name: "AspNetRoles");

            migrationBuilder.DropTable(
                name: "AspNetUsers");

            migrationBuilder.DropTable(
                name: "roles");

            migrationBuilder.DropTable(
                name: "month_closes");

            migrationBuilder.DropTable(
                name: "tasks");

            migrationBuilder.DropTable(
                name: "attendance");

            migrationBuilder.DropTable(
                name: "leave_requests");

            migrationBuilder.DropTable(
                name: "leave_types");

            migrationBuilder.DropTable(
                name: "employee_profiles");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropTable(
                name: "project_profiles");

            migrationBuilder.DropTable(
                name: "projects");
        }
    }
}
