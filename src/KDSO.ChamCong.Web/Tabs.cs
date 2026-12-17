using KDSO.ChamCong.Data.Services;

namespace KDSO.ChamCong.Web;

/// <summary>Reference TABS with visibility rules. Admin tabs are grouped into header drop-down menus.</summary>
public static class Tabs
{
    /// <param name="Group">null: shown in the main bar; otherwise the drop-down menu it belongs to.</param>
    public sealed record Tab(string Slug, string Label, string Href, string Icon, string? Group = null);

    public const string Manage = "Quản lý";
    public const string Config = "Cấu hình";

    public static IReadOnlyList<Tab> Visible(AccessService a)
    {
        var all = new List<(Tab Tab, bool Show)>
        {
            (new("tong-quan", "Tổng quan", "/tong-quan", "chart"), a.MeEmp() != null),
            (new("hom-nay", "Chấm công", "/", "clock"), true),
            // DECISIONS 46: a left employee keeps only the tabs with their own history.
            (new("cong-viec", "Công việc", "/cong-viec", "tasks"), !a.MeLeft()),
            (new("bang-cong", "Bảng công", "/bang-cong", "table"), true),
            (new("nghi-phep", "Nghỉ phép", "/nghi-phep", "leave"), true),
            (new("tang-ca", "Tăng ca", "/tang-ca", "ot"), true),
            (new("du-an", "Dự án", "/du-an", "folder"), !a.MeLeft()),
            (new("to-chuc", "Tổ chức", "/to-chuc", "org", Manage), a.Full()),
            (new("nhan-vien", "Nhân viên", "/nhan-vien", "users", Manage), a.IsAdmin()),
            // Not in the reference: login accounts of employees (state, codes, lock).
            (new("tai-khoan", "Tài khoản", "/tai-khoan", "key", Manage), a.IsAdmin()),
            (new("cai-dat", "Cài đặt", "/cai-dat", "settings", Config), a.IsAdmin()),
            // Not in the reference: database viewer / editor for Admin.
            (new("du-lieu", "Dữ liệu", "/du-lieu", "database", Config), a.IsAdmin()),
        };
        return all.Where(x => x.Show).Select(x => x.Tab).ToList();
    }
}
