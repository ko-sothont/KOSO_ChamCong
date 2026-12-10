# Thiết kế: Web chấm công KDSO bằng C# (Blazor Server + SQL Server)

Ngày: 2026-12-10 · Trạng thái: chờ duyệt

## 1. Mục đích và lý do

KDSO đang dùng một trang chấm công dạng một file HTML (artifact). Trang này lưu dữ liệu trong trình duyệt, nên không dùng chung được và không kết nối được với phần mềm khác.

Cần một **web chấm công chạy trên máy chủ nội bộ**, lưu toàn bộ dữ liệu trong **SQL Server**, giao diện và quy tắc giống trang cũ.

Web được viết bằng **C#** vì công ty đang viết các add-in Revit bằng C# (`KOSO-Tools`, `BIMSyncPro`). Sau này add-in Revit sẽ **đọc và ghi dự án, công việc, tiến độ** trên chính web này. Vì vậy dữ liệu và quy tắc phải nằm ở một chỗ, dùng chung được cho web và add-in. Tên trường phải ổn định để các module thêm sau không bị lỗi.

## 2. Mục tiêu

1. Mỗi nhân viên đăng nhập bằng **Gmail + mật khẩu**, rồi chấm công vào/ra, gửi đơn nghỉ và lệnh tăng ca.
2. Quản lý và Admin duyệt đơn, xem bảng công, chốt bảng công tháng.
3. Mô hình dữ liệu theo **ERD đã chốt**: `kdso-chamcong/docs/ERD-website.html` và `ERD-website.md`, gồm 22 bảng. Tên bảng và tên cột lấy từ `kdso-chamcong/db/schema.sql`.
4. Quy tắc tính công **cho ra đúng số liệu như trang cũ** với cùng dữ liệu.
5. Có sẵn **API riêng cho Revit**. Có **thư viện C# dùng chung** chạy được trong Revit 2024 (.NET Framework 4.8) và Revit 2025 trở lên (.NET 8+).

## 3. Không làm trong dự án này (non-goals)

- Hai tab "Quy tắc chung" và "Báo cáo" của bản artifact mới. Hai tab này không có trong ERD.
- Chạy trên cloud hoặc truy cập từ Internet. Ứng dụng di động.
- Đăng nhập bằng nút "Sign in with Google". Gmail chỉ dùng làm tên đăng nhập.
- Gửi email (máy chủ nội bộ, không có máy chủ gửi mail).
- Viết add-in Revit. Dự án này chỉ làm API và thư viện dùng chung.
- Phục vụ nhiều công ty trên cùng một hệ thống.

## 4. Những điều không được xảy ra (anti-goals)

Các trường hợp sau coi như thất bại, dù ứng dụng vẫn chạy:

- Bảng công tháng 12/2026 cho ra số khác trang cũ với cùng dữ liệu.
- Phân quyền chỉ được chặn trên giao diện, còn gọi thẳng service hoặc API thì vẫn đọc/sửa được dữ liệu của người khác.
- Sửa giờ công hoặc số đã chốt mà không để lại lịch sử: ai sửa, lúc nào, cũ → mới, lý do.
- Tên bảng hoặc tên cột lệch khỏi ERD mà không ghi lại lý do. Module mới và add-in Revit sẽ hỏng vì lệch tên.
- Dữ liệu của người đã nghỉ việc bị xoá.

## 5. Ràng buộc

- **Máy chủ:** Windows Server nội bộ, IIS, SQL Server. Người dùng vào trong mạng LAN.
- **.NET 10** cho web, phần truy cập dữ liệu và kiểm thử.
- **Thư viện dùng chung** nhắm `netstandard2.0`, để Revit 2024 (.NET Framework 4.8) và Revit 2025+ (.NET 8) đều tham chiếu được. Vì vậy không dùng `DateOnly`/`TimeOnly` trong thư viện này mà dùng `DateTime`/`TimeSpan`.
- **Giờ Asia/Bangkok** cho "hôm nay", ranh giới tháng và ngày chốt.
- **Giao diện tiếng Việt**, đúng câu chữ của trang mẫu. Code, tên định danh và commit bằng tiếng Anh.
- **Nguồn quy tắc**, khi các tài liệu khác nhau thì mã tham chiếu thắng, và điểm lệch ghi vào `docs/QUESTIONS.md`:
  - `kdso-chamcong/reference/app-reference.html` (mã tham chiếu)
  - `docs/business-rules.md`
  - `docs/acceptance-tests.md`

## 6. Các cách đã cân nhắc

| Cách | Ưu điểm | Nhược điểm | Kết quả |
|---|---|---|---|
| **A. Blazor Server + SQL Server** | Giao diện và quy tắc đều bằng C#, viết một lần, Revit dùng lại được. Tự cập nhật giữa các cửa sổ có sẵn. | Cần kết nối liên tục tới máy chủ. Trong LAN thì không thành vấn đề. | **Đã chọn** |
| B. Razor Pages + giữ JavaScript của trang mẫu | Giao diện giống trang mẫu nhất. | Quy tắc tính công phải viết hai lần (JS và C#), dễ lệch số. | Không chọn |
| C. API C# + giao diện React | | Phần giao diện không phải C#, trái mục tiêu dùng chung với Revit. | Loại |

Cơ sở dữ liệu: chọn **SQL Server** thay PostgreSQL, vì máy đã có sẵn và hợp với máy chủ Windows nội bộ.

## 7. Các quyết định đã chốt với chủ dự án

- Cách A: Blazor Server + SQL Server, máy chủ nội bộ.
- Dữ liệu theo ERD đã chốt.
- Giao diện giống trang mẫu.
- Đăng nhập: Gmail + mật khẩu.
- Revit sẽ trao đổi dự án, công việc, tiến độ.
- Làm theo 3 đợt (mục 9).

## 8. Thiết kế

### 8.1 Cấu trúc code

Thư mục: `C:\Users\COM 0013\source\repos\KDSO.ChamCong` (repo Git mới).

| Project | Target | Nội dung |
|---|---|---|
| `KDSO.ChamCong.Core` | netstandard2.0 | Lớp dữ liệu (POCO) theo ERD, DTO cho API, **toàn bộ quy tắc nghiệp vụ dạng hàm thuần**. Không phụ thuộc EF hay ASP.NET. |
| `KDSO.ChamCong.Data` | net10.0 | EF Core (SQL Server), `DbContext`, cấu hình bảng/cột theo ERD, migrations. **Lớp service** cho mọi thao tác đọc/ghi, có kiểm tra quyền và transaction. |
| `KDSO.ChamCong.Web` | net10.0 | Blazor Server (render mode Interactive Server), ASP.NET Core Identity, các trang theo tab, API `/api/v1` cho Revit. |
| `KDSO.ChamCong.Import` | net10.0 | Ứng dụng dòng lệnh nhập file JSON xuất từ trang cũ. |
| `KDSO.ChamCong.Tests` | net10.0 | xUnit: quy tắc (Core), service và phân quyền (Data, chạy với SQL Server thật). |
| `KDSO.ChamCong.E2E` | net10.0 | Playwright for .NET: hai người dùng (nhân viên và quản lý) trong hai cửa sổ. |

Nguyên tắc: **giao diện Blazor không truy cập `DbContext` trực tiếp.** Mọi thao tác đi qua service trong `Data`. API cho Revit cũng gọi đúng các service đó, nên phân quyền và quy tắc chỉ có một chỗ.

### 8.2 Dữ liệu

- **Giữ nguyên tên:** 22 bảng và tên cột giữ đúng như `db/schema.sql` (snake_case). Cấu hình bằng Fluent API trong `Data`. Tên property C# là PascalCase.
- **Đổi kiểu dữ liệu từ PostgreSQL sang SQL Server:**

  | PostgreSQL | SQL Server |
  |---|---|
  | `text` | `nvarchar` (có độ dài hợp lý; `nvarchar(max)` cho mô tả, ghi chú) |
  | `uuid` | `uniqueidentifier` |
  | `timestamptz` | `datetimeoffset` |
  | `jsonb` | `nvarchar(max)` chứa JSON |
  | `date`, `time`, `numeric`, `boolean`, `char(7)` | `date`, `time`, `decimal`, `bit`, `char(7)` |

- **Hai quan hệ nhiều–nhiều** trong ERD đang lưu dạng mảng. SQL Server không có kiểu mảng, nên đổi thành **bảng nối**:
  - `projects.pm_ids` → `project_managers(project_id, employee_id)`
  - `tasks.assignees` → `task_assignees(task_id, employee_id)`
- **Các mảng còn lại** lưu JSON trong `nvarchar(max)`: `company_settings.categories`, `job_titles`, `holidays`, `ot_rates_day`, `ot_rates_night`, và `tasks.tags`. Đây là danh sách giá trị, không phải quan hệ.
- **Đăng nhập:** dùng ASP.NET Core Identity với khoá kiểu `Guid`. `employees.auth_user_id` trỏ tới `AspNetUsers.Id`. Các bảng `AspNetUsers`, `AspNetRoles`… nằm cạnh 22 bảng nghiệp vụ.
- **Thêm cột `tasks.done_at` (date):** trang mẫu lưu ngày hoàn thành việc (`doneAt`) để tính "Xong trong tháng", nhưng `schema.sql` thiếu cột này. Đây là **đề xuất của tôi**, ghi vào `docs/DECISIONS.md`.
- **Sửa lệch giữa schema và ERD:** mọi chỗ lệch đều ghi vào `docs/DECISIONS.md`, kèm lý do.

### 8.3 Đăng nhập và tài khoản

- **Admin tạo nhân viên** kèm Gmail.
- **Nhân viên kích hoạt tài khoản:** vào trang "Kích hoạt tài khoản", nhập Gmail, rồi **tự đặt mật khẩu lần đầu**. Chỉ kích hoạt được khi Gmail đó có trong danh sách nhân viên, chưa kích hoạt và chưa nghỉ việc. Người ngoài không tự tạo tài khoản được.
- **Quên mật khẩu:** không có email, nên Admin bấm "Đặt lại mật khẩu" cho nhân viên. Tài khoản trở về trạng thái chưa kích hoạt, nhân viên đặt mật khẩu mới.
- **Owner:** chủ hệ thống, Admin cao nhất, không gắn với nhân viên. Owner được tạo khi cài đặt, từ cấu hình `Owner:Email` trong `appsettings`, và ghi vào bảng `owners`.
- **Người nghỉ việc:** có dòng trong `employee_exits` với `last_day` đã qua thì **không đăng nhập được**. Phiên đang mở cũng bị đăng xuất ở lần gọi kế tiếp. Dữ liệu cũ vẫn giữ.
- **Người tạm nghỉ:** đăng nhập bình thường, hiển thị "Tạm nghỉ".

### 8.4 Phân quyền (thay cho RLS của PostgreSQL)

- **`AccessService`** thực hiện đúng các hàm trong `schema.sql`: `me_emp`, `is_owner`, `is_admin`, `manages` (đệ quy theo `manager_id`, hoặc là quản lý chung), `can_view_emp`, `month_locked`.
- **Mọi service** gọi `AccessService` trước khi đọc hoặc ghi. Truy vấn danh sách luôn lọc theo quyền ngay trong câu truy vấn, không lọc sau khi đã lấy về.
- **Quy tắc theo các policy trong `schema.sql`:**
  - Nhân viên xem và sửa dữ liệu của mình, khi tháng chưa khoá hoặc đang được mở lại.
  - Quản lý xem và sửa cấp dưới.
  - Admin, Owner và quản lý chung xem tất cả.
  - Chỉ Admin sửa Cài đặt, nhân viên và số đã chốt, và chỉ Admin mở lại tháng.
- **Tab nào ai thấy** theo `TABS` trong trang mẫu: Tổ chức, Nhân viên và Cài đặt chỉ dành cho quản lý/Admin.
- **Kiểm thử** có bộ test riêng cho phân quyền, gọi thẳng service, tương ứng kịch bản C1–C6 trong `acceptance-tests.md`.

### 8.5 Quy tắc nghiệp vụ

- **Port nguyên văn** từ trang mẫu sang `Core`: `calc`, `calcW`, `wkSeg`, `wkPool`, `summary`, `negH`, `otInfo`, `reqDL`, `lDays`, `lApList`, `approvers`/`apChoices0`, `vis`/`myProj`, `offWhy`, `autoClose`/`snapMonth`. Các hàm này là hàm thuần: nhận dữ liệu và ngày "hôm nay", trả kết quả.
- **Không tự sửa quy tắc.** Chỗ nào nghi sai thì ghi vào `docs/QUESTIONS.md`.
- **Test:** viết từ bảng A1–A11 và B1–B7 trong `acceptance-tests.md`.
- **Thời gian:** "hôm nay" lấy qua `TimeProvider` và múi giờ `Asia/Bangkok`, để test cố định được ngày.
- **Thao tác ghi nhiều bảng chạy trong một transaction.** Ví dụ duyệt đơn nghỉ: cập nhật đơn, ghi các ngày `attendance`, ghi `group_feed` và `notifications`. Hoặc tất cả cùng thành công, hoặc không có gì được ghi.
- **Mọi lần sửa giờ** ghi một dòng `attendance_adjustments`: ai sửa, lúc nào, cũ → mới, lý do. Chấm công hộ dùng `kind = proxy` và gửi thông báo.
- **Tháng đã chốt bị đóng băng:**
  - Bảng công và lương đọc `month_close_rows`, không đọc từ `attendance`.
  - Admin sửa số đã chốt thì ghi `month_close_history`.
  - Khi tháng được mở lại cho một nhân viên, nhân viên sửa thì số chốt tự cập nhật (`syncReopen`) và ô được tô xanh.
  - Chốt tự động sau ngày `ot_close_day` chạy bằng một **dịch vụ nền** (hosted service) kiểm tra mỗi giờ.

### 8.6 Giao diện

- **CSS:** lấy CSS của trang mẫu, gồm chế độ sáng/tối `light-dark()`, đưa vào `wwwroot/css`.
- **Tab:** mỗi tab là một trang Blazor, theo thứ tự `TABS`: Tổng quan, Chấm công, Công việc, Bảng công, Nghỉ phép, Tăng ca, Dự án, Tổ chức, Nhân viên, Cài đặt.
- **Bố cục, câu chữ và màu ô:**
  - Viền cam: nhân viên tự sửa.
  - Viền tím: quản lý/Admin sửa.
  - Viền xanh: sửa khi tháng được mở lại.
  - Đúng như trang mẫu.
- **Hỗ trợ truy cập:** nhãn cho ô nhập, dùng được bằng bàn phím, có viền focus. Trang mẫu đã có phần lớn.
- **Tự cập nhật:** một `ChangeNotifier` (singleton, trong bộ nhớ) phát sự kiện khi `attendance`, `ot_requests`, `leave_requests` hoặc `notifications` thay đổi. Các trang đang mở nghe sự kiện và vẽ lại. Ví dụ: A chấm công thì màn hình của quản lý B cập nhật trong vài giây. Máy chủ chỉ chạy một bản, nên không cần hạ tầng phân tán.

### 8.7 API cho Revit (đợt 3)

- **Đường dẫn** `/api/v1/...`, trả JSON. DTO nằm trong `Core` để add-in dùng chung.
- **Xác thực bằng mã kết nối:** nhân viên tạo "Mã kết nối Revit" trong trang cá nhân. Mã chỉ hiện một lần, máy chủ chỉ lưu bản băm. Add-in gửi mã này trong header `Authorization: Bearer`. Nhân viên thu hồi mã được bất cứ lúc nào. Người nghỉ việc thì mã tự hết hiệu lực. Add-in không phải lưu mật khẩu.
- **Chức năng tối thiểu:**
  - Danh sách dự án mình thấy được.
  - Công việc của mình theo dự án.
  - Đổi trạng thái công việc (`stage`), tích checklist.
  - Ghi giờ làm theo dự án cho một ngày (`time_allocations`), theo cùng quy tắc "tổng phân bổ = giờ làm".
- **Quyền:** giống hệt khi dùng trên web, vì API gọi cùng service.
- **"Tiến độ"** đọc từ dữ liệu đã có trong ERD: trạng thái việc, checklist, giờ dự kiến và giờ đã phân bổ. Không thêm trường mới.

### 8.8 Nhập dữ liệu cũ

- **Lệnh:** `KDSO.ChamCong.Import <export.json> [--with-test-data]`. Đọc file JSON xuất từ trang cũ (Cài đặt → "Xuất toàn bộ dữ liệu (JSON)") và nạp vào tất cả các bảng.
- **Chạy lại không tạo trùng.** Bản ghi đã có thì cập nhật, dựa trên khoá tự nhiên như mã nhân viên, (nhân viên, ngày), mã đơn.
- **Dữ liệu thử:** bản ghi có `sim:1` hoặc `sample:1` chỉ được nhập khi có cờ `--with-test-data`.
- **Kiểm tra:** nhập `reference/sample-state.json` xong thì Bảng công tháng 12/2026 phải khớp trang cũ.

### 8.9 Triển khai

- **`docs/DEPLOY.md`** viết bằng tiếng Việt, từng bước cho người không phải lập trình viên:
  1. Cài .NET Hosting Bundle và bật WebSockets trên IIS (Blazor Server cần).
  2. Tạo database SQL Server và chạy migrations.
  3. Cấu hình `appsettings.Production.json`: chuỗi kết nối, Owner email.
  4. Tạo site trên IIS, dùng HTTPS với chứng chỉ nội bộ.
  5. Nhập dữ liệu cũ.
  6. Owner đăng nhập lần đầu.
- **Bí mật:** chuỗi kết nối và bí mật khác không nằm trong code. Lưu trong `appsettings.Production.json` trên máy chủ (không commit) hoặc biến môi trường.

## 9. Các đợt và tiêu chí hoàn thành

| Đợt | Phạm vi | Xong khi |
|---|---|---|
| **1** | Cấu trúc solution, database và migrations (đủ 22 bảng ngay từ đầu), đăng nhập/kích hoạt, Nhân viên, Chấm công vào/ra (gồm chấm hộ, sửa giờ có lịch sử), Bảng công (đủ quy tắc), Nghỉ phép, Tăng ca, thông báo, tự cập nhật. | Test A1–A11, B1–B7, C1, C2, C4, C6, C7 qua. Build không lỗi. |
| **2** | Dự án, Công việc (Kanban, checklist), Tổng quan, chốt tháng / mở lại / điều chỉnh số chốt, Tổ chức, Cài đặt, công cụ nhập dữ liệu. | Test C3, C5, D1, D2 qua. Bảng công 12/2026 sau khi nhập `sample-state.json` khớp trang cũ. Có `DEPLOY.md`. |
| **3** | API `/api/v1` cho Revit, mã kết nối, DTO dùng chung trong `Core`. | Có test API cho quyền và các chức năng mục 8.7. Một ứng dụng console .NET Framework 4.8 tham chiếu `Core` gọi API thành công. |

## 9a. Các điểm làm rõ sau lượt rà soát (quyết định của người viết, chủ dự án kiểm tra lại)

`schema.sql` và trang mẫu khác nhau ở năm chỗ dưới đây. Theo mục 5, **quy tắc lấy theo trang mẫu**. `schema.sql` chỉ quyết định cách lưu.

1. **Khoá tháng với nhân viên** (theo `locked()` của trang mẫu): nhân viên không sửa được tháng của mình khi đã **gửi bảng công**, hoặc khi đã qua ngày `sub_day` (mặc định ngày 3 tháng sau). Admin mở lại thì sửa được đến hạn `until_date`. Khi tháng đã chốt, `month_close_rows` là số chính thức. `AccessService.MonthLocked` cài theo đúng quy tắc này và có test riêng.
2. **Ai là Admin, ai là quản lý chung:** lưu bằng cờ `employees.is_admin` và `employees.is_gm`, theo schema. Cách tính "ai thấy tất cả" và danh sách người duyệt theo đúng `seniors()`, `approvers()`, `lApList()` của trang mẫu. Công cụ nhập dữ liệu chuyển `cfg.admins` thành `is_admin = true` và `cfg.mgrs` thành `is_gm = true`.
3. **Nhân viên thường** chỉ thấy dự án và công việc mình tham gia (theo `seeP`/`seeT`/`myProj` và business-rules mục 9), **không** theo policy "mọi thành viên đọc hết" của `schema.sql`. Quy tắc này áp dụng cả cho API Revit.
4. **Cấu hình thiếu cột:** thêm vào `company_settings` các cột `sub_day`, `sub_from`, `ot_req_days`, `ot_appr_days` (chỉ thêm, không đổi tên cột cũ, và ghi vào `DECISIONS.md`). Bỏ `link` (link artifact cũ) và `ltv` (phiên bản danh mục loại nghỉ trong trình duyệt), vì không cần khi dữ liệu nằm trên máy chủ.
5. **Owner:** `Owner:Email` trong `appsettings` được ghi vào bảng `owners` khi khởi động. Owner đặt mật khẩu lần đầu qua cùng trang kích hoạt (xem mục 8.3). Muốn thêm owner thì thêm dòng vào bảng `owners`. Đợt này không có giao diện cho việc đó.
6. **Ngày "hôm nay" khi so sánh với trang cũ:** test so sánh Bảng công 12/2026 cố định hôm nay là **2026-12-10**, khớp kịch bản B6 ("đến 09/12").

## 10. Để lập trình viên tự quyết

- Thư viện EF Core cụ thể, cách đặt tên migration, cách tổ chức thư mục trong từng project.
- Độ dài `nvarchar` cho từng cột.
- Cách test service với SQL Server: LocalDB, một database test trên máy, hoặc Testcontainers.
- Chia component Blazor, chia file CSS.
- Định dạng log.
- Ghi mọi quyết định đáng kể vào `docs/DECISIONS.md` của repo mới.
