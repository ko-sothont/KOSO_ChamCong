using System.Text.Json.Nodes;

namespace KDSO.ChamCong.Import;

/// <summary>
/// Port of the normalisation the reference runs when it loads a state (app-reference.html, right after
/// <c>let S=JSON.parse(...)</c>: defaults, leave type catalog upgrades, gm/pm fix-ups). The importer reads the
/// state exactly as the old page would show it.
/// </summary>
public static class StateNormalizer
{
    private static readonly string[] Cats =
        ["Dựng mô hình", "Phối hợp / kiểm tra va chạm", "Bản vẽ triển khai", "Bóc khối lượng", "Họp & quản lý", "Đào tạo / nội bộ"];

    private static readonly string[] Roles = ["CEO", "CTO", "CMO", "BIM Manager", "Project Leader", "Staff", "Probation"];

    private const string VsHint = "Luật BHXH 2024, Điều 53: nghỉ trong 60 ngày kể từ ngày vợ sinh. Sinh thường 5 ngày làm việc; sinh mổ hoặc con dưới 32 tuần 7 ngày; sinh đôi 10 ngày, từ con thứ ba thêm 3 ngày mỗi con; sinh đôi trở lên phải mổ 14 ngày. Tiền thai sản do BHXH chi trả. Ghi rõ ngày vợ sinh và trường hợp sinh.";

    private static readonly Dictionary<string, string> Hints = new()
    {
        ["KH"] = "Điều 115 BLLĐ 2019: bản thân kết hôn nghỉ 3 ngày, hưởng nguyên lương.",
        ["CK"] = "Điều 115 BLLĐ 2019: con đẻ, con nuôi kết hôn nghỉ 1 ngày, hưởng nguyên lương.",
        ["TG"] = "Điều 115 BLLĐ 2019: cha mẹ đẻ, cha mẹ nuôi (cả bên vợ/chồng), vợ/chồng, con chết nghỉ 3 ngày, hưởng nguyên lương.",
        ["VS"] = VsHint,
    };

    private static JsonObject Lt(string k, string n, string sym, bool paid, bool note = false, decimal? maxd = null)
    {
        var o = new JsonObject { ["k"] = k, ["n"] = n, ["sym"] = sym, ["paid"] = paid };
        if (maxd != null) o["maxd"] = maxd;
        if (note) o["note"] = true;
        o["on"] = true;
        return o;
    }

    private static JsonArray Arr(IEnumerable<string> xs) => new(xs.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());

    private static JsonNode Obj(JsonObject parent, string key)
    {
        if (!parent[key].Truthy()) parent[key] = new JsonObject();
        return parent[key]!;
    }

    private static JsonArray List(JsonObject parent, string key)
    {
        if (!parent[key].Truthy() || parent[key] is not JsonArray) parent[key] = new JsonArray();
        return (JsonArray)parent[key]!;
    }

    /// <summary>x ||= v</summary>
    private static void OrSet(JsonObject o, string key, JsonNode v) { if (!o[key].Truthy()) o[key] = v; }

    /// <summary>x ??= v</summary>
    private static void NullSet(JsonObject o, string key, JsonNode v) { if (o[key] is null) o[key] = v; }

    public static void Normalize(JsonObject s)
    {
        List(s, "projects");
        var cfg = (JsonObject)Obj(s, "cfg");
        OrSet(cfg, "cats", Arr(Cats));
        List(s, "tasks");
        List(s, "emps");
        List(s, "leaves");
        Obj(s, "recs");
        if (!cfg["ltypes"].Truthy() || cfg["ltypes"] is not JsonArray)
            cfg["ltypes"] = new JsonArray(
                Lt("P", "Phép năm", "P", true), Lt("O", "Nghỉ ốm (BHXH)", "O", false), Lt("R", "Việc riêng có lương", "R", true),
                Lt("CT", "Công tác", "CT", true), Lt("K", "Không lương", "K", false), Lt("X", "Khác", "X", false, note: true));
        var lt = (JsonArray)cfg["ltypes"]!;
        if (!cfg["ltv"].Truthy())
        {
            foreach (var t in new[]
                     {
                         Lt("KH", "Kết hôn (bản thân)", "KH", true, maxd: 3), Lt("CK", "Con kết hôn", "CK", true, maxd: 1),
                         Lt("TG", "Tang: cha mẹ, vợ/chồng, con", "TG", true, maxd: 3),
                         Lt("VS", "Vợ sinh con (thai sản nam)", "VS", false, note: true, maxd: 14),
                     })
                if (!lt.Items().Any(x => x["k"].Str() == t["k"].Str() || x["n"].Str() == t["n"].Str())) lt.Add(t);
            cfg["ltv"] = 2;
        }
        if ((cfg["ltv"].Dec() ?? 0) < 3)
        {
            foreach (var t in lt.Items())
                if (t["k"].Str() is "VS" or "O") t["bhxh"] = true;
            foreach (var t in lt.Items().OfType<JsonObject>())
                if (t["k"].Str() is { } k && Hints.TryGetValue(k, out var h) && !t["hint"].Truthy()) t["hint"] = h;
            var usesHh = s["leaves"].Items().Any(l => l["type"].Str() == "HH")
                         || s["recs"].Props().Any(r => r.Value["st"].Str() == "HH");
            if (!usesHh)
                foreach (var t in lt.Items().Where(t => t["k"].Str() == "HH").ToList()) lt.Remove(t);
            if (!lt.Items().Any(t => t["k"].Str() == "VS"))
            {
                var vs = Lt("VS", "Vợ sinh con (thai sản nam)", "VS", false, note: true, maxd: 14);
                vs["hint"] = VsHint;
                lt.Add(vs);
            }
            cfg["ltv"] = 3;
        }
        Obj(s, "close");
        Obj(s, "reopen");
        List(s, "subLog");
        OrSet(cfg, "rates", new JsonObject { ["d"] = new JsonArray(150, 200, 300), ["n"] = new JsonArray(210, 270, 390) });
        OrSet(cfg, "ns", "22:00");
        OrSet(cfg, "ne", "06:00");
        NullSet(cfg, "otMin", 30);
        NullSet(cfg, "lateMax", 30);
        NullSet(cfg, "otCap", 40);
        OrSet(cfg, "mgrs", new JsonArray());
        var emps = s["emps"].Items().OfType<JsonObject>().ToList();
        if (!emps.Any(e => e.ContainsKey("gm")))
            foreach (var e in emps)
                if (!e["mgr"].Truthy()) e["gm"] = true;
        foreach (var e in emps)
        {
            var m = emps.FirstOrDefault(x => x["id"].Str() == e["mgr"].Str() && e["mgr"].Str() != null);
            if (m != null && !m["mgr"].Truthy() && m["gm"].Truthy())
            {
                e["mgr"] = "";
                e["pm"] = true;
                e.Remove("gm");
            }
        }
        List(s, "feed");
        List(s, "notes");
        Obj(s, "subs");
        List(s, "otfeed");
        NullSet(cfg, "otReqDay", 3);
        NullSet(cfg, "otCloseDay", 5);
        NullSet(cfg, "subDay", 3);
        NullSet(cfg, "subFrom", 25);
        OrSet(cfg, "admins", new JsonArray());
        OrSet(cfg, "roles", Arr(Roles));
        NullSet(cfg, "al", 12);
        OrSet(cfg, "hol", new JsonArray("2027-01-01"));
        foreach (var e in emps)
            NullSet(e, "work", "p:" + (e["proj"].Str() ?? ""));
    }
}
