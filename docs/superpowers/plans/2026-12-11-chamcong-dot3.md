# Đợt 3: API cho Revit — kế hoạch

**Goal:** add-in Revit đọc/ghi dự án, công việc, tiến độ và giờ phân bổ qua `/api/v1`, xác thực bằng mã kết nối.

**Spec:** `docs/superpowers/specs/2026-12-10-chamcong-csharp-design.md` §8.7, §9 (Đợt 3).

## Global constraints
- DTO và đường dẫn nằm trong `KDSO.ChamCong.Core` (netstandard2.0, không thêm package) → add-in Revit 2024 (.NET Framework 4.8) và 2025+ (.NET 8) dùng chung.
- API gọi đúng các service của web (`ProjectService`, `TaskService`, `AccessService`), nên quyền và quy tắc chỉ có một chỗ.
- Mã kết nối: hiện một lần, máy chủ chỉ lưu SHA-256; thu hồi được; người nghỉ việc → mã hết hiệu lực.
- Ngày truyền dạng chuỗi `yyyy-MM-dd` (giờ Việt Nam), tránh lệch múi giờ giữa các bộ JSON.
- Thông báo lỗi tiếng Việt, JSON `{ "error": "..." }`; 401 thiếu/sai mã, 403 không có quyền, 400 sai dữ liệu/quy tắc.

## Tasks
1. **Core/Api**: `ApiRoutes`, DTO (`MeDto`, `ProjectDto`, `TaskDto`, `ChecklistItemDto`, `DayAllocationDto`, `AllocationRowDto`, các request, `ApiError`).
2. **Mã kết nối**: bảng `api_tokens` (migration), `ApiTokenService` (tạo/liệt kê/thu hồi/kiểm tra), trang `/ket-noi-revit` (mở từ tên người dùng trên thanh trên).
3. **Xác thực**: scheme `RevitToken` (header `Authorization: Bearer kdso_…`), `WebUserContext` dùng người dùng của request API.
4. **Endpoints** `/api/v1`: `GET me`, `GET projects`, `GET projects/{id}/tasks?mine=`, `PUT tasks/{id}/stage`, `PUT tasks/{id}/checklist/{index}`, `GET/PUT allocations/{date}`.
5. **Test**: `WebApplicationFactory` trên LocalDB: 401 (thiếu, sai, thu hồi, nghỉ việc), phạm vi thấy dự án/việc, 403 khi sửa việc không thấy, checklist, quy tắc "tổng phân bổ = giờ làm".
6. **Console .NET Framework 4.8** `tools/KDSO.ChamCong.RevitApiDemo` tham chiếu Core, gọi API thật.
7. Tài liệu: `docs/REVIT-API.md` (tiếng Việt), DECISIONS.

## Review focus
- Mã của người đã nghỉ việc vẫn còn trong DB → phải bị từ chối dù chưa thu hồi.
- Cookie đăng nhập web không được dùng để gọi API (chỉ mã kết nối).
- Trang lỗi HTML (status code pages) không được chen vào phản hồi API.
- Index checklist ngoài phạm vi → 400, không lỗi 500.
- Ngày sai định dạng → 400.
