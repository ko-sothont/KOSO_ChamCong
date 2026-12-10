using KDSO.ChamCong.Data;
using KDSO.ChamCong.Import;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

// Usage: KDSO.ChamCong.Import <export.json> [--with-test-data] [--connection <connection string>]
Console.OutputEncoding = System.Text.Encoding.UTF8;

string? file = null, connection = null;
var withTest = false;
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--with-test-data": withTest = true; break;
        case "--connection" when i + 1 < args.Length: connection = args[++i]; break;
        case "-h" or "--help": file = null; i = args.Length; break;
        default:
            if (args[i].StartsWith("--")) { Console.Error.WriteLine($"Tham số không hợp lệ: {args[i]}"); return 2; }
            file = args[i];
            break;
    }
}
if (file == null)
{
    Console.Error.WriteLine("Cách dùng: KDSO.ChamCong.Import <tệp-xuất.json> [--with-test-data] [--connection \"<chuỗi kết nối>\"]");
    Console.Error.WriteLine("  Chuỗi kết nối mặc định: appsettings.json cạnh chương trình, hoặc biến môi trường ConnectionStrings__Default.");
    return 2;
}
if (!File.Exists(file)) { Console.Error.WriteLine($"Không tìm thấy tệp: {file}"); return 2; }

var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: true)
    .AddEnvironmentVariables()
    .Build();
connection ??= config.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(connection)) { Console.Error.WriteLine("Chưa có chuỗi kết nối (ConnectionStrings:Default)."); return 2; }

var csb = new SqlConnectionStringBuilder(connection);
Console.WriteLine($"Nhập {Path.GetFileName(file)} vào {csb.DataSource} / {csb.InitialCatalog}{(withTest ? " (kèm dữ liệu thử)" : "")}");

var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options;
await using var db = new AppDbContext(options);
try
{
    var report = await ArtifactImporter.ImportFileAsync(db, file, withTest);
    Console.WriteLine();
    Console.WriteLine($"{"Bảng",-24}{"Số dòng",10}{"Mới",8}");
    foreach (var (table, c) in report.Tables)
        Console.WriteLine($"{table,-24}{c.Total,10}{c.New,8}");
    if (report.Skipped.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("Bỏ qua:");
        foreach (var (why, n) in report.Skipped) Console.WriteLine($"  {n,5} × {why}");
    }
    foreach (var w in report.Warnings) Console.WriteLine("Lưu ý: " + w);
    Console.WriteLine();
    Console.WriteLine("Xong. Chạy lại lệnh này không tạo dòng trùng. Tài khoản đăng nhập không được tạo: Admin cấp mã kích hoạt cho từng nhân viên.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("Lỗi, đã huỷ toàn bộ lần nhập: " + ex.Message);
    if (ex.InnerException != null) Console.Error.WriteLine("  " + ex.InnerException.Message);
    return 1;
}
