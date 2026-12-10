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
