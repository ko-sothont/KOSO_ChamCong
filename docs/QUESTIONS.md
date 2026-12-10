# Câu hỏi mở

- (T3) Sơ đồ tổ chức: `kids()` và `underOf()` của trang mẫu lấy cả người đã nghỉ việc, nên người nghỉ việc vẫn hiện trong cây dưới quản lý cũ (chỉ các khung Quản lý chung / PM / Chưa xếp mới lọc `notLeft`). Bản web giữ nguyên như trang mẫu. Có nên ẩn người nghỉ việc khỏi cây không?
- (T3) Tổng quan "N ngày ra muộn chưa xác nhận OT": trang mẫu bỏ qua ngày có `otSkip` (nhân viên bấm "không tính OT"); ERD không có cột này nên bản web chưa bỏ qua được. Cần thêm cột hay bỏ tính năng?
- (T3) Cảnh báo hợp đồng (`cState`): trang mẫu dùng mã `tv/xd/kx/cv`, còn `employees.contract_type` hiện là chữ tự do. Bản web coi `kx` hoặc chữ chứa "không thời hạn" / "không xác định" là hợp đồng không thời hạn. Có nên chuyển `contract_type` thành danh sách mã cố định?
- (T3) Quỹ phép năm: trang mẫu có `e.al` riêng từng người (nhập ở Tăng ca → Quỹ phép), ERD chỉ có `company_settings.annual_leave_days`. Tổng quan đang dùng mức chung.
