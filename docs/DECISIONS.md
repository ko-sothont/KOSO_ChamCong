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
<<<<<<< HEAD
| 11 | Công cụ nhập `KDSO.ChamCong.Import`: chạy lại bằng upsert theo khoá tự nhiên. Bảng có khoá `uniqueidentifier` (đơn nghỉ, nhật ký sửa giờ, phân bổ giờ, feed, thông báo, tạm nghỉ, lịch sử) dùng id **tất định** sinh từ khoá trong tệp xuất (SHA-1 kiểu UUID v5, ví dụ `leave|Ls3`, `adj|NV006|2026-12-07|1|<at>`). Không xoá dòng nào. | Spec §8.8, D1. Bản ghi bị xoá ở trang cũ giữa hai lần nhập không bị xoá ở web; chỉ nhập một lần trước khi dùng thật (DEPLOY.md bước 9). |
| 12 | Trước khi nhập, chạy lại đúng phần chuẩn hoá trạng thái của trang mẫu lúc tải (`S.cfg.ltypes` thêm KH/CK/TG/VS, `bhxh`, gợi ý; mặc định `cfg`; `gm`/`pm`). | Để dữ liệu nhập là dữ liệu trang cũ thực sự hiển thị. |
| 13 | Dữ liệu thử (`sim`/`sample`): bỏ qua bản ghi có cờ; ngày công do đơn thử tạo ra bị gỡ phần nghỉ như `lApply(l,false)` (ngày trống thì bỏ hẳn). Feed/thông báo không có cờ vẫn được nhập (giống nút "Xoá đơn mẫu" của trang mẫu). | D2. |
| 14 | Ánh xạ: `by:"owner"` → `by_emp`/`created_by`/`decided_by` của đơn nghỉ = NULL (quy ước "NULL = Owner" của service); riêng `ot_requests.decided_by` giữ chữ `owner` như `OtService`. `notes.to = "admin"` → `to_emp` NULL. `adj` có lý do bắt đầu "Chấm công hộ" → `kind = proxy`. `rec.px` bỏ (trùng `adj`). `rec.rse` → `attendance.staff_edit`. Đơn `st:"rv"` → `revoked` (người/lúc thu hồi vào `decided_by`/`decided_at`, `note` → `decided_reason`). `S.close[ym].rows[id]` → `month_close_rows.snapshot` (nguyên dạng JSON, bỏ `se`) và `staff_edits` (= `se`). `S.close[ym].hist` và `S.subLog` (sent/resent/reopen/roclose/request) → `month_close_history` (`action` = `act`, `changes` = `ch` hoặc `{until,prev}`, `ref` nối vào `reason` dạng "Căn cứ: …"). `emp.hist` → `employee_history` với nhãn trường theo `EFLB` (`leave`→`exit`, `rehire`→`return`). Bỏ: `uid`, `invitedAt`, `leftHist`, `pause.endWhy`, `tseq`, `cfg.link`, `cfg.ltv`. | Không có cột tương ứng hoặc không cần trên máy chủ. |
| 15 | Kiểm tra khớp Bảng công: `tests/fixtures/reference-parity.mjs` chép nguyên văn các hàm của trang mẫu (`calc`, `calcW`, `summary`, `cellTxt`…) theo tên và chạy bằng Node trên `sample-state.json`, hôm nay 2026-12-10, ra `parity-2026-12.json`; test `ParityTests` so từng ô (chữ + màu) và các cột tổng. | Spec §8.8, §9a mục 6. Chạy lại script khi đổi tệp mẫu. |
=======
| 11 | (T3) `saturday_mode` lưu đúng giá trị của trang mẫu: `full` / `sang` / `nghi` (`AttendanceRules` coi mọi giá trị khác `nghi`, `sang` là cả ngày, nên `ca` cũ vẫn đúng). | Giữ nguyên giá trị `sat` của trang mẫu để nhập dữ liệu không phải đổi. |
| 12 | (T3) Cài đặt có thêm ô "Hạn gửi bảng công: hết ngày … của tháng sau" (`sub_day`). | Trang mẫu không có ô này (chỉ mặc định 3); nhóm trưởng yêu cầu chỉnh được. |
| 13 | (T3) "Xuất toàn bộ dữ liệu (JSON)" xuất mọi bảng ERD theo tên cột SQL (`{format, exported_at, tables: {employees: [...], ...}}`), tải về thành file. Không xuất bảng Identity (mật khẩu). Bỏ nút "Xoá toàn bộ dữ liệu". | Trang mẫu xuất trạng thái `S`; bản web xuất dữ liệu SQL để sao lưu / chuyển máy. Xoá toàn bộ quá nguy hiểm trên máy chủ. |
| 14 | (T3) Tổng quan có thêm hàng KPI hôm nay (Có mặt / Đi muộn / Chưa chấm / Nghỉ): toàn công ty cho Admin và quản lý chung, cấp dưới cho quản lý; nhân viên không thấy. | Nhóm trưởng yêu cầu KPI cho quản lý; trang mẫu chỉ hiện KPI này ở Chấm công cho `FULL()`. |
| 15 | (T3) Đổi quản lý trên Sơ đồ tổ chức ghi `employee_history` với `action = 'org'`. | Mọi thay đổi hồ sơ đều có lịch sử. |
>>>>>>> dot2/org
