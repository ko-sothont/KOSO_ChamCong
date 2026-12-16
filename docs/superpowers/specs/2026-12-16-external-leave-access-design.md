# Nghỉ phép từ ngoài công ty qua Cloudflare Tunnel — thiết kế

## Mục đích
Nhân viên không ở công ty (không cùng LAN) vẫn gửi / huỷ / xem đơn nghỉ phép, quản lý và Admin vẫn duyệt được.
Web chấm công tiếp tục chạy trên máy chủ nội bộ (IIS + SQL Server); không thêm database, không đồng bộ.

## Phương án (chủ dự án đã chọn)
| Phương án | Đánh đổi |
|---|---|
| **Mở riêng trang Nghỉ phép qua Cloudflare Tunnel** (chọn) | Không đồng bộ, không viết lại quy tắc; máy chủ nội bộ nhận kết nối từ internet ở vài đường dẫn. |
| Module nghỉ phép riêng trên máy chủ thuê + đồng bộ | Máy chủ nội bộ không lộ ra ngoài; tốn công đồng bộ hai chiều, dễ lệch dữ liệu. |

## Người dùng thấy gì
- Địa chỉ ngoài `https://nghiphep.<tên-miền>` (cấu hình `ExternalAccess:Host`), đăng nhập cùng email và mật khẩu.
- Chỉ tab **Nghỉ phép** (kèm chuông thông báo, đăng xuất). Kích hoạt tài khoản (`/kich-hoat`) dùng được từ ngoài.
- Mọi trang khác hiện: "Chức năng này chỉ dùng trong mạng công ty." kèm link về Nghỉ phép. `/` chuyển về `/nghi-phep`.
- Trong LAN mọi thứ như cũ.

## Hai lớp giới hạn
1. **Cloudflare ingress**: chỉ chuyển tiếp đường dẫn được phép, còn lại `http_status:404`. Tệp mẫu `deploy/cloudflared/config.yml`.
2. **Trong web** (bắt buộc, vì Blazor Server chuyển trang qua kết nối SignalR, không qua HTTP):
   - Middleware: yêu cầu "từ ngoài" tới đường dẫn ngoài danh sách cho phép → 404; `/` → chuyển `/nghi-phep`.
   - Router: trang không được phép (theo kiểu component) → hiện thông báo chỉ dùng trong mạng công ty.
   - Menu chỉ còn Nghỉ phép.

**Nhận biết "từ ngoài"**: Host trùng `ExternalAccess:Host`, hoặc có header `Cf-Connecting-IP` khi yêu cầu đến từ máy chạy cloudflared
(loopback hoặc `ExternalAccess:TunnelProxies`). Trong phiên Blazor, kết quả tính một lần từ yêu cầu mở kết nối rồi giữ cho cả phiên.

**Đường dẫn được phép từ ngoài**: `/nghi-phep`, `/dang-nhap`, `/kich-hoat`, `/dang-xuat`, `/account/login`, `/account/activate`,
`/not-found`, `/Error`, `/_framework/*`, `/_blazor*`, `/_content/*`, tệp tĩnh `.css .js .mjs .map .png .svg .ico .woff .woff2 .webmanifest`
(không gồm `.html`, ví dụ trang ERD).

**Giao thức**: cloudflared gửi http tới cổng nội bộ 127.0.0.1:8080 trên IIS; yêu cầu từ tunnel được coi là https (không lặp chuyển hướng, cookie vẫn Secure).

## Bảo mật đăng nhập
- Đã có: khoá tài khoản sau 10 lần sai.
- Thêm: giới hạn POST `/account/login` và `/account/activate` theo IP: 10 lần / 5 phút. IP lấy từ `Cf-Connecting-IP` chỉ khi
  yêu cầu đến từ máy chạy cloudflared, ngược lại lấy IP kết nối. Quá giới hạn → về trang đăng nhập với thông báo
  "Bạn thử quá nhiều lần. Hãy đợi vài phút rồi thử lại."
- Tuỳ chọn trong hướng dẫn: Cloudflare Access (mã qua email) trước trang đăng nhập.

## Hướng dẫn (docs/DEPLOY.md, tiếng Việt)
Mua tên miền trên Cloudflare, tạo tunnel có tên, cài `cloudflared` thành dịch vụ Windows, tệp cấu hình mẫu với ingress theo đường dẫn,
đặt `ExternalAccess:Host`, kiểm tra từ điện thoại dùng 4G, tuỳ chọn Cloudflare Access.

## Không làm
Đồng bộ dữ liệu, database thứ hai, mở chức năng khác ra internet.

## Để lại cho người làm
Tên class, vị trí middleware, cách render thông báo chặn.
