namespace KDSO.ChamCong.Web;

/// <summary>Small display helpers ported from the reference (pcol, ini).</summary>
public static class Ui
{
    private static readonly string[] Pal = ["#2740a8", "#c8202f", "#0f8a7e", "#a86b00", "#7b3fb0", "#c2410c", "#256f3a", "#9d174d"];

    /// <summary>Reference hsh: a*31+c, unsigned 32-bit, seed 7.</summary>
    private static uint Hash(string s)
    {
        uint a = 7;
        foreach (var c in s) a = unchecked(a * 31 + c);
        return a;
    }

    /// <summary>Reference pcol: stable colour per id.</summary>
    public static string Pcol(int? id) => Pcol(id?.ToString(System.Globalization.CultureInfo.InvariantCulture));
    public static string Pcol(string? id) => string.IsNullOrEmpty(id) ? "#7d8a93" : Pal[Hash(id) % Pal.Length];

    /// <summary>Reference ini: initials from the last two words.</summary>
    public static string Ini(string? name)
    {
        var w = (string.IsNullOrWhiteSpace(name) ? "?" : name).Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return ((w.Length > 1 ? w[^2][..1] : "") + w[^1][..1]).ToUpperInvariant();
    }
}
