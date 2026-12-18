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
    /// <summary>Added (not in the ERD): last successful sign in, shown in tab Tài khoản.</summary>
    public DateTimeOffset? LastLoginAt { get; set; }
    /// <summary>account_logins.user_id → users.id.</summary>
    public int? UserId { get; set; }
}

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<Owner> Owners => Set<Owner>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<EmployeePause> EmployeePauses => Set<EmployeePause>();
    public DbSet<Role> MemberRoles => Set<Role>();
    public DbSet<GroupUser> GroupUsers => Set<GroupUser>();
    public DbSet<EmployeeHistory> EmployeeHistory => Set<EmployeeHistory>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskAssignee> TaskAssignees => Set<TaskAssignee>();
    public DbSet<Attendance> Attendance => Set<Attendance>();
    public DbSet<AttendanceAdjustment> AttendanceAdjustments => Set<AttendanceAdjustment>();
    public DbSet<TimeAllocation> TimeAllocations => Set<TimeAllocation>();
    public DbSet<OtRequest> OtRequests => Set<OtRequest>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<GroupFeed> GroupFeed => Set<GroupFeed>();
    public DbSet<DataEdit> DataEdits => Set<DataEdit>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OtFeed> OtFeed => Set<OtFeed>();
    public DbSet<MonthSubmission> MonthSubmissions => Set<MonthSubmission>();
    public DbSet<MonthClose> MonthCloses => Set<MonthClose>();
    public DbSet<MonthCloseRow> MonthCloseRows => Set<MonthCloseRow>();
    public DbSet<MonthCloseHistory> MonthCloseHistory => Set<MonthCloseHistory>();
    public DbSet<MonthReopen> MonthReopens => Set<MonthReopen>();

    public static readonly string[] ErdTables =
    [
        "company_settings", "leave_types", "owners", "users", "employee_profiles", "employee_pauses",
        "employee_history", "projects", "project_profiles", "members", "roles", "group_users", "tasks", "attendance", "attendance_adjustments", "time_allocations",
        "ot_requests", "leave_requests", "group_feed", "notifications", "ot_feed", "month_submissions",
        "month_closes", "month_close_rows", "month_close_history", "month_reopens",
        "task_assignees",
    ];

    protected override void OnConfiguring(DbContextOptionsBuilder o) =>
        // employee_profiles.manager_user_id → users.id is added by SQL in the Init migration (EF cannot map an FK on a split table).
        o.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.ForeignKeyPropertiesMappedToUnrelatedTables));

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
            Json(e.Property(x => x.HolidayNames));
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

        b.Entity<AppUser>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("[user_id] IS NOT NULL");
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.UserId).HasColumnName("user_id");
        });

        b.Entity<Employee>(e =>
        {
            e.ToTable("users");
            e.Ignore(x => x.Name);
            e.Property(x => x.IsAdmin).HasColumnName("admin").HasConversion<int>();
            e.Property(x => x.Email).HasColumnName("mail");
            foreach (var p in new[] { "Firstname", "Lastname", "Login", "LoginNormalized", "Email", "MailNormalized" }) e.Property(p).HasMaxLength(256);
            e.Property(x => x.SecurityStamp).HasMaxLength(64);
            e.Property(x => x.Type).HasMaxLength(255);
            e.Property(x => x.HashedPassword).HasMaxLength(128);
            e.Property(x => x.Salt).HasMaxLength(64);
            e.Property(x => x.PasswordType).HasMaxLength(255);
            e.Property(x => x.Status).HasDefaultValue(UserStatus.Active);
            e.HasIndex(x => x.LoginNormalized).IsUnique().HasFilter("[login_normalized] IS NOT NULL");
            e.HasIndex(x => x.MailNormalized).IsUnique().HasFilter("[mail_normalized] IS NOT NULL");
            e.SplitToTable("employee_profiles", t =>
            {
                t.Property(x => x.Id).HasColumnName("user_id");
                t.Property(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(20);
                t.Property(x => x.Phone);
            e.Property(x => x.Phone).HasMaxLength(32);
                t.Property(x => x.Dob);
                t.Property(x => x.Dept);
            e.Property(x => x.Dept).HasMaxLength(128);
                t.Property(x => x.JobTitle);
            e.Property(x => x.JobTitle).HasMaxLength(128);
                t.Property(x => x.ManagerId).HasColumnName("manager_user_id");
                t.Property(x => x.IsGm);
                t.Property(x => x.IsPm);
                t.Property(x => x.DefaultWork);
            e.Property(x => x.DefaultWork).HasMaxLength(64);
                t.Property(x => x.JoinDate);
                t.Property(x => x.ContractType);
            e.Property(x => x.ContractType).HasMaxLength(64);
                t.Property(x => x.ContractSigned);
                t.Property(x => x.ContractEnd);
                t.Property(x => x.Sort);
                t.Property(x => x.CreatedAt);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
                t.Property(x => x.LeftOn);
                t.Property(x => x.LeftKind);
            e.Property(x => x.LeftKind).HasMaxLength(64);
                t.Property(x => x.LeftReason);
                t.Property(x => x.DeletedAt);
                t.Property(x => x.DeletedBy);
            });
            e.HasIndex(x => x.Code).IsUnique();
            e.HasOne(x => x.Manager).WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.NoAction);
            e.HasMany(x => x.Pauses).WithOne().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Role>(e =>
        {
            e.ToTable("roles");
            e.Property(x => x.Name).HasMaxLength(256);
            e.Property(x => x.Type).HasMaxLength(30);
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
            e.HasData(new Role { Id = AppRoles.ProjectManager, Builtin = 1, Name = AppRoles.ProjectManagerName, Position = 1,
                Type = "ProjectRole", CreatedAt = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.FromHours(7)) });
        });
        b.Entity<GroupUser>(e =>
        {
            e.ToTable("group_users");
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<EmployeePause>(e =>
        {
            e.ToTable("employee_pauses");
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.NoAction);
        });
        b.Entity<EmployeeHistory>(e =>
        {
            e.ToTable("employee_history");
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.ByEmp).OnDelete(DeleteBehavior.NoAction);
            e.Property(x => x.At).HasDefaultValueSql("sysdatetimeoffset()");
        });

        b.Entity<Project>(e =>
        {
            e.ToTable("projects");
            e.Property(x => x.Code).HasColumnName("identifier").HasMaxLength(255);
            e.Property(x => x.Name).HasMaxLength(255);
            e.Property(x => x.WorkspaceType).HasMaxLength(255);
            e.Property(x => x.ProgressMode).HasMaxLength(20);
            foreach (var p in new[] { "Description", "EnabledModules", "EnabledTypes", "Settings", "StatusExplanation" })
                e.Property(p).HasColumnType("nvarchar(max)");
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.NoAction);
            e.SplitToTable("project_profiles", t =>
            {
                t.Property(x => x.Id).HasColumnName("project_id");
                t.Property(x => x.Client);
            e.Property(x => x.Client).HasMaxLength(256);
                t.Property(x => x.Budget);
            e.Property(x => x.Budget).HasPrecision(18, 2);
                t.Property(x => x.Status);
            e.Property(x => x.Status).HasMaxLength(20);
            });
            e.HasMany(x => x.Members).WithOne().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Member>(e =>
        {
            e.ToTable("members");
            e.Property(x => x.EntityType).HasMaxLength(255);
            e.Property(x => x.CreatedAt).HasDefaultValueSql("sysdatetimeoffset()");
            e.HasIndex(x => new { x.ProjectId, x.UserId, x.RoleId }).IsUnique();
            e.HasOne<Employee>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Role>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.NoAction);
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
            e.ToTable("attendance", t => t.HasCheckConstraint("ck_attendance_leave_part", "leave_part in ('full','am','pm','half','hours')"));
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
                t.HasCheckConstraint("ck_leave_part", "part in ('full','am','pm','hours')");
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
        // Actor columns (who did it) → users.id, no cascade.
        Actor<GroupFeed>(b, x => x.ByEmp); Actor<Notification>(b, x => x.ByEmp); Actor<Notification>(b, x => x.ToEmp);
        Actor<OtFeed>(b, x => x.ByEmp); Actor<DataEdit>(b, x => x.ByEmp); Actor<MonthClose>(b, x => x.ClosedBy);
        Actor<MonthCloseHistory>(b, x => x.ByEmp); Actor<MonthCloseHistory>(b, x => x.EmployeeId); Actor<MonthReopen>(b, x => x.ByEmp);
        Actor<AttendanceAdjustment>(b, x => x.ByEmp); Actor<Attendance>(b, x => x.UpdatedBy);
        Actor<OtRequest>(b, x => x.DecidedBy); Actor<LeaveRequest>(b, x => x.CreatedBy); Actor<LeaveRequest>(b, x => x.DecidedBy);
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
                if (p.GetColumnName() is { } cn && cn != p.Name) continue; // explicit HasColumnName
                p.SetColumnName(p.Name == "EmployeeId" ? "user_id" : Snake(p.Name));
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

    private static void Actor<T>(ModelBuilder b, System.Linq.Expressions.Expression<Func<T, object?>> fk) where T : class =>
        b.Entity<T>().HasOne<Employee>().WithMany().HasForeignKey(fk).OnDelete(DeleteBehavior.NoAction);

    /// <summary>users.login / *_normalized follow the email; projects.manager_id stays the first PM.</summary>
    private void Normalize()
    {
        foreach (var en in ChangeTracker.Entries<Employee>())
        {
            if (en.State is not (EntityState.Added or EntityState.Modified)) continue;
            var u = en.Entity;
            var mail = string.IsNullOrWhiteSpace(u.Email) ? null : u.Email.Trim();
            u.Email = mail;
            u.Login = mail;
            u.LoginNormalized = mail?.ToLowerInvariant();
            u.MailNormalized = mail?.ToLowerInvariant();
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) { Normalize(); return base.SaveChanges(acceptAllChangesOnSuccess); }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        Normalize();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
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
