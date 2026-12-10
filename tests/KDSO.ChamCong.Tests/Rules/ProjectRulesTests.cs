using KDSO.ChamCong.Core.Entities;
using KDSO.ChamCong.Core.Rules;
using KDSO.ChamCong.Data.Seed;

namespace KDSO.ChamCong.Tests.Rules;

/// <summary>Reference myProj / seeP / seeT / mates and the allocation rule "tổng phân bổ = giờ làm".</summary>
public class ProjectRulesTests
{
    // Org: NV002 (PM, no manager) manages NV003 and NV004. NV005 is in another team.
    private static readonly Dictionary<string, string?> Mgr = new()
    {
        ["NV001"] = null, ["NV002"] = null, ["NV003"] = "NV002", ["NV004"] = "NV002", ["NV005"] = null,
    };

    private static bool Vis(string me, string target)
    {
        if (target == me) return true;
        var m = Mgr.GetValueOrDefault(target);
        while (m != null) { if (m == me) return true; m = Mgr.GetValueOrDefault(m); }
        return false;
    }

    private static readonly (string, IEnumerable<string>)[] Projects =
    [
        ("DA001", ["NV002"]),
        ("DA002", []),
        ("DA003", ["NV005"]),
    ];

    private static readonly (string?, IEnumerable<string>)[] Tasks =
    [
        ("DA002", ["NV003"]),
        ("DA003", ["NV005"]),
        (null, ["NV004"]),
    ];

    private static readonly (string, string?)[] Allocs = [("NV004", "DA003"), ("NV005", "DA003")];

    private static ProjectScope Scope(string? me, bool full = false, (string, string?)[]? extraRefs = null)
    {
        var refs = Allocs.Concat(extraRefs ?? []).ToList();
        var mine = ProjectScope.MyProjectsOf(me, Projects, Tasks, refs);
        return new ProjectScope(full, me, mine, t => full || me != null && Vis(me, t), ProjectScope.MatesOf(mine, Projects, Tasks, Allocs));
    }

    private static TaskItem Task(string? project, params string[] who) => new()
    {
        Id = "T1", ProjectId = project, Assignees = who.Select(w => new TaskAssignee { TaskId = "T1", EmployeeId = w }).ToList(),
    };

    [Fact]
    public void MyProjects_come_from_pm_tasks_allocations_and_ot()
    {
        Assert.Equal(["DA001"], Scope("NV002").MyProjects.OrderBy(x => x));
        Assert.Equal(["DA002"], Scope("NV003").MyProjects.OrderBy(x => x));
        Assert.Equal(["DA003"], Scope("NV004").MyProjects.OrderBy(x => x)); // allocation only
        Assert.Equal(["DA001", "DA002"], Scope("NV003", extraRefs: [("NV003", "DA001")]).MyProjects.OrderBy(x => x)); // OT request
        Assert.Empty(Scope(null).MyProjects);
    }

    [Fact]
    public void SeeProject_full_sees_all_staff_only_their_projects()
    {
        var admin = Scope("NV001", full: true);
        Assert.True(admin.SeeProject("DA001"));
        Assert.True(admin.SeeProject("DA003"));

        var staff = Scope("NV003");
        Assert.True(staff.SeeProject("DA002"));
        Assert.False(staff.SeeProject("DA001"));
        Assert.False(staff.SeeProject("DA003"));

        var pm = Scope("NV002");
        Assert.True(pm.SeeProject("DA001"));
        Assert.False(pm.SeeProject("DA002")); // a subordinate's project is not the PM's project
    }

    [Fact]
    public void SeeTask_assignee_visible_or_project_mine()
    {
        var pm = Scope("NV002");
        Assert.True(pm.SeeTask(Task("DA002", "NV003")));  // subordinate's task
        Assert.True(pm.SeeTask(Task(null, "NV004")));     // subordinate's internal task
        Assert.True(pm.SeeTask(Task("DA001")));           // unassigned task of a project he manages
        Assert.False(pm.SeeTask(Task("DA003", "NV005"))); // other team, other project

        var staff = Scope("NV003");
        Assert.True(staff.SeeTask(Task("DA002", "NV003")));
        Assert.True(staff.SeeTask(Task("DA002")));         // unassigned task in my project
        Assert.False(staff.SeeTask(Task(null, "NV004")));  // colleague's internal task
        Assert.False(staff.SeeTask(Task("DA001", "NV002")));

        var colleague = Scope("NV004"); // allocated hours to DA003
        Assert.True(colleague.SeeTask(Task("DA003", "NV005")));

        Assert.True(Scope("NV001", full: true).SeeTask(Task("DA003", "NV005")));
        Assert.False(Scope(null).SeeTask(Task("DA002")));
    }

    [Fact]
    public void Mates_are_people_of_my_projects()
    {
        Assert.Equal(["NV003"], Scope("NV003").Mates.OrderBy(x => x));
        Assert.Equal(["NV004", "NV005"], Scope("NV004").Mates.OrderBy(x => x));
        Assert.Equal(["NV002"], Scope("NV002").Mates.OrderBy(x => x));
    }

    // ===== Allocation =====

    private static RuleContext Ctx() => new(new CompanySettings(), DefaultSeed.LeaveTypes(), new DateTime(2026, 12, 10));
    private static TimeSpan T(string s) => TimeSpan.Parse(s);
    private static readonly DateTime Tue = new(2026, 12, 8);

    [Theory]
    [InlineData(7.9, 8)]
    [InlineData(7.87, 7.75)]
    [InlineData(7.875, 8)]
    [InlineData(0.1, 0)]
    public void Q4_rounds_to_quarter_hours(decimal x, decimal expected) => Assert.Equal(expected, AllocationRules.Q4(x));

    [Fact]
    public void Total_is_worked_hours_of_the_day()
    {
        Assert.Equal(8, AllocationRules.Total(null, 1, null, T("08:00"), T("17:30"), Tue, Ctx()));
        Assert.Equal(4, AllocationRules.Total(null, 1, null, T("08:00"), T("12:00"), Tue, Ctx()));
        Assert.Equal(0, AllocationRules.Total(null, 1, null, T("08:00"), null, new DateTime(2026, 12, 10), Ctx())); // open day
        Assert.Equal(0, AllocationRules.Total("P", 1, null, T("08:00"), T("17:30"), Tue, Ctx())); // full-day leave: times dropped
        Assert.True(AllocationRules.KeepTimes("CT", null));
        Assert.True(AllocationRules.KeepTimes("P", "am"));
        Assert.False(AllocationRules.KeepTimes("P", "full"));
    }

    [Fact]
    public void Total_ignores_ot_request_like_reference_edRec()
    {
        var withOt = new DayInput { In = T("08:00"), Out = T("19:30"), OtFrom = T("17:30"), OtTo = T("19:30"), OtRequestDate = Tue };
        Assert.Equal(10, AllocationRules.WorkedHours(withOt, Tue, Ctx()));                                // wh(r) with otReq
        Assert.Equal(8, AllocationRules.Total(null, 1, null, T("08:00"), T("19:30"), Tue, Ctx())); // alTot
    }

    [Fact]
    public void Sum_of_allocation_must_equal_worked_hours()
    {
        Assert.True(AllocationRules.Matches([5, 3], 8));
        Assert.True(AllocationRules.Matches([7.995m], 8));
        Assert.False(AllocationRules.Matches([5, 2.75m], 8));
        Assert.False(AllocationRules.Matches([9], 8));
        Assert.True(AllocationRules.Matches([], 0));
    }

    [Fact]
    public void Single_row_follows_new_total_only_when_untouched()
    {
        Assert.Equal(9m, AllocationRules.FollowSingle([8], 8, 9));
        Assert.Null(AllocationRules.FollowSingle([6], 8, 9));      // user changed the row
        Assert.Null(AllocationRules.FollowSingle([5, 3], 8, 9));   // several rows
        Assert.Null(AllocationRules.FollowSingle([8], null, 9));   // first update after opening
        Assert.Null(AllocationRules.FollowSingle([8], 8, 8));
    }

    [Fact]
    public void Default_allocation_uses_default_work_and_first_category()
    {
        var e = new Employee { Id = "NV003", DefaultWork = "p:DA001" };
        var a = AllocationRules.Default(e, DefaultSeed.DefaultCategories, 8);
        Assert.Equal("DA001", a.ProjectId);
        Assert.Equal(DefaultSeed.DefaultCategories[0], a.Category);
        Assert.Equal(8, a.Hours);
        Assert.Null(AllocationRules.Default(new Employee { DefaultWork = "p:" }, [], 1).ProjectId);
    }

    // ===== Kanban helpers =====

    [Fact]
    public void Task_due_overdue_and_sort()
    {
        var today = new DateTime(2026, 12, 10);
        var late = new TaskItem { Due = new DateTime(2026, 12, 9), Stage = 1 };
        var soon = new TaskItem { Due = new DateTime(2026, 12, 13), Stage = 0 };
        var doneLate = new TaskItem { Due = new DateTime(2026, 12, 1), Stage = 3 };
        Assert.True(TaskRules.Overdue(late, today));
        Assert.False(TaskRules.Overdue(doneLate, today));
        Assert.Equal("Trễ · 09/12", TaskRules.DueText(late, today));
        Assert.Equal("late", TaskRules.DueClass(late, today));
        Assert.Equal("soon", TaskRules.DueClass(soon, today));
        Assert.Equal("", TaskRules.DueClass(doneLate, today));

        var urgent = new TaskItem { Priority = 2 };
        var list = new List<TaskItem> { urgent, soon, late };
        list.Sort(TaskRules.Compare);
        Assert.Equal([urgent, late, soon], list); // priority first, then due date, no due date last among equals

        var t = new TaskItem();
        TaskRules.SetStage(t, 3, today);
        Assert.Equal(today, t.DoneAt);
        TaskRules.SetStage(t, 1, today);
        Assert.Null(t.DoneAt);
    }

    [Fact]
    public void Initials_and_color_like_reference()
    {
        Assert.Equal("VA", TaskRules.Initials("Nguyễn Văn An"));
        Assert.Equal("A", TaskRules.Initials("an"));
        Assert.Equal("#7d8a93", TaskRules.Color(null));
        // hsh('A') = (7*31+65)>>>0 = 282; 282 % 8 = 2
        Assert.Equal("#0f8a7e", TaskRules.Color("A"));
    }
}
