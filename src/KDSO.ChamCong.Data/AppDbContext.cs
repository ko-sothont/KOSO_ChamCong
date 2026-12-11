using System.Text;
using System.Text.Json;
using KDSO.ChamCong.Core.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KDSO.ChamCong.Data;

public class AppUser : IdentityUser<Guid>
{
    public string? ActivationCodeHash { get; set; }
    public DateTimeOffset? ActivationExpires { get; set; }
}

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<Owner> Owners => Set<Owner>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeePause> EmployeePauses => Set<EmployeePause>();
    public DbSet<EmployeeExit> EmployeeExits => Set<EmployeeExit>();
    public DbSet<EmployeeHistory> EmployeeHistory => Set<EmployeeHistory>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectManager> ProjectManagers => Set<ProjectManager>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskAssignee> TaskAssignees => Set<TaskAssignee>();
    public DbSet<Attendance> Attendance => Set<Attendance>();
    public DbSet<AttendanceAdjustment> AttendanceAdjustments => Set<AttendanceAdjustment>();
    public DbSet<TimeAllocation> TimeAllocations => Set<TimeAllocation>();
    public DbSet<OtRequest> OtRequests => Set<OtRequest>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<GroupFeed> GroupFeed => Set<GroupFeed>();
    public DbSet<DataEdit> DataEdits => Set<DataEdit>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OtFeed> OtFeed => Set<OtFeed>();
    public DbSet<MonthSubmission> MonthSubmissions => Set<MonthSubmission>();
    public DbSet<MonthClose> MonthCloses => Set<MonthClose>();
    public DbSet<MonthCloseRow> MonthCloseRows => Set<MonthCloseRow>();
    public DbSet<MonthCloseHistory> MonthCloseHistory => Set<MonthCloseHistory>();
    public DbSet<MonthReopen> MonthReopens => Set<MonthReopen>();

    public static readonly string[] ErdTables =
    [
        "company_settings", "leave_types", "owners", "employees", "employee_pauses", "employee_exits",
        "employee_history", "projects", "tasks", "attendance", "attendance_adjustments", "time_allocations",
        "ot_requests", "leave_requests", "group_feed", "notifications", "ot_feed", "month_submissions",
        "month_closes", "month_close_rows", "month_close_history", "month_reopens",
        "project_managers", "task_assignees",
    ];

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<CompanySettings>(e =>
        {
            e.ToTable("company_settings", t => t.HasCheckConstraint("ck_company_settings_id", "id = 1"));
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.SaturdayMode).HasMaxLength(10);
            e.Property(x => x.AnnualLeaveDays).HasPrecision(6, 2);
            Json(e.Property(x => x.OtRatesDay));
            Json(e.Property(x => x.OtRatesNight));
            Json(e.Property(x => x.Categories));
            Json(e.Property(x => x.JobTitles));
            Json(e.Property(x => x.Holidays));
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("sysdatetimeoffset()");
        });

        b.Entity<LeaveType>(e =>
        {
            e.ToTable("leave_types");
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(10);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Symbol).HasMaxLength(10);
            e.Property(x => x.MaxDays).HasPrecision(6, 2);
        });

        b.Entity<Owner>(e => { e.ToTable("owners"); e.HasKey(x => x.Email); e.Property(x => x.Email).HasMaxLength(256); });

        b.Entity<Employee>(e =>
        {
            e.ToTable("employees");
            e.Property(x => x.Id).HasMaxLength(20);
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasIndex(x => x.Email).IsUnique().HasFilter("[email] IS NOT NULL");
            e.HasIndex(x => x.AuthUserId).IsUnique().HasFilter("[auth_user_id] IS NOT NULL");
            e.HasOne(x => x.Manager).WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Exit).WithOne().HasForeignKey<EmployeeExit>(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Pauses).WithOne().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<EmployeePause>(e => { e.ToTable("employee_pauses"); e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()"); });
        b.Entity<EmployeeExit>(e => { e.ToTable("employee_exits"); e.HasKey(x => x.EmployeeId); e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()"); });
        b.Entity<EmployeeHistory>(e =>
        {
            e.ToTable("employee_history");
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()");
        });

        b.Entity<Project>(e =>
        {
            e.ToTable("projects", t => t.HasCheckConstraint("ck_projects_status", "status in ('active','hold','done')"));
            e.Property(x => x.Id).HasMaxLength(20);
            e.Property(x => x.Budget).HasPrecision(18, 2);
            e.HasMany(x => x.Managers).WithOne().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<ProjectManager>(e =>
        {
            e.ToTable("project_managers");
            e.HasKey(x => new { x.ProjectId, x.EmployeeId });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<TaskItem>(e =>
        {
            e.ToTable("tasks");
            e.Property(x => x.Id).HasMaxLength(20);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.EstHours).HasPrecision(8, 2);
            Json(e.Property(x => x.Tags));
            e.HasMany(x => x.Assignees).WithOne().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<TaskAssignee>(e =>
        {
            e.ToTable("task_assignees");
            e.HasKey(x => new { x.TaskId, x.EmployeeId });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Attendance>(e =>
        {
            e.ToTable("attendance", t => t.HasCheckConstraint("ck_attendance_leave_part", "leave_part in ('full','am','pm','half')"));
            e.HasKey(x => new { x.EmployeeId, x.WorkDate });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<LeaveRequest>().WithMany().HasForeignKey(x => x.LeaveId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne(x => x.Ot).WithOne().HasForeignKey<OtRequest>(x => new { x.EmployeeId, x.WorkDate }).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.WorkDate);
            e.Property(x => x.UpdatedAt).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<AttendanceAdjustment>(e =>
        {
            e.ToTable("attendance_adjustments", t => t.HasCheckConstraint("ck_adj_kind", "kind in ('edit','proxy')"));
            e.HasOne<Attendance>().WithMany().HasForeignKey(x => new { x.EmployeeId, x.WorkDate }).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.EmployeeId, x.WorkDate });
            e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<TimeAllocation>(e =>
        {
            e.ToTable("time_allocations", t => t.HasCheckConstraint("ck_alloc_hours", "hours >= 0"));
            e.HasOne<Attendance>().WithMany().HasForeignKey(x => new { x.EmployeeId, x.WorkDate }).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Hours).HasPrecision(6, 2);
        });
        b.Entity<OtRequest>(e =>
        {
            e.ToTable("ot_requests", t =>
            {
                t.HasCheckConstraint("ck_ot_status", "status in ('wait','ok','no')");
                t.HasCheckConstraint("ck_ot_pay_mode", "pay_mode in ('pay','bank')");
            });
            e.HasKey(x => new { x.EmployeeId, x.WorkDate });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.ApproverId).OnDelete(DeleteBehavior.NoAction);
            e.Property(x => x.RequestedAt).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<LeaveRequest>(e =>
        {
            e.ToTable("leave_requests", t =>
            {
                t.HasCheckConstraint("ck_leave_part", "part in ('full','am','pm')");
                t.HasCheckConstraint("ck_leave_status", "status in ('wait','ok','no','revoked')");
            });
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<LeaveType>().WithMany().HasForeignKey(x => x.TypeCode).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.ApproverId).OnDelete(DeleteBehavior.NoAction);
            e.Property(x => x.Days).HasPrecision(6, 2);
            e.HasIndex(x => new { x.EmployeeId, x.FromDate });
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
        });

        b.Entity<GroupFeed>(e => { e.ToTable("group_feed"); e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()"); });
        b.Entity<ApiToken>(e =>
        {
            e.ToTable("api_tokens");
            e.Property(x => x.EmployeeId).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Prefix).HasMaxLength(16);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.EmployeeId);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<DataEdit>(e =>
        {
            e.ToTable("data_edits");
            e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()");
            e.Property(x => x.TableName).HasMaxLength(64);
            e.Property(x => x.RowKey).HasMaxLength(400);
            e.Property(x => x.Action).HasMaxLength(10);
            e.Property(x => x.Changes).HasColumnType("nvarchar(max)");
            e.HasIndex(x => new { x.TableName, x.At });
            e.ToTable(t => t.HasCheckConstraint("ck_data_edits_action", "action in ('insert','update','delete')"));
        });
        b.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasIndex(x => new { x.ToEmp, x.ReadAt });
            e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<OtFeed>(e => { e.ToTable("ot_feed"); e.Property(x => x.Ym).HasColumnType("char(7)"); e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()"); });
        b.Entity<MonthSubmission>(e =>
        {
            e.ToTable("month_submissions");
            e.HasKey(x => new { x.EmployeeId, x.Ym });
            e.Property(x => x.Ym).HasColumnType("char(7)");
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.SubmittedAt).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<MonthClose>(e =>
        {
            e.ToTable("month_closes");
            e.HasKey(x => x.Ym);
            e.Property(x => x.Ym).HasColumnType("char(7)");
            e.Property(x => x.ClosedAt).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<MonthCloseRow>(e =>
        {
            e.ToTable("month_close_rows");
            e.HasKey(x => new { x.Ym, x.EmployeeId });
            e.Property(x => x.Ym).HasColumnType("char(7)");
            e.HasOne<MonthClose>().WithMany().HasForeignKey(x => x.Ym).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<MonthCloseHistory>(e =>
        {
            e.ToTable("month_close_history");
            e.Property(x => x.Ym).HasColumnType("char(7)");
            e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()");
        });
        b.Entity<MonthReopen>(e =>
        {
            e.ToTable("month_reopens");
            e.HasKey(x => new { x.EmployeeId, x.Ym });
            e.Property(x => x.Ym).HasColumnType("char(7)");
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()");
        });

        // Column names: snake_case of the property; DateTime = SQL date; string ids short.
        foreach (var et in b.Model.GetEntityTypes())
        {
            if (et.ClrType.Namespace != typeof(Employee).Namespace) continue;
            foreach (var p in et.GetProperties())
            {
                p.SetColumnName(Snake(p.Name));
                var t = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
                if (t == typeof(DateTime)) p.SetColumnType("date");
                if (p.ClrType == typeof(string) && p.GetMaxLength() == null && p.GetColumnType() == null)
                {
                    if (p.Name.EndsWith("Id") || p.Name is "ByEmp" or "ToEmp" or "UpdatedBy" or "CreatedBy" or "ClosedBy"
                        or "DecidedBy" or "Status" or "Kind" or "Part" or "LeavePart" or "PayMode" or "TypeCode" or "DecidedAs")
                        p.SetMaxLength(p.Name == "DecidedAs" ? 100 : 20);
                }
            }
        }
        // Keys referencing ids need identical lengths.
        foreach (var et in b.Model.GetEntityTypes())
            foreach (var fk in et.GetForeignKeys())
                for (var i = 0; i < fk.Properties.Count; i++)
                {
                    var pk = fk.PrincipalKey.Properties[i];
                    if (pk.ClrType == typeof(string)) fk.Properties[i].SetMaxLength(pk.GetMaxLength());
                }
    }

    private static readonly JsonSerializerOptions JsonOpts = new();

    private static void Json<T>(PropertyBuilder<List<T>> p)
    {
        p.HasConversion(
                v => JsonSerializer.Serialize(v, JsonOpts),
                v => string.IsNullOrEmpty(v) ? new List<T>() : JsonSerializer.Deserialize<List<T>>(v, JsonOpts) ?? new List<T>(),
                new ValueComparer<List<T>>(
                    (a, c) => JsonSerializer.Serialize(a, JsonOpts) == JsonSerializer.Serialize(c, JsonOpts),
                    v => JsonSerializer.Serialize(v, JsonOpts).GetHashCode(),
                    v => JsonSerializer.Deserialize<List<T>>(JsonSerializer.Serialize(v, JsonOpts), JsonOpts)!))
            .HasColumnType("nvarchar(max)");
    }

    public static string Snake(string name)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0) sb.Append('_');
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }
}
