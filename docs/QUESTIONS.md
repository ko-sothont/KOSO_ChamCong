# Câu hỏi mở

<<<<<<< HEAD
## Từ công cụ nhập dữ liệu (T4)

Kết quả so Bảng công 12/2026 sau khi nhập `sample-state.json` (hôm nay 10/12/2026): **khớp hoàn toàn** chữ trong ô, màu ô và các cột tổng của 15 nhân viên. Các điểm dưới đây chưa lộ ra với dữ liệu mẫu nhưng sẽ khác trang cũ với dữ liệu khác. Chưa sửa quy tắc, chờ chủ dự án quyết.

1. **Hạn duyệt OT tính theo ngày gửi lệnh thay vì ngày tăng ca.** Trang mẫu `otInfo` lấy `r.otReq.ds` (ngày OT) + ngày `otCloseDay` tháng sau. `AttendanceService.ToInput` đưa `OtRequestDate = RequestedAt.Date` (lúc gửi). Lệnh OT ngày 30/11 gửi ngày 01/12 sẽ hết hạn muộn hơn một tháng so với trang cũ. Đề xuất: dùng `WorkDate`.
2. **Viền ô khi lần sửa giờ không có người sửa.** Trang mẫu `adjK`: `adj` không có `by` → không tô viền; `by:"owner"` → tím. Trong DB cả hai đều là `by_emp = NULL` nên web tô tím cả hai. Dữ liệu cũ có loại `adj` không `by` (ví dụ NV006 ngày 07/12). Có cần phân biệt không (ví dụ thêm giá trị riêng cho "không rõ")?
3. **Ngày đi làm lại dự kiến của tạm nghỉ.** Trang mẫu `pauseOn` chỉ dùng `p.end` (ngày đi làm lại thật); `to` chỉ để hiển thị. `AccessService.PauseOn` dùng `EndedOn ?? ToDate`, nên sau ngày dự kiến mà chưa bấm "Đi làm lại" thì web coi là đang làm, trang cũ vẫn coi là tạm nghỉ.
4. **Quản lý cấp cao (`cfg.mgrs`) có quản lý trực tiếp.** Trang mẫu `seniors()` gồm cả người trong `cfg.mgrs` dù họ có `mgr`. Web lưu thành `is_gm` nhưng `Seniors()` chỉ tính người `manager_id IS NULL`. Người như vậy sẽ mất quyền xem toàn bộ. Có nên bỏ điều kiện `manager_id IS NULL` cho `is_gm` đến từ `cfg.mgrs` không?
5. **Phân bổ giờ theo công việc.** `alloc[].t` (mã công việc) không có cột trong `time_allocations`; khi nhập chỉ giữ dự án của công việc đó. Thống kê "giờ đã ghi theo công việc" (`tlogged`) sẽ mất phần dữ liệu cũ. Có cần thêm cột `task_id` không (cần migration, ngoài phạm vi T4)?
=======
- (T3) Sơ đồ tổ chức: `kids()` và `underOf()` của trang mẫu lấy cả người đã nghỉ việc, nên người nghỉ việc vẫn hiện trong cây dưới quản lý cũ (chỉ các khung Quản lý chung / PM / Chưa xếp mới lọc `notLeft`). Bản web giữ nguyên như trang mẫu. Có nên ẩn người nghỉ việc khỏi cây không?
- (T3) Tổng quan "N ngày ra muộn chưa xác nhận OT": trang mẫu bỏ qua ngày có `otSkip` (nhân viên bấm "không tính OT"); ERD không có cột này nên bản web chưa bỏ qua được. Cần thêm cột hay bỏ tính năng?
- (T3) Cảnh báo hợp đồng (`cState`): trang mẫu dùng mã `tv/xd/kx/cv`, còn `employees.contract_type` hiện là chữ tự do. Bản web coi `kx` hoặc chữ chứa "không thời hạn" / "không xác định" là hợp đồng không thời hạn. Có nên chuyển `contract_type` thành danh sách mã cố định?
- (T3) Quỹ phép năm: trang mẫu có `e.al` riêng từng người (nhập ở Tăng ca → Quỹ phép), ERD chỉ có `company_settings.annual_leave_days`. Tổng quan đang dùng mức chung.
>>>>>>> dot2/org
