using System;
using System.Collections.Generic;
using System.Linq;
using KDSO.ChamCong.Core.Entities;

namespace KDSO.ChamCong.Core.Rules;

/// <summary>
/// Project / task visibility (reference myProj, seeP, seeT, mates).
/// Built once per request from the projects, tasks and work references (allocations, OT requests) of the database.
/// </summary>
public sealed class ProjectScope
{
    private readonly Func<int, bool> _vis;

    public ProjectScope(bool full, int? me, IEnumerable<int> myProjects, Func<int, bool> vis, IEnumerable<int>? mates = null)
    {
        Full = full;
        Me = me;
        MyProjects = new HashSet<int>(myProjects);
        _vis = vis;
        Mates = new HashSet<int>(mates ?? Enumerable.Empty<int>());
    }

    /// <summary>Reference FULL(): admin or senior.</summary>
    public bool Full { get; }
    public int? Me { get; }
    /// <summary>Reference myProj(): projects I manage, have a task in, allocated hours to or asked OT for.</summary>
    public ISet<int> MyProjects { get; }
    /// <summary>Reference mates(): people working in my projects.</summary>
    public ISet<int> Mates { get; }

    public bool Vis(int empId) => _vis(empId);

    /// <summary>Reference seeP.</summary>
    public bool SeeProject(int? projectId) => Full || projectId != null && MyProjects.Contains(projectId.Value);

    /// <summary>Reference seeT: FULL, or one assignee is visible to me, or the task's project is mine.</summary>
    public bool SeeTask(int? projectId, IEnumerable<int> assignees) =>
        Full || Me != null && (assignees.Any(_vis) || projectId != null && MyProjects.Contains(projectId.Value));

    public bool SeeTask(TaskItem t) => SeeTask(t.ProjectId, t.Assignees.Select(a => a.EmployeeId));

    /// <summary>Reference myProj(id).</summary>
    public static HashSet<int> MyProjectsOf(int? me,
        IEnumerable<(int Project, IEnumerable<int> Managers)> projects,
        IEnumerable<(int? Project, IEnumerable<int> Assignees)> tasks,
        IEnumerable<(int Emp, int? Project)> workRefs)
    {
        var s = new HashSet<int>();
        if (me == null) return s;
        foreach (var p in projects) if (p.Managers.Contains(me.Value)) s.Add(p.Project);
        foreach (var t in tasks) if (t.Project != null && t.Assignees.Contains(me.Value)) s.Add(t.Project.Value);
        foreach (var w in workRefs) if (w.Emp == me && w.Project != null) s.Add(w.Project.Value);
        return s;
    }

    /// <summary>Reference mates(): managers and assignees of my projects, and people who allocated hours to them.</summary>
    public static HashSet<int> MatesOf(ISet<int> mine,
        IEnumerable<(int Project, IEnumerable<int> Managers)> projects,
        IEnumerable<(int? Project, IEnumerable<int> Assignees)> tasks,
        IEnumerable<(int Emp, int? Project)> allocations)
    {
        var m = new HashSet<int>();
        foreach (var p in projects) if (mine.Contains(p.Project)) foreach (var e in p.Managers) m.Add(e);
        foreach (var t in tasks) if (t.Project != null && mine.Contains(t.Project.Value)) foreach (var e in t.Assignees) m.Add(e);
        foreach (var a in allocations) if (a.Project != null && mine.Contains(a.Project.Value)) m.Add(a.Emp);
        return m;
    }
}

/// <summary>Time allocation rules of the edit dialog (reference wh, q4, keepT, alTot, alUpd, defA).</summary>
public static class AllocationRules
{
    /// <summary>Reference q4: round to a quarter hour (Math.round, half up).</summary>
    public static decimal Q4(decimal x) => Math.Floor(x * 4 + 0.5m) / 4;

    /// <summary>Reference wh: worked hours of a day = q4((mins + ot) / 60) of calc.</summary>
    public static decimal WorkedHours(DayInput? r, DateTime day, RuleContext ctx)
    {
        var c = AttendanceRules.Calc(r, day, ctx);
        return c == null ? 0 : Q4((c.Mins + c.Ot) / 60m);
    }

    /// <summary>Reference keepT: times (and allocation) are kept when working, half-day leave or business trip.</summary>
    public static bool KeepTimes(string? status, string? leavePart) =>
        string.IsNullOrEmpty(status) || leavePart is "am" or "pm" or "half" or "hours" || status == "CT";

    /// <summary>
    /// Reference alTot = keepT ? wh(edRec) : 0. edRec carries only status, half day and times (no OT request),
    /// so OT minutes are not part of the total to allocate.
    /// </summary>
    public static decimal Total(string? status, decimal leaveFraction, string? halfPart, TimeSpan? @in, TimeSpan? @out, DateTime day, RuleContext ctx)
    {
        if (!KeepTimes(status, halfPart)) return 0;
        var r = new DayInput { Status = string.IsNullOrEmpty(status) ? null : status, LeaveFraction = leaveFraction, HalfPart = halfPart, In = @in, Out = @out };
        return WorkedHours(r, day, ctx);
    }

    /// <summary>Rule "tổng phân bổ = giờ làm" (reference alUpd marks the sum red when |sum − total| &gt; 0.01).</summary>
    public static bool Matches(IEnumerable<decimal> hours, decimal total) => Math.Abs(hours.Sum() - total) <= 0.01m;

    /// <summary>
    /// Reference alUpd: when there is exactly one row and it still equals the previous total, it follows the new total.
    /// Returns the new value of that single row, or null when nothing changes.
    /// </summary>
    public static decimal? FollowSingle(IReadOnlyList<decimal> rows, decimal? previousTotal, decimal total) =>
        rows.Count == 1 && previousTotal != null && Math.Abs(rows[0] - previousTotal.Value) < 0.01m && total != previousTotal
            ? total : null;

    /// <summary>Reference wparse on employee.work ('p:DA001' | 't:T1' | 'c:...'): the project of the default work.</summary>
    public static string? DefaultProject(string? work) =>
        work != null && work.StartsWith("p:", StringComparison.Ordinal) && work.Length > 2 ? work.Substring(2) : null;

    /// <summary>Reference defA: one row with the employee's default work, category and the given hours.</summary>
    /// <param name="projectIdOf">Project code (DA001) → projects.id.</param>
    public static TimeAllocation Default(Employee e, IReadOnlyList<string> categories, decimal hours, Func<string, int?> projectIdOf) => new()
    {
        EmployeeId = e.Id,
        ProjectId = DefaultProject(e.DefaultWork) is { } code ? projectIdOf(code) : null,
        Category = categories.Count > 0 ? categories[0] : null,
        Hours = hours,
    };
}

/// <summary>Kanban helpers (reference STG, PST, od, sortT, dueTxt, dueC, setStage, pcol, ini).</summary>
public static class TaskRules
{
    public static readonly string[] Stages = ["Cần làm", "Đang làm", "Chờ kiểm tra", "Hoàn thành"];
    public static readonly string[] Priorities = ["Bình thường", "Quan trọng ★", "Khẩn cấp ★★"];
    public static readonly IReadOnlyDictionary<string, string> ProjectStatus = new Dictionary<string, string>
    {
        ["active"] = "Đang thực hiện", ["hold"] = "Tạm dừng", ["done"] = "Hoàn thành",
    };

    /// <summary>Reference od: overdue.</summary>
    public static bool Overdue(TaskItem t, DateTime today) => t.Due != null && t.Due.Value.Date < today && t.Stage < 3;

    /// <summary>Reference sortT: priority desc, then due asc (no due last).</summary>
    public static int Compare(TaskItem a, TaskItem b)
    {
        var p = (b.Priority ?? 0) - (a.Priority ?? 0);
        if (p != 0) return p;
        var da = a.Due ?? DateTime.MaxValue;
        var db = b.Due ?? DateTime.MaxValue;
        return da.CompareTo(db);
    }

    public static DateTime Soon(DateTime today) => today.AddDays(3);

    /// <summary>Reference dueTxt.</summary>
    public static string DueText(TaskItem t, DateTime today) =>
        t.Due is { } d ? (Overdue(t, today) ? "Trễ · " : "") + Fmt.Dm(d) : "";

    /// <summary>Reference dueC: 'late' | 'soon' | ''.</summary>
    public static string DueClass(TaskItem t, DateTime today) =>
        Overdue(t, today) ? "late" : t.Stage < 3 && t.Due != null && t.Due.Value.Date <= Soon(today) ? "soon" : "";

    /// <summary>Reference setStage: done date set when moved to Hoàn thành, cleared otherwise.</summary>
    public static void SetStage(TaskItem t, int stage, DateTime today)
    {
        t.Stage = stage;
        t.DoneAt = stage == 3 ? today : null;
    }

    private static readonly string[] Pal = ["#2740a8", "#c8202f", "#0f8a7e", "#a86b00", "#7b3fb0", "#c2410c", "#256f3a", "#9d174d"];

    /// <summary>Reference hsh + pcol: stable colour of a project / person id.</summary>
    public static string Color(string? id)
    {
        if (string.IsNullOrEmpty(id)) return "#7d8a93";
        uint a = 7;
        foreach (var c in id!) a = unchecked(a * 31 + c);
        return Pal[a % Pal.Length];
    }

    /// <summary>Reference ini: initials from the last two words.</summary>
    public static string Initials(string? name)
    {
        var w = (string.IsNullOrWhiteSpace(name) ? "?" : name!.Trim()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return ((w.Length > 1 ? w[w.Length - 2].Substring(0, 1) : "") + w[w.Length - 1].Substring(0, 1)).ToUpperInvariant();
    }
}

/// <summary>One checklist item (reference cl: {x, d}).</summary>
public sealed class ChecklistItem
{
    public string X { get; set; } = "";
    public bool D { get; set; }
}
