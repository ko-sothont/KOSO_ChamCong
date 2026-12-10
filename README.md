# KDSO Chấm công (C# / Blazor Server + SQL Server)

Web chấm công nội bộ, giao diện theo bản mẫu `kdso-chamcong/reference/app-reference.html`,
cơ sở dữ liệu theo ERD 22 bảng. Sau này nối với Revit (dự án, task, tiến độ).

## Chạy thử trên máy

Cần: .NET 10 SDK, SQL Server LocalDB (đi kèm Visual Studio).

1. Lần đầu: chép `src/KDSO.ChamCong.Web/appsettings.Development.example.json`
   thành `appsettings.Development.json` (cùng thư mục) và đổi `Demo:Password`
   (ít nhất 8 ký tự, có chữ số).
2. Chạy:

   ```powershell
   dotnet run --project src/KDSO.ChamCong.Web --launch-profile http
   ```

3. Mở http://localhost:5174. Lần chạy đầu tự tạo database `KdsoChamCong_Dev` và 4 tài khoản demo:

   | Email | Vai trò |
   |---|---|
   | nv001@demo.local | Admin |
   | nv002@demo.local | Quản lý (PM dự án DA001) |
   | nv003@demo.local, nv004@demo.local | Nhân viên, quản lý trực tiếp là NV002 |

   Mật khẩu là `Demo:Password` trong `appsettings.Development.json`.

Xoá dữ liệu thử để làm lại từ đầu:

```powershell
dotnet ef database drop -f -p src/KDSO.ChamCong.Data -s src/KDSO.ChamCong.Web
```

## Đã có (đợt 1)
Đăng nhập email + mật khẩu, kích hoạt bằng mã Admin cấp · Chấm công (vào/ra, chấm công hộ) ·
Bảng công tháng (sửa giờ có lý do, nhật ký sửa) · Nghỉ phép (gửi, duyệt, từ chối, thu hồi, Group Off) ·
Tăng ca (gửi lệnh, duyệt, Group OT, tổng hợp công) · Nhân viên (thêm, sửa, lịch sử, nghỉ việc, cấp mã) ·
Thông báo · Hai cửa sổ tự cập nhật cho nhau.

Đợt 2: Tổng quan, Công việc, Dự án, Tổ chức, Cài đặt, chốt công tháng, nhập dữ liệu cũ, API cho Revit.

## Cấu trúc
- `src/KDSO.ChamCong.Core`: thực thể + quy tắc tính công (port từ bản mẫu).
- `src/KDSO.ChamCong.Data`: EF Core, migration, phân quyền, nghiệp vụ.
- `src/KDSO.ChamCong.Web`: giao diện Blazor.
- `tests/KDSO.ChamCong.Tests`: kiểm thử quy tắc (`dotnet test`).
