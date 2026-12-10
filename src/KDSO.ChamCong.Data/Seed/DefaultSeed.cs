using KDSO.ChamCong.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace KDSO.ChamCong.Data.Seed;

/// <summary>Company settings row and the default leave types. Idempotent.</summary>
public static class DefaultSeed
{
    public static readonly string[] DefaultCategories =
        ["Dựng mô hình", "Phối hợp / kiểm tra va chạm", "Bản vẽ triển khai", "Bóc khối lượng", "Họp & quản lý", "Đào tạo / nội bộ"];

    public static readonly string[] DefaultJobTitles =
        ["CEO", "CTO", "CMO", "BIM Manager", "Project Leader", "Staff", "Probation"];

    public static IReadOnlyList<LeaveType> LeaveTypes() =>
    [
        new() { Code = "P", Name = "Phép năm", Symbol = "P", Paid = true, Sort = 1 },
        new() { Code = "O", Name = "Nghỉ ốm (BHXH)", Symbol = "O", NeedNote = true, Bhxh = true, Sort = 2 },
        new() { Code = "R", Name = "Nghỉ điều chỉnh", Symbol = "ĐC", Negative = true, Sort = 3 },
        new() { Code = "CT", Name = "Công tác", Symbol = "CT", Paid = true, Sort = 4 },
        new() { Code = "K", Name = "Không lương", Symbol = "K", Sort = 5 },
        new() { Code = "X", Name = "Khác", Symbol = "X", NeedNote = true, Sort = 6 },
        new() { Code = "KH", Name = "Kết hôn (bản thân)", Symbol = "KH", Paid = true, MaxDays = 3, Sort = 7,
            Hint = "Điều 115 BLLĐ 2019: bản thân kết hôn nghỉ 3 ngày, hưởng nguyên lương." },
        new() { Code = "CK", Name = "Con kết hôn", Symbol = "CK", Paid = true, MaxDays = 1, Sort = 8,
            Hint = "Điều 115 BLLĐ 2019: con đẻ, con nuôi kết hôn nghỉ 1 ngày, hưởng nguyên lương." },
        new() { Code = "TG", Name = "Tang: cha mẹ, vợ/chồng, con", Symbol = "TG", Paid = true, MaxDays = 3, Sort = 9,
            Hint = "Điều 115 BLLĐ 2019: cha mẹ đẻ, cha mẹ nuôi (cả bên vợ/chồng), vợ/chồng, con chết nghỉ 3 ngày, hưởng nguyên lương." },
        new() { Code = "VS", Name = "Vợ sinh con (thai sản nam)", Symbol = "VS", MaxDays = 14, NeedNote = true, Bhxh = true, Sort = 10,
            Hint = "Luật BHXH 2024, Điều 53: nghỉ trong 60 ngày kể từ ngày vợ sinh. Sinh thường 5 ngày làm việc; sinh mổ hoặc con dưới 32 tuần 7 ngày; sinh đôi 10 ngày, từ con thứ ba thêm 3 ngày mỗi con; sinh đôi trở lên phải mổ 14 ngày. Tiền thai sản do BHXH chi trả. Ghi rõ ngày vợ sinh và trường hợp sinh." },
    ];

    public static async Task EnsureAsync(AppDbContext db, string? ownerEmail)
    {
        if (!await db.CompanySettings.AnyAsync())
            db.CompanySettings.Add(new CompanySettings
            {
                Categories = [.. DefaultCategories],
                JobTitles = [.. DefaultJobTitles],
                Holidays = [new DateTime(2027, 1, 1)],
            });

        var have = await db.LeaveTypes.Select(x => x.Code).ToListAsync();
        foreach (var t in LeaveTypes())
            if (!have.Contains(t.Code)) db.LeaveTypes.Add(t);

        if (!string.IsNullOrWhiteSpace(ownerEmail))
        {
            var e = ownerEmail.Trim().ToLowerInvariant();
            if (!await db.Owners.AnyAsync(o => o.Email == e)) db.Owners.Add(new Owner { Email = e });
        }
        await db.SaveChangesAsync();
    }
}
