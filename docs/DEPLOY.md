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

## 15. Cho nhân viên ở ngoài công ty dùng Nghỉ phép (Cloudflare Tunnel)

Mục đích: nhân viên ở nhà / đi công trình mở `https://nghiphep.<tên-miền>` trên điện thoại hoặc máy tính để gửi, huỷ, duyệt đơn nghỉ phép.
Chỉ trang Nghỉ phép, đăng nhập và kích hoạt tài khoản mở ra internet; mọi chức năng khác vẫn chỉ dùng trong LAN.
Máy chủ **không** cần mở cổng trên router: `cloudflared` chạy trên máy chủ tự kết nối ra Cloudflare.

### 15.1 Mua tên miền trên Cloudflare
1. Vào https://dash.cloudflare.com, tạo tài khoản (miễn phí) bằng email công ty.
2. Menu trái **Domain Registration → Register Domains**, gõ tên muốn dùng (ví dụ `kdso-nhansu.com`), chọn tên còn trống, thanh toán bằng thẻ (khoảng 10–11 USD/năm).
3. Tên miền tự nằm trong tài khoản, gói **Free**. Từ đây gọi tên miền này là `<TEN-MIEN>`.

> Dùng tên miền `.vn` sẵn có cũng được nhưng phải chuyển nameserver sang Cloudflare, và **toàn bộ** DNS (kể cả email) sẽ do Cloudflare quản lý. Chỉ làm khi có người phụ trách IT kiểm tra.

### 15.2 Mở một cổng nội bộ cho đường hầm trên IIS
1. **IIS Manager → Sites → KdsoChamCong → Bindings… → Add**.
2. **Type** `http`, **IP address** `127.0.0.1`, **Port** `8080`, **Host name** để trống → **OK**.
   (Cổng này chỉ nghe trên chính máy chủ, máy khác trong LAN không vào được.)

### 15.3 Khai báo tên miền ngoài cho web
Mở `C:\inetpub\KdsoChamCong\appsettings.Production.json`, thêm:
```json
"ExternalAccess": {
  "Host": "nghiphep.<TEN-MIEN>"
}
```
Lưu tệp, rồi **Recycle** Application Pool `KdsoChamCong`.
Nếu `cloudflared` chạy trên **máy khác** máy chủ web, thêm IP máy đó: `"TunnelProxies": ["192.168.1.20"]`.

### 15.4 Cài cloudflared và tạo đường hầm
Mở **PowerShell (Run as administrator)** trên máy chủ:
```powershell
winget install --id Cloudflare.cloudflared
```
Đóng và mở lại PowerShell (Admin), rồi:
```powershell
cloudflared tunnel login
```
Trình duyệt mở ra → chọn tên miền `<TEN-MIEN>` → **Authorize**.
```powershell
cloudflared tunnel create kdso-nghiphep
```
Lệnh in ra **Tunnel ID** (chuỗi dạng `6ff42ae2-...`) và đường dẫn tệp `<TUNNEL-ID>.json`. Chép tệp `.json` đó vào `C:\cloudflared\`.
```powershell
cloudflared tunnel route dns kdso-nghiphep nghiphep.<TEN-MIEN>
```

### 15.5 Tệp cấu hình đường hầm (chỉ cho qua trang Nghỉ phép)
1. Lấy tệp mẫu `deploy\cloudflared\config.yml` trong mã nguồn.
2. Thay `<TUNNEL-ID>` (2 chỗ) và `<TEN-MIEN>` (4 chỗ).
3. Lưu thành `C:\Windows\System32\config\systemprofile\.cloudflared\config.yml` (thư mục `.cloudflared` tạo mới nếu chưa có).
4. Kiểm tra cú pháp:
```powershell
cloudflared tunnel --config C:\Windows\System32\config\systemprofile\.cloudflared\config.yml ingress validate
```
   Phải thấy `OK`.

### 15.6 Chạy đường hầm như dịch vụ Windows (tự chạy khi khởi động máy)
```powershell
cloudflared service install
```
Mở **services.msc**, kiểm tra dịch vụ **Cloudflared agent** ở trạng thái **Running**, Startup type **Automatic**.

### 15.7 Kiểm tra
Dùng điện thoại **tắt Wi-Fi, bật 4G**:
1. Mở `https://nghiphep.<TEN-MIEN>` → tự chuyển tới trang đăng nhập → đăng nhập → thấy tab **Nghỉ phép** (chỉ một tab).
2. Mở `https://nghiphep.<TEN-MIEN>/bang-cong` → phải báo lỗi 404.
3. Trong LAN, địa chỉ cũ `https://chamcong.kdso.local` vẫn dùng đầy đủ.

### 15.8 (Tuỳ chọn) Thêm lớp mã qua email: Cloudflare Access
Người lạ sẽ không thấy cả trang đăng nhập; nhân viên phải nhập mã gửi tới email trước.
1. dash.cloudflare.com → **Zero Trust** (gói Free, tối đa 50 người) → **Access → Applications → Add an application → Self-hosted**.
2. **Application domain**: `nghiphep.<TEN-MIEN>`.
3. **Policy**: Action **Allow**, Include **Emails** → nhập email từng nhân viên (hoặc **Emails ending in** nếu mọi người dùng email công ty).
4. **Identity providers**: **One-time PIN**.
Nhược điểm: thêm / bớt nhân viên phải sửa cả danh sách này.

### Bảo mật đã có sẵn trong web
- Sai mật khẩu 10 lần → khoá tài khoản tạm thời.
- Một địa chỉ IP thử đăng nhập / kích hoạt quá 10 lần trong 5 phút → phải đợi ("Bạn thử quá nhiều lần…").
- Người nghỉ việc / bị khoá không đăng nhập được, kể cả từ ngoài.
- Muốn tắt truy cập từ ngoài ngay: dừng dịch vụ **Cloudflared agent** trong services.msc.


## 16. Đăng nhập bằng tài khoản Google
Nhân viên bấm **Đăng nhập bằng Google** trên trang đăng nhập, chọn tài khoản Google, vào thẳng web — không cần mã kích hoạt, không cần nhớ mật khẩu.
Chỉ vào được khi **email Google trùng email nhân viên** Admin đã khai ở tab Nhân viên. Người nghỉ việc / bị khoá vẫn bị chặn.
Nút chỉ hiện khi đã làm các bước dưới.

### 16.1 Tạo mã OAuth trên Google Cloud
1. Vào https://console.cloud.google.com → đăng nhập tài khoản Google của công ty → **Select a project → New project**, tên `KDSO Cham cong` → **Create**.
2. Menu **APIs & Services → OAuth consent screen** (hoặc **Google Auth Platform → Branding**):
   - App name: `KDSO Chấm công`, User support email: email của bạn.
   - Audience: **External** (nếu công ty dùng Google Workspace và mọi người đều có email công ty thì chọn **Internal**).
   - Contact email: email của bạn → **Create**.
   - Nếu chọn External: ở **Audience** bấm **Publish app** (để ai có email trong danh sách nhân viên cũng đăng nhập được; web chỉ đọc tên và email).
3. **Clients → Create client** (hoặc **Credentials → Create credentials → OAuth client ID**):
   - Application type: **Web application**, Name: `KDSO web`.
   - **Authorized redirect URIs** → thêm từng dòng:
     - `https://koso-nghiphep.com/signin-google`
     - `https://chamcong.kdso.local/signin-google` (địa chỉ trong LAN, nếu dùng HTTPS)
     - `http://localhost:5174/signin-google` (máy chạy thử)
   - **Create** → hiện **Client ID** và **Client secret**. Giữ kín Client secret, không chụp màn hình gửi đi.

> Google **không chấp nhận** địa chỉ dạng IP nội bộ (`http://192.168.x.x`). Trong LAN phải mở web bằng tên miền có HTTPS (mục 7) hoặc `localhost` thì nút Google mới dùng được; đăng nhập email + mật khẩu vẫn dùng bình thường ở mọi địa chỉ.

### 16.2 Khai báo cho web
Mở `appsettings.Production.json` (mục 5), thêm khối:
```json
"Authentication": {
  "Google": {
    "ClientId": "<Client ID>",
    "ClientSecret": "<Client secret>"
  }
}
```
Lưu → khởi động lại site trên IIS. Trang đăng nhập có thêm nút **Đăng nhập bằng Google**.

### 16.3 Cho đường hầm Cloudflare cho qua (nếu dùng mục 15)
Dòng `path` đầu tiên của đường hầm phải có thêm `account/google|account/google/done|signin-google`:
```
^/(nghi-phep|dang-nhap|kich-hoat|dang-xuat|account/login|account/activate|account/google|account/google/done|signin-google|chinh-sach-bao-mat|not-found|Error)/?$
```
- Đường hầm dùng tệp `config.yml`: sửa dòng đó (tệp mẫu `deploy\cloudflared\config.yml` đã có sẵn) rồi khởi động lại dịch vụ **Cloudflared agent**.
- Đường hầm tạo trên trang web Cloudflare: **Zero Trust → Networks → Tunnels →** tên đường hầm **→ Configure → Public Hostname** → sửa dòng có Path dài nhất → dán chuỗi trên vào **Path** → **Save**.

### 16.4 Kiểm tra
1. Mở trang đăng nhập → bấm **Đăng nhập bằng Google** → chọn tài khoản có email nhân viên → vào được web; tab **Tài khoản** hiện "Đang dùng".
2. Thử một tài khoản Google không có trong danh sách → báo "Email Google này chưa được Admin thêm vào danh sách nhân viên…".

## Xử lý sự cố thường gặp

| Hiện tượng | Cách xử lý |
|---|---|
| Trang liên tục báo mất kết nối, đang kết nối lại | Chưa bật **WebSocket Protocol** (bước 1). Bật rồi `iisreset`. |
| `HTTP Error 500.19` | Chưa cài **Hosting Bundle** (bước 2), hoặc cài trước IIS: cài lại Hosting Bundle. |
| `HTTP Error 500.30` | Xem log (bước 6). Thường do sai chuỗi kết nối hoặc thiếu quyền database. |
| Trình duyệt báo "không an toàn" | Máy nhân viên chưa tin chứng chỉ (bước 7). |
| Mọi người bị đăng xuất sau mỗi lần khởi động lại | Đặt **Load User Profile = True** cho Application Pool (bước 6). |
| Nhân viên nghỉ việc vẫn đăng nhập được | Kiểm tra đã ghi **Nghỉ việc** với ngày làm việc cuối đã qua trong tab Nhân viên. |
