# Quyết định kỹ thuật

| # | Quyết định | Lý do |
|---|---|---|
| 1 | Dùng C# (ASP.NET Core Blazor Server, .NET 10) thay cho Next.js/Supabase trong `kdso-chamcong/CLAUDE.md`. | Chủ dự án chốt: chạy máy chủ nội bộ, sau này nối add-in Revit (C#). Quy tắc tính công viết một lần bằng C#, dùng chung. |
| 2 | SQL Server thay PostgreSQL. Bảo mật hàng (RLS) thay bằng `AccessService` + service, mọi thao tác đi qua service. | Máy chủ Windows nội bộ; SQL Server không có RLS kiểu Supabase. |
| 3 | `projects.pm_ids` → bảng nối `project_managers(project_id, employee_id)`; `tasks.assignees` → `task_assignees(task_id, employee_id)`. | SQL Server không có kiểu mảng; hai trường này là quan hệ nhiều–nhiều. |
| 4 | Mảng giá trị (`categories`, `job_titles`, `holidays`, `ot_rates_day`, `ot_rates_night`, `tasks.tags`) và `jsonb` lưu JSON trong `nvarchar(max)`. | Danh sách giá trị, không phải quan hệ. |
| 5 | Thêm `tasks.done_at date`. | Trang mẫu có `doneAt` (tính "Xong trong tháng") nhưng `schema.sql` thiếu. |
| 6 | Thêm `company_settings.sub_day` (3), `sub_from` (25), `ot_req_days` (3), `ot_appr_days` (5). | Có trong cấu hình trang mẫu, dùng cho khoá tháng (`subInfo`, `locked`). Bỏ `link`, `ltv` vì không cần khi dữ liệu nằm trên máy chủ. |
| 7 | Khoá tháng với nhân viên theo `locked()` của trang mẫu (đã gửi bảng công hoặc qua `sub_day` tháng sau, trừ khi đang mở lại). | Spec §9a mục 1. |
| 8 | Admin = `employees.is_admin`; quản lý chung = `is_gm` **và không có quản lý** (giống `isGM`/`seniors()` của trang mẫu). | Spec §9a mục 2. |
| 9 | Kiểu `date` → `DateTime` (phần ngày), `time` → `TimeSpan` trong thư viện Core (netstandard2.0, dùng được cho Revit 2024). | Spec §5. |
| 10 | Đăng nhập bằng ASP.NET Core Identity (khoá Guid). Kích hoạt tài khoản bằng mã 6 số do Admin cấp, hạn 7 ngày. | Spec §8.3; tránh người khác biết Gmail kích hoạt hộ. |
| 11 | (T3) `saturday_mode` lưu đúng giá trị của trang mẫu: `full` / `sang` / `nghi` (`AttendanceRules` coi mọi giá trị khác `nghi`, `sang` là cả ngày, nên `ca` cũ vẫn đúng). | Giữ nguyên giá trị `sat` của trang mẫu để nhập dữ liệu không phải đổi. |
| 12 | (T3) Cài đặt có thêm ô "Hạn gửi bảng công: hết ngày … của tháng sau" (`sub_day`). | Trang mẫu không có ô này (chỉ mặc định 3); nhóm trưởng yêu cầu chỉnh được. |
| 13 | (T3) "Xuất toàn bộ dữ liệu (JSON)" xuất mọi bảng ERD theo tên cột SQL (`{format, exported_at, tables: {employees: [...], ...}}`), tải về thành file. Không xuất bảng Identity (mật khẩu). Bỏ nút "Xoá toàn bộ dữ liệu". | Trang mẫu xuất trạng thái `S`; bản web xuất dữ liệu SQL để sao lưu / chuyển máy. Xoá toàn bộ quá nguy hiểm trên máy chủ. |
| 14 | (T3) Tổng quan có thêm hàng KPI hôm nay (Có mặt / Đi muộn / Chưa chấm / Nghỉ): toàn công ty cho Admin và quản lý chung, cấp dưới cho quản lý; nhân viên không thấy. | Nhóm trưởng yêu cầu KPI cho quản lý; trang mẫu chỉ hiện KPI này ở Chấm công cho `FULL()`. |
| 15 | (T3) Đổi quản lý trên Sơ đồ tổ chức ghi `employee_history` với `action = 'org'`. | Mọi thay đổi hồ sơ đều có lịch sử. |
