# Hướng dẫn cài đặt web chấm công KDSO trên máy chủ nội bộ

Tài liệu này dành cho người cài đặt, không cần biết lập trình. Làm lần lượt từng bước. Chỗ nào có chữ `như thế này` là lệnh hoặc nội dung cần gõ/chép nguyên văn.

Kết quả cuối cùng: nhân viên trong mạng LAN mở trình duyệt, vào `https://chamcong.kdso.local` (tên do bạn đặt), đăng nhập bằng Gmail và mật khẩu.

## 0. Chuẩn bị

| Cần có | Ghi chú |
|---|---|
| Máy chủ Windows Server 2019 trở lên | Có IIS. Nên có ít nhất 4 GB RAM. |
| SQL Server 2019 trở lên | Bản Express cũng được (miễn phí). Có thể cài cùng máy chủ web. |
| Quyền Administrator trên máy chủ | Để cài phần mềm và cấu hình IIS. |
| Một máy có mã nguồn và .NET 10 SDK | Để đóng gói (publish) ứng dụng. Có thể là máy lập trình viên. |
| Tệp JSON dữ liệu cũ | Trên trang chấm công cũ: **Cài đặt → "Xuất toàn bộ dữ liệu (JSON)"**. |
| Gmail của chủ hệ thống (Owner) | Người quản trị cao nhất, ví dụ `giamdoc.kdso@gmail.com`. |

## 1. Bật IIS và WebSockets

Web dùng Blazor Server, **bắt buộc phải bật WebSockets**, nếu không trang sẽ báo mất kết nối liên tục.

1. Mở **Server Manager** → **Manage** → **Add Roles and Features**.
2. Bấm **Next** đến mục **Server Roles**, tích **Web Server (IIS)**.
3. Mở rộng **Web Server (IIS) → Web Server → Application Development**, tích **WebSocket Protocol**.
4. Bấm **Next** rồi **Install**. Chờ xong.

## 2. Cài .NET 10 Hosting Bundle

1. Trên trang tải .NET của Microsoft (`https://dotnet.microsoft.com/download/dotnet/10.0`), mục **ASP.NET Core Runtime**, tải **Hosting Bundle** cho Windows.
2. Chạy tệp vừa tải, bấm **Install**.
3. Khởi động lại IIS: mở **Command Prompt (Run as administrator)** và gõ:

   ```
   iisreset
   ```

## 3. Tạo database SQL Server

1. Mở **SQL Server Management Studio (SSMS)**, đăng nhập vào máy chủ SQL.
2. Chuột phải **Databases** → **New Database...**, đặt tên `KdsoChamCong`, bấm **OK**.

Không cần tạo bảng. **Ứng dụng tự tạo và cập nhật bảng (migrations) mỗi khi khởi động.** Công cụ nhập dữ liệu cũng tự làm việc này nếu chạy trước.

Quyền truy cập database cho web (cách dùng tài khoản Windows của IIS, không cần mật khẩu):

1. Trong SSMS: **Security → Logins** → chuột phải **New Login...**
2. **Login name**: `IIS APPPOOL\KdsoChamCong` (đúng tên Application Pool tạo ở bước 6). Chọn **Windows authentication**.
3. Trang **User Mapping**: tích database `KdsoChamCong`, ở dưới tích **db_owner** (cần quyền này để ứng dụng tự tạo bảng). Bấm **OK**.

Nếu SQL Server nằm ở máy khác, dùng tài khoản SQL (SQL Server authentication) thay cho cách trên, và ghi tên đăng nhập/mật khẩu vào chuỗi kết nối ở bước 5.

## 4. Đóng gói ứng dụng (publish)

Trên máy có mã nguồn, mở **Command Prompt** tại thư mục mã nguồn (`KDSO.ChamCong`) và chạy:

```
dotnet publish src/KDSO.ChamCong.Web -c Release -o publish\web
dotnet publish src/KDSO.ChamCong.Import -c Release -o publish\import
```

Chép hai thư mục `publish\web` và `publish\import` sang máy chủ, ví dụ:

- `C:\inetpub\KdsoChamCong` ← nội dung của `publish\web`
- `C:\KdsoTools\Import` ← nội dung của `publish\import`

## 5. Tệp cấu hình `appsettings.Production.json`

Trong `C:\inetpub\KdsoChamCong`, tạo tệp mới tên `appsettings.Production.json` (Notepad → Save As → chọn **All files**, mã hoá **UTF-8**) với nội dung:

```json
{
  "ConnectionStrings": {
    "Default": "Server=localhost;Database=KdsoChamCong;Trusted_Connection=True;TrustServerCertificate=True"
  },
  "Owner": {
    "Email": "giamdoc.kdso@gmail.com"
  }
}
```

- `Server=localhost`: đổi thành tên máy SQL, ví dụ `SRV-SQL` hoặc `SRV-SQL\SQLEXPRESS` nếu dùng bản Express.
- Nếu dùng tài khoản SQL: thay `Trusted_Connection=True` bằng `User Id=kdso_web;Password=...`.
- `Owner:Email`: Gmail của chủ hệ thống, viết chữ thường.

**Bảo mật:** tệp này chứa chuỗi kết nối (có thể có mật khẩu). **Không gửi qua chat/email, không đưa lên Git.** Chỉ để trên máy chủ. Có thể dùng biến môi trường thay cho tệp: `ConnectionStrings__Default` và `Owner__Email`.

## 6. Tạo site trên IIS

1. Mở **IIS Manager** (gõ `inetmgr` vào Start).
2. **Application Pools** → **Add Application Pool...**
   - Name: `KdsoChamCong`
   - .NET CLR version: **No Managed Code**
   - Bấm **OK**.
3. Chọn pool `KdsoChamCong` → **Advanced Settings...**
   - **Load User Profile** = `True` (để giữ phiên đăng nhập khi khởi động lại).
   - **Start Mode** = `AlwaysRunning`, **Idle Time-out (minutes)** = `0` (để không bị tắt khi không ai dùng).
4. **Sites** → **Add Website...**
   - Site name: `KdsoChamCong`
   - Application pool: `KdsoChamCong`
   - Physical path: `C:\inetpub\KdsoChamCong`
   - Binding: tạm chọn **http**, port `80`, Host name `chamcong.kdso.local` (đổi HTTPS ở bước 7).
5. Cấp quyền ghi thư mục log: chuột phải `C:\inetpub\KdsoChamCong` → **Properties → Security → Edit → Add**, gõ `IIS APPPOOL\KdsoChamCong`, cho quyền **Modify**.
6. Bật ghi log ra tệp: mở `C:\inetpub\KdsoChamCong\web.config` bằng Notepad, ở dòng `<aspNetCore ...>` sửa `stdoutLogEnabled="false"` thành `stdoutLogEnabled="true"` (giữ `stdoutLogFile=".\logs\stdout"`). Tạo thư mục `C:\inetpub\KdsoChamCong\logs`.
7. Nhờ quản trị mạng thêm bản ghi DNS `chamcong.kdso.local` trỏ về IP máy chủ (hoặc dùng thẳng tên máy chủ).

## 7. HTTPS với chứng chỉ nội bộ

Đăng nhập bằng mật khẩu nên **phải dùng HTTPS**.

**Cách A (khuyên dùng, nếu công ty có Active Directory Certificate Services):** trong IIS Manager, chọn tên máy chủ → **Server Certificates** → **Create Domain Certificate...**, Common name `chamcong.kdso.local`. Máy tính trong domain tự tin chứng chỉ này.

**Cách B (không có AD CS):** mở **PowerShell (Run as administrator)**:

```powershell
New-SelfSignedCertificate -DnsName "chamcong.kdso.local" -CertStoreLocation "cert:\LocalMachine\My" -NotAfter (Get-Date).AddYears(5)
```

Sau đó xuất chứng chỉ (không kèm khoá bí mật) từ **certlm.msc → Personal → Certificates** và cài vào **Trusted Root Certification Authorities** trên từng máy nhân viên (hoặc phát bằng Group Policy). Nếu không, trình duyệt sẽ cảnh báo "không an toàn".

Gắn chứng chỉ vào site:

1. IIS Manager → site `KdsoChamCong` → **Bindings...** → **Add...**
2. Type **https**, Port `443`, Host name `chamcong.kdso.local`, SSL certificate: chọn chứng chỉ vừa tạo. **OK**.
3. Giữ binding http (port 80): ứng dụng tự chuyển http sang https.

## 8. Khởi động lần đầu

1. IIS Manager → site `KdsoChamCong` → **Start** (hoặc **Restart**).
2. Mở trình duyệt trên máy chủ, vào `https://chamcong.kdso.local`. Lần đầu có thể chậm vài giây vì ứng dụng đang tạo bảng.
3. Thấy trang **Đăng nhập** là cài đặt thành công.

Nếu lỗi `HTTP Error 500.30` hoặc `500.19`: mở tệp mới nhất trong `C:\inetpub\KdsoChamCong\logs` để xem nguyên nhân (thường là sai chuỗi kết nối, thiếu quyền database ở bước 3, hoặc chưa cài Hosting Bundle).

## 9. Nhập dữ liệu từ trang cũ

Làm **một lần, trước khi nhân viên bắt đầu dùng web mới**.

1. Chép tệp JSON đã xuất (bước 0) lên máy chủ, ví dụ `C:\KdsoTools\chamcong-export.json`.
2. Mở **Command Prompt** tại `C:\KdsoTools\Import` và chạy (thay chuỗi kết nối giống bước 5):

   ```
   KDSO.ChamCong.Import.exe C:\KdsoTools\chamcong-export.json --connection "Server=localhost;Database=KdsoChamCong;Trusted_Connection=True;TrustServerCertificate=True"
   ```

   Lưu ý: lệnh này chạy bằng tài khoản Windows của bạn, nên tài khoản đó cần quyền **db_owner** trên database (hoặc dùng tài khoản SQL trong chuỗi kết nối).

3. Chương trình in bảng số dòng đã nhập cho từng bảng, các dòng bị bỏ qua và lưu ý. Nếu có lỗi, **không có dữ liệu nào của lần nhập đó được ghi**: sửa nguyên nhân rồi chạy lại.

Điều cần biết:

- **Chạy lại không tạo trùng.** Dòng đã có thì được cập nhật theo tệp. Vì vậy **không nhập lại tệp cũ sau khi mọi người đã dùng web mới**: các ngày có trong tệp sẽ bị ghi đè bằng số liệu cũ.
- **Dữ liệu thử** (đơn mẫu, bản ghi có dấu `sample`/`sim`) mặc định bị bỏ qua. Muốn nhập cả dữ liệu thử thì thêm `--with-test-data` ở cuối lệnh.
- Admin và Quản lý chung trên trang cũ được giữ nguyên vai trò.
- **Không tạo tài khoản đăng nhập.** Mỗi nhân viên kích hoạt bằng mã do Admin cấp (bước 11).
- Có thể đặt chuỗi kết nối vào `C:\KdsoTools\Import\appsettings.json` hoặc biến môi trường `ConnectionStrings__Default` để không phải gõ `--connection`.

Kiểm tra: đăng nhập (bước 10), mở **Bảng công**, xem tháng gần nhất, so với trang cũ.

## 10. Owner đăng nhập lần đầu

Owner không có mật khẩu sẵn. Mỗi lần khởi động, khi Owner chưa đặt mật khẩu, ứng dụng ghi một **mã kích hoạt 6 số** (hiệu lực 7 ngày) vào log:

1. Mở tệp mới nhất trong `C:\inetpub\KdsoChamCong\logs`, tìm dòng:

   ```
   Mã kích hoạt cho Owner giamdoc.kdso@gmail.com: 123456 (hiệu lực 7 ngày). Vào /kich-hoat để đặt mật khẩu.
   ```

   Dòng này cũng có trong **Event Viewer → Windows Logs → Application** (mức Warning).
2. Vào `https://chamcong.kdso.local/kich-hoat`, nhập Gmail của Owner, mã 6 số và mật khẩu mới (ít nhất 8 ký tự, có chữ số).
3. Đăng nhập tại `https://chamcong.kdso.local/dang-nhap`.

Mất mã hoặc quá 7 ngày: **Restart** site trong IIS để có mã mới.

Sau khi Owner đã đăng nhập được, có thể tắt log ra tệp (`stdoutLogEnabled="false"`) để tệp log không lớn dần, hoặc định kỳ xoá thư mục `logs`.

## 11. Kích hoạt tài khoản nhân viên

1. Owner/Admin vào tab **Nhân viên**, kiểm tra mỗi người đã có Gmail.
2. Bấm **Sửa** → **Cấp mã kích hoạt**. Mã chỉ hiện một lần, hiệu lực 7 ngày.
3. Gửi mã cho nhân viên. Nhân viên vào `/kich-hoat`, nhập Gmail, mã và tự đặt mật khẩu.
4. Quên mật khẩu: Admin bấm **Đặt lại mật khẩu** rồi cấp mã mới.

## 12. Sao lưu

Dữ liệu nằm hết trong database `KdsoChamCong`. **Sao lưu hằng ngày.**

**SQL Server bản Standard trở lên:** SSMS → **Management → Maintenance Plans → Maintenance Plan Wizard**, chọn **Back Up Database (Full)** cho `KdsoChamCong`, lịch chạy hằng ngày lúc 23:00, giữ 30 bản.

**SQL Server Express (không có SQL Agent):** dùng Task Scheduler.

1. Tạo thư mục `D:\Backup\KdsoChamCong`.
2. Tạo tệp `D:\Backup\backup-kdso.cmd`:

   ```
   sqlcmd -S localhost -E -Q "BACKUP DATABASE [KdsoChamCong] TO DISK = N'D:\Backup\KdsoChamCong\KdsoChamCong_%DATE:~-4%%DATE:~3,2%%DATE:~0,2%.bak' WITH INIT, COMPRESSION"
   forfiles /p D:\Backup\KdsoChamCong /m *.bak /d -30 /c "cmd /c del @path"
   ```

   (Bỏ `, COMPRESSION` nếu bản Express báo không hỗ trợ.)
3. **Task Scheduler → Create Basic Task**, chạy tệp trên hằng ngày lúc 23:00, tích **Run whether user is logged on or not**.

Thêm nữa:

- Chép thư mục `D:\Backup\KdsoChamCong` sang ổ khác hoặc máy khác (NAS) mỗi tuần.
- Giữ một bản sao `appsettings.Production.json` ở nơi an toàn (có chuỗi kết nối).
- **Thử khôi phục** ít nhất mỗi quý: SSMS → chuột phải **Databases → Restore Database...**, khôi phục vào một database tên khác (ví dụ `KdsoChamCong_Test`) và mở xem.

## 13. Cập nhật phiên bản mới

1. Sao lưu database (bước 12).
2. Publish lại như bước 4.
3. IIS Manager → site `KdsoChamCong` → **Stop**.
4. Chép đè nội dung `publish\web` vào `C:\inetpub\KdsoChamCong` (**giữ lại** `appsettings.Production.json` và `web.config` nếu đã sửa).
5. **Start** site. Ứng dụng tự cập nhật bảng khi khởi động.

> **Lưu ý bản 12/2026 (bảng người dùng theo ERD module cũ):** bản này đổi cấu trúc bảng nhân viên và dự án, không nâng cấp được database cũ. Sao lưu, xuất dữ liệu JSON (Cài đặt → "Xuất toàn bộ dữ liệu"), tạo database mới (bước 3), khởi động site rồi nhập lại dữ liệu từ trang cũ (bước 9).

## 14. Ghép vào database module cũ

Bảng người dùng và dự án đã đặt tên, kiểu cột giống module cũ (sơ đồ `docs/erd/ERD-website.html`). Khi gộp hai database, làm theo thứ tự (nhờ người quản trị SQL làm, sao lưu cả hai database trước):

1. **Vai trò (`roles`)**: so theo `name`. Nếu module cũ đã có vai trò "Quản lý dự án" thì ghi lại id của nó; nếu chưa có thì thêm.
2. **Người dùng (`users`)**: so theo `mail_normalized` (email viết thường). Trùng email → dùng id của module cũ; không trùng → thêm dòng mới. Ghi lại bảng đổi id cũ → id mới.
3. **Hồ sơ nhân viên (`employee_profiles`)**: chép sang, đổi `user_id` và `manager_user_id` theo bảng đổi id ở bước 2.
4. **Dự án (`projects`)**: so theo `identifier` (mã DA…). Trùng → dùng id của module cũ; không trùng → thêm mới. Ghi lại bảng đổi id. Chép `project_profiles` theo id mới.
5. **Thành viên (`members`)**: chép sang, đổi `user_id`, `project_id`, `role_id` theo các bảng đổi id.
6. **Bảng chấm công** (attendance, leave_requests, ot_requests, time_allocations, month_close_rows, notifications…): đổi mọi cột `user_id` / `project_id` và các cột người thao tác (`by_emp`, `approver_id`, `decided_by`…) theo bảng đổi id. Chữ trong lịch sử ghi mã NV…/DA… nên không phải sửa.
7. **Tài khoản đăng nhập (`AspNetUsers`)**: đổi cột `user_id` theo bảng đổi id.

Sau khi gộp, mở web bằng tài khoản Admin, kiểm tra Bảng công tháng gần nhất và tab Dự án.

## Xử lý sự cố thường gặp

| Hiện tượng | Cách xử lý |
|---|---|
| Trang liên tục báo mất kết nối, đang kết nối lại | Chưa bật **WebSocket Protocol** (bước 1). Bật rồi `iisreset`. |
| `HTTP Error 500.19` | Chưa cài **Hosting Bundle** (bước 2), hoặc cài trước IIS: cài lại Hosting Bundle. |
| `HTTP Error 500.30` | Xem log (bước 6). Thường do sai chuỗi kết nối hoặc thiếu quyền database. |
| Trình duyệt báo "không an toàn" | Máy nhân viên chưa tin chứng chỉ (bước 7). |
| Mọi người bị đăng xuất sau mỗi lần khởi động lại | Đặt **Load User Profile = True** cho Application Pool (bước 6). |
| Nhân viên nghỉ việc vẫn đăng nhập được | Kiểm tra đã ghi **Nghỉ việc** với ngày làm việc cuối đã qua trong tab Nhân viên. |
