using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KDSO.ChamCong.Import;

/// <summary>Reading the loosely typed artifact JSON with JavaScript semantics.</summary>
internal static class J
{
    public static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    public static readonly JsonSerializerOptions Out = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static JsonNode? At(this JsonNode? n, string key) => n is JsonObject o && o.TryGetPropertyValue(key, out var v) ? v : null;

    public static bool Has(this JsonNode? n, string key) => n is JsonObject o && o.ContainsKey(key);

    public static IEnumerable<JsonNode> Items(this JsonNode? n) =>
        n is JsonArray a ? a.Where(x => x != null).Select(x => x!) : [];

    public static IEnumerable<KeyValuePair<string, JsonNode>> Props(this JsonNode? n) =>
        n is JsonObject o ? o.Where(kv => kv.Value != null).Select(kv => new KeyValuePair<string, JsonNode>(kv.Key, kv.Value!)) : [];

    /// <summary>JavaScript truthiness.</summary>
    public static bool Truthy(this JsonNode? n)
    {
        if (n is null) return false;
        if (n is JsonObject or JsonArray) return true;
        var v = n.AsValue();
        return v.GetValueKind() switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined => false,
            JsonValueKind.Number => Dbl(v) is var d && d != 0 && !double.IsNaN(d),
            JsonValueKind.String => v.GetValue<string>().Length > 0,
            _ => true,
        };
    }

    /// <summary>Value as text (numbers and booleans converted); null for missing, null, objects.</summary>
    public static string? Str(this JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        return v.GetValueKind() switch
        {
            JsonValueKind.String => v.GetValue<string>(),
            JsonValueKind.Number => Dbl(v).ToString(CultureInfo.InvariantCulture),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
    }

    /// <summary>Text, trimmed, empty → null.</summary>
    public static string? Text(this JsonNode? n) => Str(n)?.Trim() is { Length: > 0 } s ? s : null;

    public static decimal? Dec(this JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        if (v.GetValueKind() == JsonValueKind.Number)
        {
            // Values parsed from text are JsonElement-backed; values set by the normaliser hold CLR numbers.
            if (v.TryGetValue<decimal>(out var m)) return m;
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<long>(out var l)) return l;
            return (decimal)Dbl(v);
        }
        return decimal.TryParse(Str(n), NumberStyles.Float, CultureInfo.InvariantCulture, out var p) ? p : null;
    }

    private static double Dbl(JsonValue v) =>
        v.TryGetValue<double>(out var d) ? d
        : v.TryGetValue<int>(out var i) ? i
        : v.TryGetValue<long>(out var l) ? l
        : v.TryGetValue<decimal>(out var m) ? (double)m
        : double.NaN;

    public static int? Int(this JsonNode? n) => Dec(n) is { } d ? (int)Math.Round(d) : null;

    /// <summary>"yyyy-MM-dd" (longer strings: first 10 chars).</summary>
    public static DateTime? Date(this JsonNode? n) => Date(Str(n));

    public static DateTime? Date(string? s) =>
        s is { Length: >= 10 } && DateTime.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d : null;

    /// <summary>"HH:mm" → time of day.</summary>
    public static TimeSpan? Time(this JsonNode? n) => Time(Str(n));

    public static TimeSpan? Time(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var p = s.Trim().Split(':');
        if (p.Length < 2 || !int.TryParse(p[0], out var h) || !int.TryParse(p[1], out var m)) return null;
        if (h < 0 || h > 23 || m < 0 || m > 59) return null;
        return new TimeSpan(h, m, 0);
    }

    /// <summary>Reference stamp() "yyyy-MM-dd HH:mm" (Asia/Bangkok), a date, an ISO time or epoch milliseconds.</summary>
    public static DateTimeOffset? Stamp(this JsonNode? n)
    {
        if (n is JsonValue v && v.GetValueKind() == JsonValueKind.Number)
            return DateTimeOffset.FromUnixTimeMilliseconds((long)Dbl(v)).ToOffset(Vn);
        var s = Str(n)?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        string[] local = ["yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd"];
        if (DateTime.TryParseExact(s, local, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return new DateTimeOffset(d, Vn);
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var o) ? o.ToOffset(Vn) : null;
    }

    public static string Json(JsonNode? n) => n?.ToJsonString(Out) ?? "null";

    /// <summary>Records marked as test data (D2).</summary>
    public static bool IsTest(this JsonNode? n) => Truthy(At(n, "sim")) || Truthy(At(n, "sample"));

    /// <summary>Deterministic id from a natural key, so re-imports update the same rows (UUID v5 style, SHA-1).</summary>
    public static Guid Gid(params object?[] parts)
    {
        var s = "kdso-import\u001f" + string.Join("\u001f", parts.Select(p => Convert.ToString(p, CultureInfo.InvariantCulture)));
        var h = SHA1.HashData(Encoding.UTF8.GetBytes(s));
        var b = h[..16];
        b[6] = (byte)((b[6] & 0x0F) | 0x50);
        b[8] = (byte)((b[8] & 0x3F) | 0x80);
        return new Guid(b);
    }
}
