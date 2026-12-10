# Câu hỏi mở

1. **(T2) Dòng chốt cho ai?** `snapMonth` của trang mẫu chụp **mọi** nhân viên (cả người đã nghỉ việc từ lâu, chưa vào làm), nên bảng "Tổng hợp công" tháng đã chốt hiện cả họ với số 0. Bản web chỉ chụp nhân viên có mặt trong tháng (giống `inMonth`). Giữ như vậy?
2. **(T2) Điều kiện gửi bảng công.** Trang mẫu chặn nút "Gửi" khi còn ngày ra muộn chưa xác nhận OT (`lateDays`, cần trường `otSkip`) hoặc giờ chưa phân bổ dự án (`unAlloc`). Bảng `attendance` không có `otSkip`, phân bổ giờ do T1 làm; bản web hiện chỉ chặn khi còn OT chờ duyệt chưa nhắc. Cần thêm cột `ot_skip` và nối `unAlloc` sau khi gộp T1?
3. **(T2) Ô xanh và "Chốt lại".** Trang mẫu: nhân viên sửa trong thời gian mở lại thì `from` của ô xanh giữ giá trị trước lần sửa **đầu tiên**; "Chốt lại" thay toàn bộ dòng chốt (mất cả dấu Admin đã điều chỉnh). Bản web làm đúng như vậy; xác nhận đây là ý muốn.
4. **(T2) Quản lý sửa giờ cấp dưới trong tháng đã khoá.** Trang mẫu chỉ cho Admin hoặc chính nhân viên sửa (`mine`); bản web (Đợt 1) cho cả quản lý, và khoá tháng chỉ áp cho nhân viên tự sửa. Giữ quyền của quản lý?
