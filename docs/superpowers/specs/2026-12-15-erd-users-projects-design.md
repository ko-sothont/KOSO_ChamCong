# Thiết kế: đổi bảng người dùng và dự án theo ERD module cũ

Ngày: 15/12/2026 · Trạng thái: chờ anh duyệt

## 1. Mục đích

Web chấm công đang làm riêng, sau này sẽ gắn vào **chung một database với module cũ** (module quản lý dự án đã xong phần người dùng và dự án: `users`, `projects`, `members`, `roles`, `work_packages`, BCF, RFI…). Module cũ là gốc của người dùng và dự án.

Để lúc ghép không lỗi database, ngay từ bây giờ chấm công dùng **đúng các bảng người dùng và dự án giống ERD**, và mọi bảng riêng của chấm công trỏ vào `users.id` và `projects.id` (số nguyên). Khi ghép, chỉ cần bỏ các bảng chung của chấm công, trỏ sang bảng của module cũ, các bảng chấm công giữ nguyên.

Tạm thời **vẫn dùng database SQL Server hiện tại** (anh đã quyết).

## 2. Mục tiêu, không làm, điều cần tránh

**Mục tiêu**
- Có 5 bảng giống ERD: `users`, `group_users`, `projects`, `members`, `roles`, với đúng tên bảng, tên cột, khoá chính số tự tăng, khoá duy nhất như ảnh.
- Mọi bảng chấm công (chấm công, đơn nghỉ, OT, chốt tháng, phân bổ giờ, công việc, thông báo, Group Off/OT, lịch sử…) trỏ vào `users.id` / `projects.id` kiểu số.
- Màn hình và quy tắc tính công **không đổi gì** với người dùng: vẫn hiện mã `NV001`, `DA001`, tên, chức danh như bây giờ.
- Test hiện có (77) vẫn đạt; bảng công tháng 12/2026 vẫn khớp trang mẫu.

**Không làm (lần này)**
- Không đổi sang SQLite / PostgreSQL.
- Không chuyển đăng nhập sang `hashed_password` / `salt` của module cũ (chưa biết cách mã hoá). Đăng nhập giữ như hiện tại, chỉ gắn tài khoản vào `users.id`.
- Không làm các bảng khác của module cũ (`work_packages`, `types`, `statuses`, BCF, RFI, OAuth…).
- Không làm màn hình quản lý nhóm (`group_users`) hay phân quyền theo `roles.permissions`.
- Nhánh Revit (`dot3/revit-api`) vẫn tạm dừng; khi làm tiếp sẽ phải đổi theo id số.

**Điều cần tránh**
- Thêm cột riêng của chấm công vào 5 bảng chung (lúc ghép sẽ lệch với bảng cũ). Dữ liệu riêng để ở bảng phụ.
- Dùng giá trị của cột chung theo nghĩa tự đặt mà module cũ có thể hiểu khác (ví dụ `status_code`, `users.status`) mà không ghi rõ.

## 3. Ràng buộc

- Định nghĩa 5 bảng lấy từ **ảnh ERD** anh gửi (chưa có mã nguồn module cũ). Cột nào ảnh không thấy rõ thì ghi vào `docs/QUESTIONS.md`.
- ERD có vẻ là SQLite (ngày lưu TEXT, đúng/sai lưu INTEGER). Trên SQL Server, tôi dùng kiểu tương đương (xem mục 5.1).
- Quy tắc trong `CLAUDE.md` giữ nguyên: lịch sử sửa giờ, tháng đã chốt đóng băng, người nghỉ việc không đăng nhập được, quyền kiểm ở server.

## 4. Cách làm đã chọn

| | Cách | Đánh đổi |
|---|---|---|
| **1 (anh chọn)** | Đổi hẳn sang bảng giống ERD; thông tin riêng chấm công để ở bảng phụ; mọi bảng trỏ id số | Sửa nhiều, nhưng lúc ghép chỉ việc trỏ sang bảng cũ |
| 2 | Thêm bảng ERD bên cạnh, giữ `employees`/`projects` cũ, nối bằng cột | Nhanh nhưng dữ liệu ở 2 nơi, phần khó dời đến lúc ghép |

## 5. Thiết kế

### 5.1 Các bảng chung (giống ERD)

Tên bảng, tên cột, khoá giữ đúng như ảnh. Kiểu trên SQL Server (quyết định của tôi): `INTEGER` → `int` (id tự tăng `IDENTITY`); `INTEGER` dùng làm đúng/sai → `int` (0/1), không dùng `bit`, để giống ERD; `TEXT(n)` → `nvarchar(n)`; `TEXT` / `TEXT (JSON)` → `nvarchar(max)`; cột ngày giờ ghi `TEXT` trong ERD (`created_at`, `updated_at`, `last_login_on`, `password_set_at`, `done_ratio_updated_at`) → `datetimeoffset`; `start_date`, `end_date` → `date`.

- **users**: `id` PK, `admin`, `first_login`, `firstname(256)`, `force_password_change`, `last_login_on`, `lastname(256)`, `login(256)`, `login_normalized(256)` UK, `mail(256)`, `mail_normalized(256)` UK, `security_stamp(64)`, `status`, `type(255)`, `hashed_password(128)`, `salt(64)`, `password_type(255)`, `password_set_at`.
- **group_users**: `id` PK, `group_id` FK → users, `user_id` FK → users.
- **project_groups** (khách hàng): **không làm** (anh quyết). `projects.project_group_id` vẫn có, để trống, chưa có khoá ngoại; khi ghép sẽ trỏ sang `project_groups` của module cũ.
- **projects**: `id` PK, `project_group_id` FK, `active`, `created_at`, `description`, `identifier(255)` UK, `name(255)`, `enabled_modules` (JSON), `enabled_types` (JSON), `parent_id` FK → projects, `public`, `settings`, `status_code`, `status_explanation`, `templated`, `updated_at`, `workspace_type(255)`, `wp_sequence_counter`, `start_date`, `end_date`, `manager_id` FK → users, `progress_mode(20)`, `done_ratio`, `done_ratio_updated_at`, `rfi_sequence_counter`.
- **members**: `id` PK, `created_at`, `entity_id`, `entity_type(255)`, `project_id` FK, `updated_at`, `user_id` FK, `role_id` FK, `inherited_from`.
- **roles**: `id` PK, `builtin`, `created_at`, `name(256)` UK, `permissions` (JSON), `position`, `type(30)`, `updated_at`.

### 5.2 Dữ liệu cũ đi vào đâu

**Người dùng** (`employees` → `users` + bảng phụ `employee_profiles`)

| Hiện tại | Sang |
|---|---|
| Mã `NV001` | `employee_profiles.code` (duy nhất), vẫn hiện trên màn hình |
| Họ tên | `users.lastname` = phần họ và tên đệm, `users.firstname` = tên cuối (ví dụ "Nguyễn Văn An" → lastname "Nguyễn Văn", firstname "An"). Hiện ra = lastname + " " + firstname |
| Email | `users.mail`, `users.login` (đăng nhập bằng email như hiện tại), bản viết hoa vào `*_normalized` |
| Admin | `users.admin` = 1 |
| Còn làm / nghỉ việc | `users.status` = 1 (đang dùng) / 3 (khoá); tạm nghỉ vẫn ở `employee_pauses` |
| Nghỉ việc (bảng `employee_exits`) | **Bỏ bảng** (anh quyết). Ngày làm cuối, hình thức, lý do nằm ở `employee_profiles.left_on`, `left_kind`, `left_reason`; ai ghi và lúc nào vẫn có trong `employee_history` |
| `users.type` | `'User'` |
| Điện thoại, ngày sinh, phòng ban, chức danh, quản lý trực tiếp, GM, PM, việc mặc định, ngày vào, hợp đồng, thứ tự | `employee_profiles` (khoá chính `user_id` → users) |
| Mật khẩu | Giữ ở bảng đăng nhập hiện tại (ASP.NET Identity), gắn với `users.id`. `hashed_password`, `salt` để trống đến lúc ghép |

**Dự án** (`projects` hiện tại → `projects` ERD + `members` + bảng phụ `project_profiles`)

| Hiện tại | Sang |
|---|---|
| Mã `DA001` | `projects.identifier` (duy nhất), vẫn hiện trên màn hình |
| Tên | `projects.name` |
| Khách hàng (chữ) | Giữ nguyên dạng chữ ở `project_profiles.client`, như hiện tại; `project_group_id` để trống |
| Trạng thái đang chạy / tạm dừng / hoàn thành | `project_profiles.status` giữ nguyên 3 giá trị như bây giờ; `projects.active` = 1, trừ khi module cũ coi "hoàn thành" là lưu trữ (ghi vào QUESTIONS) |
| Ngân sách giờ | `project_profiles.budget` |
| Danh sách PM | Mỗi PM là 1 dòng `members` với vai trò `roles.name = 'Quản lý dự án'` (`builtin` = 1); `projects.manager_id` = PM đầu tiên |
| Ngày tạo | `projects.created_at` |

`roles` có sẵn 1 dòng "Quản lý dự án". Chưa có màn hình sửa vai trò.

### 5.3 Bảng của chấm công trỏ vào id số

Tất cả cột đang trỏ tới nhân viên (`employee_id`, `by_emp`, `to_emp`, `manager_id`, `approver_id`, `created_by`, `decided_by`, `updated_by`, `closed_by`, `user_id` trong thông báo…) đổi thành `int` trỏ `users.id`; cột tên `employee_id` đổi thành `user_id`. Các cột trỏ dự án (`project_id` trong công việc, phân bổ giờ, OT…) đổi thành `int` trỏ `projects.id`. Bảng chấm công giữ tên như hiện tại. `project_managers` bỏ, thay bằng `members`.

Riêng `DefaultWork` vẫn lưu mã dự án (`'p:DA001'`), không lưu id số (xem 5.9).

### 5.4 Trong code

- Lớp `Employee` (C#) gom `users` + `employee_profiles`, thêm `Code` để hiển thị. `Id` thành `int`. Màn hình chỗ nào đang hiện mã thì hiện `Code`.
- Lớp `Project` gom `projects` + `project_profiles`, thêm `Code` (= `identifier`). `Id` thành `int`.
- Các khoá dạng chữ trong URL, form, sự kiện thay đổi (`ChangeEvent`) đổi sang id số.
- Quy tắc tính công (`AttendanceRules`…) không đổi logic.

### 5.5 Chuyển dữ liệu

Chưa có dữ liệu thật (chỉ dữ liệu thử). Quyết định của tôi: **tạo lại database từ đầu** bằng bộ migration mới, rồi nạp lại bằng `DemoSeed` và bộ nhập `import-artifact`. Bộ nhập sinh id số và giữ mã `NV…`/`DA…` vào `code`/`identifier`; chạy lại không bị trùng (vẫn idempotent).

### 5.6 Kiểm tra

- 77 test hiện có đạt sau khi đổi kiểu id.
- Test mới: tạo người dùng sinh đúng `users` + `employee_profiles`; nhập trang mẫu sinh đúng `members` vai trò "Quản lý dự án"; mã `NV`/`DA` hiện đúng trên Bảng công.
- Test so cấu trúc: đọc định nghĩa bảng từ database, so tên cột, khoá chính, khoá duy nhất của 5 bảng với danh sách ở mục 5.1.
- Thử trên web: đăng nhập 3 vai trò, chấm công, đơn nghỉ, OT, Bảng công, Dự án, Tổ chức, Nhân viên, Tài khoản.

### 5.7 Đăng nhập và quyền (quyết định của tôi)

- Tài khoản đăng nhập (Identity) thêm cột `user_id` trỏ `users.id`; bỏ `employees.auth_user_id`. Không thêm cột vào `users`.
- `users.admin` là nơi duy nhất quyết định quyền Admin.
- `users.status = 3` chặn đăng nhập. Được đặt khi nghỉ việc có hiệu lực (sau ngày làm cuối), đúng lúc hiện tại đang chặn; tạm nghỉ không khoá.

### 5.8 Giá trị mặc định cho các cột chấm công không dùng (quyết định của tôi)

Ảnh ERD không cho biết cột nào bắt buộc. Tôi để: khoá chính và các cột khoá duy nhất là bắt buộc; còn lại cho phép trống, và đặt mặc định: `users.type='User'`, `admin=0`, `status=1`, `first_login=0`, `force_password_change=0`; `projects.active=1`, `public=0`, `templated=0`, `wp_sequence_counter=0`, `rfi_sequence_counter=0`, `workspace_type='project'`; `members.entity_type` trống. Ghi vào `docs/QUESTIONS.md` để đối chiếu khi có mã nguồn module cũ.

### 5.9 Khi ghép vào database cũ (quyết định của tôi)

Người và dự án trong chấm công cũng là người và dự án đã có trong module cũ, nhưng id số sẽ khác. Lúc ghép sẽ **nối lại id**: người khớp theo `mail_normalized`, dự án khớp theo `identifier` (hoặc tên), vai trò theo `roles.name`, rồi đổi `user_id` / `project_id` trong các bảng chấm công sang id cũ. Để việc này làm được bằng một script:
- Không lưu id số bên trong chuỗi chữ hay JSON. `DefaultWork` lưu mã dự án (`'p:DA001'`, như hiện tại), lịch sử nhân viên và bản chốt tháng lưu mã `NV`/`DA` và tên, không lưu id.
- Script nối id viết sau, khi có database cũ thật; lần này chỉ ghi cách làm vào `docs/DEPLOY.md`.

## 6. Để người làm tự quyết

Cách chia migration, đặt tên khoá ngoại, thứ tự sửa từng màn hình, cách đổi kiểu id trong test.
