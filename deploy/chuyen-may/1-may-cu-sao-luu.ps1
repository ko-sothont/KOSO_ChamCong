#Requires -RunAsAdministrator
# Bước 1, chạy trên MÁY CŨ lúc chuyển: dừng web và đường hầm, sao lưu dữ liệu mới nhất vào gói (DECISIONS 66).
param(
    [string]$Server = '(localdb)\MSSQLLocalDB',
    [string]$Db = 'KdsoChamCong_Dev'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Step($t) { Write-Host ''; Write-Host "== $t ==" -ForegroundColor Cyan }

Step '1/4 Dừng web trên máy cũ'
Get-Process KDSO.ChamCong.Web -ErrorAction SilentlyContinue | Stop-Process -Force
if (Get-Service KosoChamCong -ErrorAction SilentlyContinue) { Stop-Service KosoChamCong -Force; Set-Service KosoChamCong -StartupType Disabled }
Write-Host 'Đã dừng. Từ giờ không ai chấm công trên máy cũ được nữa.'

Step '2/4 Dừng đường hầm Cloudflare trên máy cũ'
if (Get-Service Cloudflared -ErrorAction SilentlyContinue) {
    Stop-Service Cloudflared -Force
    Set-Service Cloudflared -StartupType Disabled
    Write-Host 'Đã dừng và tắt tự chạy (để koso-nghiphep.com chỉ trỏ về máy mới).'
} else { Write-Host 'Máy này không có dịch vụ Cloudflared, bỏ qua.' }

Step '3/4 Sao lưu dữ liệu'
$out = Join-Path $root 'du-lieu'
New-Item -ItemType Directory -Force $out | Out-Null
$bak = Join-Path $out 'KdsoChamCong.bak'
if (Test-Path $bak) { Rename-Item $bak ('KdsoChamCong-cu-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.bak') }
$cn = New-Object System.Data.SqlClient.SqlConnection "Server=$Server;Database=master;Integrated Security=True;Connect Timeout=120"
$cn.Open()
try {
    $cmd = $cn.CreateCommand()
    $cmd.CommandTimeout = 1800
    $cmd.CommandText = "BACKUP DATABASE [$Db] TO DISK = @p WITH COPY_ONLY, INIT, CHECKSUM"
    [void]$cmd.Parameters.AddWithValue('@p', $bak)
    [void]$cmd.ExecuteNonQuery()
} finally { $cn.Close() }
Write-Host ('Đã sao lưu: ' + $bak + ' (' + [math]::Round((Get-Item $bak).Length / 1MB, 1) + ' MB)')

Step '4/4 Chép khoá đường hầm'
$secret = Join-Path $root 'bi-mat'
New-Item -ItemType Directory -Force $secret | Out-Null
if (Test-Path 'C:\ProgramData\cloudflared\token') {
    Copy-Item 'C:\ProgramData\cloudflared\token' (Join-Path $secret 'cloudflared-token') -Force
    Write-Host 'Đã chép.'
} else { Write-Host 'Không thấy C:\ProgramData\cloudflared\token, bỏ qua (máy mới sẽ không có đường hầm).' -ForegroundColor Yellow }

Write-Host ''
Write-Host 'XONG BƯỚC 1. Chép cả thư mục gói sang máy mới rồi chạy 2-MAY-MOI-cai-dat.bat.' -ForegroundColor Green
Write-Host 'Muốn quay lại máy cũ: bật lại dịch vụ Cloudflared (Automatic) và chạy lại web như trước.'
