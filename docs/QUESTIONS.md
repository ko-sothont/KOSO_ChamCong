# Câu hỏi mở

## Từ công cụ nhập dữ liệu (T4)

Kết quả so Bảng công 12/2026 sau khi nhập `sample-state.json` (hôm nay 10/12/2026): **khớp hoàn toàn** chữ trong ô, màu ô và các cột tổng của 15 nhân viên. Các điểm dưới đây chưa lộ ra với dữ liệu mẫu nhưng sẽ khác trang cũ với dữ liệu khác. Chưa sửa quy tắc, chờ chủ dự án quyết.

1. **Hạn duyệt OT tính theo ngày gửi lệnh thay vì ngày tăng ca.** Trang mẫu `otInfo` lấy `r.otReq.ds` (ngày OT) + ngày `otCloseDay` tháng sau. `AttendanceService.ToInput` đưa `OtRequestDate = RequestedAt.Date` (lúc gửi). Lệnh OT ngày 30/11 gửi ngày 01/12 sẽ hết hạn muộn hơn một tháng so với trang cũ. Đề xuất: dùng `WorkDate`.
2. **Viền ô khi lần sửa giờ không có người sửa.** Trang mẫu `adjK`: `adj` không có `by` → không tô viền; `by:"owner"` → tím. Trong DB cả hai đều là `by_emp = NULL` nên web tô tím cả hai. Dữ liệu cũ có loại `adj` không `by` (ví dụ NV006 ngày 07/12). Có cần phân biệt không (ví dụ thêm giá trị riêng cho "không rõ")?
3. **Ngày đi làm lại dự kiến của tạm nghỉ.** Trang mẫu `pauseOn` chỉ dùng `p.end` (ngày đi làm lại thật); `to` chỉ để hiển thị. `AccessService.PauseOn` dùng `EndedOn ?? ToDate`, nên sau ngày dự kiến mà chưa bấm "Đi làm lại" thì web coi là đang làm, trang cũ vẫn coi là tạm nghỉ.
4. **Quản lý cấp cao (`cfg.mgrs`) có quản lý trực tiếp.** Trang mẫu `seniors()` gồm cả người trong `cfg.mgrs` dù họ có `mgr`. Web lưu thành `is_gm` nhưng `Seniors()` chỉ tính người `manager_id IS NULL`. Người như vậy sẽ mất quyền xem toàn bộ. Có nên bỏ điều kiện `manager_id IS NULL` cho `is_gm` đến từ `cfg.mgrs` không?
5. **Phân bổ giờ theo công việc.** `alloc[].t` (mã công việc) không có cột trong `time_allocations`; khi nhập chỉ giữ dự án của công việc đó. Thống kê "giờ đã ghi theo công việc" (`tlogged`) sẽ mất phần dữ liệu cũ. Có cần thêm cột `task_id` không (cần migration, ngoài phạm vi T4)?

## T3 Tổng quan / Tổ chức / Cài đặt

1. Sơ đồ tổ chức: `kids()` và `underOf()` của trang mẫu lấy cả người đã nghỉ việc, nên người nghỉ việc vẫn hiện trong cây dưới quản lý cũ (chỉ các khung Quản lý chung / PM / Chưa xếp mới lọc `notLeft`). Bản web giữ nguyên như trang mẫu. Có nên ẩn người nghỉ việc khỏi cây không?
1. Tổng quan "N ngày ra muộn chưa xác nhận OT": trang mẫu bỏ qua ngày có `otSkip` (nhân viên bấm "không tính OT"); ERD không có cột này nên bản web chưa bỏ qua được. Cần thêm cột hay bỏ tính năng?
1. Cảnh báo hợp đồng (`cState`): trang mẫu dùng mã `tv/xd/kx/cv`, còn `employees.contract_type` hiện là chữ tự do. Bản web coi `kx` hoặc chữ chứa "không thời hạn" / "không xác định" là hợp đồng không thời hạn. Có nên chuyển `contract_type` thành danh sách mã cố định?
1. Quỹ phép năm: trang mẫu có `e.al` riêng từng người (nhập ở Tăng ca → Quỹ phép), ERD chỉ có `company_settings.annual_leave_days`. Tổng quan đang dùng mức chung.
## T1 Dự án / Công việc

1. **Giờ chấm công gắn vào việc (`tlogged`).** Trang mẫu lưu `alloc[].t` (mã công việc) nên thẻ việc hiện "x / y giờ" và hộp thoại việc có dòng "Đã ghi … giờ chấm công". Bảng `time_allocations` trong ERD không có cột `task_id`, nên bản web chỉ phân bổ theo dự án + hạng mục; số giờ trên thẻ việc luôn là 0 và ô chọn phân bổ không liệt kê công việc. Có thêm cột `time_allocations.task_id` (khoá ngoại `tasks.id`, set null) không? Cần một migration.
2. **"Tổng phân bổ = giờ làm" chặn hay chỉ cảnh báo?** Trang mẫu (`alUpd`) chỉ tô đỏ tổng khi lệch, vẫn cho lưu. `business-rules.md` ghi "phải bằng". Bản web đang **chặn** khi có dòng phân bổ mà tổng lệch quá 0,01 giờ (không có dòng nào thì vẫn lưu được).
3. **Tổng cần phân bổ không gồm OT.** `alTot` của trang mẫu tính `wh(edRec)`, mà `edRec` không mang lệnh OT, nên ngày có OT được duyệt: phân bổ mặc định lúc ra ca = giờ làm + OT, nhưng hộp thoại sửa lại đòi tổng = giờ làm không OT. Bản web giữ đúng như trang mẫu. Có nên tính cả OT không?
4. **Xoá dự án.** Trang mẫu giữ mã dự án cũ trong `alloc` và hiện dòng "Dự án đã xoá". Với khoá ngoại `on delete set null`, giờ đã phân bổ chuyển thành "Việc nội bộ"; lệnh OT của dự án bị bỏ liên kết dự án. Chấp nhận được không, hay chỉ cho chuyển trạng thái "Hoàn thành"?
5. **Quyền sửa công việc.** Trang mẫu cho mọi người sửa/xoá mọi việc. Bản web: ai cũng tạo được việc; sửa, đổi cột, xoá chỉ khi thấy được việc đó (`seeT`).

## T2 Chốt tháng

1. **Dòng chốt cho ai?** `snapMonth` của trang mẫu chụp **mọi** nhân viên (cả người đã nghỉ việc từ lâu, chưa vào làm), nên bảng "Tổng hợp công" tháng đã chốt hiện cả họ với số 0. Bản web chỉ chụp nhân viên có mặt trong tháng (giống `inMonth`). Giữ như vậy?
1. **Điều kiện gửi bảng công.** Trang mẫu chặn nút "Gửi" khi còn ngày ra muộn chưa xác nhận OT (`lateDays`, cần trường `otSkip`) hoặc giờ chưa phân bổ dự án (`unAlloc`). Bảng `attendance` không có `otSkip`, phân bổ giờ do T1 làm; bản web hiện chỉ chặn khi còn OT chờ duyệt chưa nhắc. Cần thêm cột `ot_skip` và nối `unAlloc` sau khi gộp T1?
1. **Ô xanh và "Chốt lại".** Trang mẫu: nhân viên sửa trong thời gian mở lại thì `from` của ô xanh giữ giá trị trước lần sửa **đầu tiên**; "Chốt lại" thay toàn bộ dòng chốt (mất cả dấu Admin đã điều chỉnh). Bản web làm đúng như vậy; xác nhận đây là ý muốn.
1. **Quản lý sửa giờ cấp dưới trong tháng đã khoá.** Trang mẫu chỉ cho Admin hoặc chính nhân viên sửa (`mine`); bản web (Đợt 1) cho cả quản lý, và khoá tháng chỉ áp cho nhân viên tự sửa. Giữ quyền của quản lý?

## T4 Gộp với module cũ (ERD)

1. **Cột bắt buộc / mặc định.** ERD module cũ chưa ghi cột nào được để trống và giá trị mặc định (ví dụ `users.type`, `projects.public`, `projects.active`). Bản web đặt: `type = "User"`, `status = 1`, `admin = 0`, `active = 1`, `public = 0`, `workspace_type = "project"`, các cột còn lại cho phép trống. Cần đối chiếu với database thật của module cũ trước khi gộp.
1. **`projects.status_code` nghĩa là gì?** Bản web không dùng; trạng thái dự án (đang chạy / tạm dừng / xong) nằm ở `project_profiles.status`. Nếu module cũ có bảng mã trạng thái thì có thể map sang.
1. **Mật khẩu của module cũ.** `users.hashed_password`, `salt`, `password_type` được giữ chỗ nhưng bản web vẫn đăng nhập bằng tài khoản riêng (ASP.NET Identity, liên kết qua `AspNetUsers.user_id`). Muốn dùng chung một mật khẩu với module cũ thì cần biết cách module cũ băm mật khẩu.
1. **Người dùng module cũ không có hồ sơ nhân viên.** Sau khi gộp, người chỉ có dòng `users` (không có `employee_profiles`) không hiện trong chấm công; họ vẫn làm thành viên dự án được. Có cần tạo hồ sơ nhân viên cho họ không?
