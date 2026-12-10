using System.Security.Claims;
using System.Text.Json.Nodes;
using KDSO.ChamCong.Data;
using KDSO.ChamCong.Data.Services;
using KDSO.ChamCong.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace KDSO.ChamCong.Tests.Import;

/// <summary>Throwaway LocalDB database for importer tests; dropped on dispose.</summary>
public sealed class ImportDb : IAsyncDisposable
{
    public const string OwnerEmail = "owner@import.test";

    public string Name { get; } = "KdsoImportTest_" + Guid.NewGuid().ToString("N")[..12];

    private string Cs => $@"Server=(localdb)\MSSQLLocalDB;Database={Name};Trusted_Connection=True;TrustServerCertificate=True";

    public AppDbContext NewContext() => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(Cs).Options);

    public static string Fixture(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "tests", "fixtures"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("tests/fixtures"), "tests", "fixtures", name);
    }

    public static JsonObject SampleState() => JsonNode.Parse(File.ReadAllText(Fixture("sample-state.json")))!.AsObject();

    public async Task<ImportReport> ImportAsync(JsonObject state, bool withTestData)
    {
        await using var db = NewContext();
        return await new ArtifactImporter(db).ImportAsync(state, withTestData);
    }

    /// <summary>Row count of every ERD table.</summary>
    public async Task<Dictionary<string, int>> CountsAsync()
    {
        await using var db = NewContext();
        var r = new Dictionary<string, int>();
        foreach (var t in AppDbContext.ErdTables)
            r[t] = await db.Database.SqlQueryRaw<int>($"select count(*) as [Value] from [{t}]").SingleAsync();
        return r;
    }

    /// <summary>Services as the owner (Admin cao nhất), with "today" fixed.</summary>
    public async Task<(AttendanceService Att, AppDbContext Db)> AsOwnerAsync(DateTimeOffset nowUtc)
    {
        var db = NewContext();
        if (!await db.Owners.AnyAsync(o => o.Email == OwnerEmail))
        {
            db.Owners.Add(new Core.Entities.Owner { Email = OwnerEmail });
            await db.SaveChangesAsync();
        }
        var clock = new VnClock(new FakeTimeProvider(nowUtc));
        var access = new AccessService(db, new FixedUser(OwnerEmail), clock);
        return (new AttendanceService(db, access, new ChangeNotifier()), db);
    }

    private sealed class FixedUser(string email) : IUserContext
    {
        public Task<ClaimsPrincipal> GetUserAsync() => Task.FromResult(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.Name, email)], "test")));
    }

    public async ValueTask DisposeAsync()
    {
        await using var db = NewContext();
        await db.Database.EnsureDeletedAsync();
    }
}
