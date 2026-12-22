#Requires -RunAsAdministrator
# Bước 2, chạy trên MÁY MỚI: khôi phục dữ liệu vào SQL Server, cài web thành dịch vụ Windows tự chạy,
# mở cổng cho mạng nội bộ, chuyển đường hầm Cloudflare (DECISIONS 66).
param(
    [string]$InstallDir = 'C:\KosoChamCong',
    [int]$Port = 5174,
    # Ghi đè database đã có trên máy mới bằng bản sao lưu trong gói.
    [switch]$Replace
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$svcName = 'KosoChamCong'
$dbName = 'KdsoChamCong'
$account = "NT SERVICE\$svcName"
function Step($t) { Write-Host ''; Write-Host "== $t ==" -ForegroundColor Cyan }

Step '1/7 Kiểm tra gói'
$bak = Join-Path $root 'du-lieu\KdsoChamCong.bak'
$cfg = Join-Path $root 'bi-mat\appsettings.Production.json'
$tok = Join-Path $root 'bi-mat\cloudflared-token'
$exe = Join-Path $root 'app\KDSO.ChamCong.Web.exe'
foreach ($f in @($bak, $cfg, $exe)) {
    if (-not (Test-Path $f)) { throw "Thiếu tệp $f. Hãy chạy 1-MAY-CU-sao-luu.bat trên máy cũ trước rồi chép lại cả gói." }
}
Write-Host ('Bản sao lưu lúc: ' + (Get-Item $bak).LastWriteTime)

Step '2/7 Tìm SQL Server'
$reg = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL' -ErrorAction SilentlyContinue
if (-not $reg) { throw 'Máy này chưa có SQL Server. Cài SQL Server 2022 Express (chọn Basic), xong chạy lại tệp này.' }
$names = @($reg.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { $_.Name })
$inst = if ($names -contains 'SQLEXPRESS') { 'SQLEXPRESS' } elseif ($names -contains 'MSSQLSERVER') { 'MSSQLSERVER' } else { $names[0] }
$server = if ($inst -eq 'MSSQLSERVER') { '.' } else { ".\$inst" }
$sqlSvc = if ($inst -eq 'MSSQLSERVER') { 'MSSQLSERVER' } else { 'MSSQL$' + $inst }
Set-Service $sqlSvc -StartupType Automatic
Start-Service $sqlSvc
Write-Host "Dùng SQL Server: $server"

function Sql([string]$text, [hashtable]$params = @{}, [string]$db = 'master') {
    $cn = New-Object System.Data.SqlClient.SqlConnection "Server=$server;Database=$db;Integrated Security=True;Connect Timeout=60"
    $cn.Open()
    try {
        $cmd = $cn.CreateCommand()
        $cmd.CommandTimeout = 3600
        $cmd.CommandText = $text
        foreach ($k in $params.Keys) { [void]$cmd.Parameters.AddWithValue('@' + $k, $params[$k]) }
        $t = New-Object System.Data.DataTable
        $t.Load($cmd.ExecuteReader())
        return , $t
    } finally { $cn.Close() }
}

Step '3/7 Khôi phục dữ liệu'
$svc = Get-Service $svcName -ErrorAction SilentlyContinue
if ($svc -and $svc.Status -ne 'Stopped') { Stop-Service $svcName -Force }
$exists = (Sql 'select count(*) as n from sys.databases where name = @n' @{ n = $dbName }).Rows[0].n -gt 0
if ($exists -and -not $Replace) {
    Write-Host "Máy này đã có database $dbName, GIỮ NGUYÊN (không khôi phục đè)." -ForegroundColor Yellow
    Write-Host 'Muốn thay bằng dữ liệu trong gói (mất dữ liệu đang có trên máy mới): chạy 2-MAY-MOI-cai-dat.bat -Replace'
} else {
    $paths = (Sql "select cast(serverproperty('InstanceDefaultDataPath') as nvarchar(400)) as d, cast(serverproperty('InstanceDefaultBackupPath') as nvarchar(400)) as b").Rows[0]
    $bdir = if ([string]::IsNullOrWhiteSpace($paths.b)) { $paths.d } else { $paths.b }
    $bak2 = Join-Path $bdir 'KdsoChamCong-chuyen-may.bak'
    Copy-Item $bak $bak2 -Force
    $files = Sql 'restore filelistonly from disk = @p' @{ p = $bak2 }
    $i = 0
    $moves = foreach ($f in $files.Rows) {
        $i++
        $ext = if ($f.Type -eq 'L') { '_log.ldf' } elseif ($i -eq 1) { '.mdf' } else { "_$i.ndf" }
        "MOVE N'" + ($f.LogicalName -replace "'", "''") + "' TO N'" + ((Join-Path $paths.d ($dbName + $ext)) -replace "'", "''") + "'"
    }
    if ($exists) { [void](Sql "alter database [$dbName] set single_user with rollback immediate") }
    [void](Sql ("restore database [$dbName] from disk = @p with " + ($moves -join ', ') + ', replace, recovery') @{ p = $bak2 })
    [void](Sql "alter database [$dbName] set multi_user")
    Write-Host 'Đã khôi phục dữ liệu.'
}

Step '4/7 Chép web'
$appDir = Join-Path $InstallDir 'app'
New-Item -ItemType Directory -Force $appDir | Out-Null
robocopy (Join-Path $root 'app') $appDir /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Chép web lỗi (robocopy $LASTEXITCODE)" }
$json = Get-Content $cfg -Raw -Encoding UTF8 | ConvertFrom-Json
$json.ConnectionStrings.Default = "Server=$server;Database=$dbName;Trusted_Connection=True;TrustServerCertificate=True"
$json | ConvertTo-Json -Depth 20 | Set-Content (Join-Path $appDir 'appsettings.Production.json') -Encoding UTF8
Write-Host "Web nằm ở $appDir"

Step '5/7 Cài dịch vụ Windows'
$bin = '"' + (Join-Path $appDir 'KDSO.ChamCong.Web.exe') + '" --environment Production --urls http://0.0.0.0:' + $Port
if (-not (Get-Service $svcName -ErrorAction SilentlyContinue)) {
    New-Service -Name $svcName -BinaryPathName $bin -DisplayName 'KOSO Cham cong (web)' -StartupType Automatic | Out-Null
} else {
    Set-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$svcName" -Name ImagePath -Value $bin
    Set-Service $svcName -StartupType Automatic
}
sc.exe config $svcName obj= $account | Out-Null
sc.exe failure $svcName reset= 86400 actions= restart/5000/restart/10000/restart/30000 | Out-Null
icacls $InstallDir /grant "${account}:(OI)(CI)M" /T /Q | Out-Null
[void](Sql "if not exists (select 1 from sys.server_principals where name = N'$account') create login [$account] from windows")
[void](Sql "if not exists (select 1 from sys.database_principals where name = N'$account') create user [$account] for login [$account]; alter role db_owner add member [$account];" @{} $dbName)
Write-Host "Dịch vụ $svcName tự chạy khi mở máy, tự bật lại nếu bị tắt."

Step '6/7 Mở cổng cho mạng nội bộ'
if (-not (Get-NetFirewallRule -DisplayName 'KOSO Cham cong' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName 'KOSO Cham cong' -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow -Profile Domain, Private | Out-Null
}
Start-Service $svcName
$ok = $false
for ($k = 0; $k -lt 45 -and -not $ok; $k++) {
    Start-Sleep 2
    try { $ok = (Invoke-WebRequest "http://localhost:$Port/dang-nhap" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { }
}
if (-not $ok) {
    Write-Host 'Web chưa lên. Xem lỗi trong Event Viewer > Windows Logs > Application (nguồn KosoChamCong / .NET Runtime).' -ForegroundColor Red
    throw 'Web không khởi động được.'
}
Write-Host 'Web đã chạy.' -ForegroundColor Green

Step '7/7 Đường hầm Cloudflare (koso-nghiphep.com)'
if (Test-Path $tok) {
    $cf = @("${env:ProgramFiles(x86)}\cloudflared\cloudflared.exe", "$env:ProgramFiles\cloudflared\cloudflared.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $cf) {
        Write-Host 'Cài cloudflared (winget)...'
        winget install --id Cloudflare.cloudflared -e --silent --accept-source-agreements --accept-package-agreements | Out-Null
        $cf = @("${env:ProgramFiles(x86)}\cloudflared\cloudflared.exe", "$env:ProgramFiles\cloudflared\cloudflared.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    }
    if (-not $cf) {
        Write-Host 'Chưa cài được cloudflared. Tải bản Windows ở trang cloudflared của Cloudflare, cài xong chạy lại tệp này.' -ForegroundColor Yellow
    } else {
        New-Item -ItemType Directory -Force 'C:\ProgramData\cloudflared' | Out-Null
        Copy-Item $tok 'C:\ProgramData\cloudflared\token' -Force
        icacls 'C:\ProgramData\cloudflared\token' /inheritance:r /grant:r 'SYSTEM:R' 'Administrators:F' /Q | Out-Null
        $img = '"' + $cf + '" tunnel run --token-file C:\ProgramData\cloudflared\token'
        if (-not (Get-Service Cloudflared -ErrorAction SilentlyContinue)) {
            New-Service -Name Cloudflared -BinaryPathName $img -DisplayName 'Cloudflared agent' -StartupType Automatic | Out-Null
        } else {
            Stop-Service Cloudflared -Force -ErrorAction SilentlyContinue
            Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\Cloudflared' -Name ImagePath -Value $img
            Set-Service Cloudflared -StartupType Automatic
        }
        sc.exe failure Cloudflared reset= 86400 actions= restart/5000/restart/10000/restart/30000 | Out-Null
        Start-Service Cloudflared
        Start-Sleep 15
        try { $pub = (Invoke-WebRequest 'https://koso-nghiphep.com/dang-nhap' -UseBasicParsing -TimeoutSec 20).StatusCode } catch { $pub = $_.Exception.Message }
        Write-Host "koso-nghiphep.com: $pub"
    }
} else { Write-Host 'Gói không có khoá đường hầm, bỏ qua.' -ForegroundColor Yellow }

$ips = Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } | ForEach-Object { $_.IPAddress }
Write-Host ''
Write-Host 'XONG. Địa chỉ web:' -ForegroundColor Green
Write-Host "  Trên máy này:      http://localhost:$Port"
foreach ($ip in $ips) { Write-Host "  Trong công ty:     http://${ip}:$Port" }
Write-Host "  Hoặc:              http://${env:COMPUTERNAME}:$Port"
Write-Host '  Từ bên ngoài:      https://koso-nghiphep.com'
Write-Host ''
Write-Host 'Nhớ XOÁ thư mục bi-mat trong gói (và USB) sau khi cài xong: trong đó có khoá Google và khoá đường hầm.' -ForegroundColor Yellow
