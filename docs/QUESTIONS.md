# Câu hỏi mở

## T1 Dự án / Công việc

1. **Giờ chấm công gắn vào việc (`tlogged`).** Trang mẫu lưu `alloc[].t` (mã công việc) nên thẻ việc hiện "x / y giờ" và hộp thoại việc có dòng "Đã ghi … giờ chấm công". Bảng `time_allocations` trong ERD không có cột `task_id`, nên bản web chỉ phân bổ theo dự án + hạng mục; số giờ trên thẻ việc luôn là 0 và ô chọn phân bổ không liệt kê công việc. Có thêm cột `time_allocations.task_id` (khoá ngoại `tasks.id`, set null) không? Cần một migration.
2. **"Tổng phân bổ = giờ làm" chặn hay chỉ cảnh báo?** Trang mẫu (`alUpd`) chỉ tô đỏ tổng khi lệch, vẫn cho lưu. `business-rules.md` ghi "phải bằng". Bản web đang **chặn** khi có dòng phân bổ mà tổng lệch quá 0,01 giờ (không có dòng nào thì vẫn lưu được).
3. **Tổng cần phân bổ không gồm OT.** `alTot` của trang mẫu tính `wh(edRec)`, mà `edRec` không mang lệnh OT, nên ngày có OT được duyệt: phân bổ mặc định lúc ra ca = giờ làm + OT, nhưng hộp thoại sửa lại đòi tổng = giờ làm không OT. Bản web giữ đúng như trang mẫu. Có nên tính cả OT không?
4. **Xoá dự án.** Trang mẫu giữ mã dự án cũ trong `alloc` và hiện dòng "Dự án đã xoá". Với khoá ngoại `on delete set null`, giờ đã phân bổ chuyển thành "Việc nội bộ"; lệnh OT của dự án bị bỏ liên kết dự án. Chấp nhận được không, hay chỉ cho chuyển trạng thái "Hoàn thành"?
5. **Quyền sửa công việc.** Trang mẫu cho mọi người sửa/xoá mọi việc. Bản web: ai cũng tạo được việc; sửa, đổi cột, xoá chỉ khi thấy được việc đó (`seeT`).
