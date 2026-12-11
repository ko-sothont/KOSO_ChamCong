using KDSO.ChamCong.Data.Services;

namespace KDSO.ChamCong.Web;

/// <summary>Reference TABS with visibility rules.</summary>
public static class Tabs
{
    public sealed record Tab(string Slug, string Label, string Href);

    public static IReadOnlyList<Tab> Visible(AccessService a)
    {
        var all = new List<(Tab Tab, bool Show)>
        {
            (new("tong-quan", "Tổng quan", "/tong-quan"), a.MeEmp() != null),
            (new("hom-nay", "Chấm công", "/"), true),
            (new("cong-viec", "Công việc", "/cong-viec"), true),
            (new("bang-cong", "Bảng công", "/bang-cong"), true),
            (new("nghi-phep", "Nghỉ phép", "/nghi-phep"), true),
            (new("tang-ca", "Tăng ca", "/tang-ca"), true),
            (new("du-an", "Dự án", "/du-an"), true),
            (new("to-chuc", "Tổ chức", "/to-chuc"), a.Full()),
            (new("nhan-vien", "Nhân viên", "/nhan-vien"), a.IsAdmin()),
            // Not in the reference: login accounts of employees (state, codes, lock).
            (new("tai-khoan", "Tài khoản", "/tai-khoan"), a.IsAdmin()),
            (new("cai-dat", "Cài đặt", "/cai-dat"), a.IsAdmin()),
            // Not in the reference: read-only database viewer for Admin.
            (new("du-lieu", "Dữ liệu", "/du-lieu"), a.IsAdmin()),
        };
        return all.Where(x => x.Show).Select(x => x.Tab).ToList();
    }
}
