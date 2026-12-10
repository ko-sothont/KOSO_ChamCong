using System.Net;
using KDSO.ChamCong.Core.Rules;
using Microsoft.AspNetCore.Components;

namespace KDSO.ChamCong.Web;

/// <summary>Port of the reference cellTxt: what a timesheet cell shows.</summary>
public static class CellText
{
    private static string E(string s) => WebUtility.HtmlEncode(s);

    public static MarkupString Html(DayResult c, DayInput? r, RuleContext ctx)
    {
        var oi = c.Ot > 0 && !c.Open ? AttendanceRules.OtInfo(r, ctx).Status : "";
        var ot = oi == "ok" ? $"<em class=\"po\">+{Fmt.Num(c.Ot / 60m)}</em>" : oi == "wait" ? $"<em class=\"pw\">+{Fmt.Num(c.Ot / 60m)}</em>" : "";
        if (c.Ph != 0)
        {
            var tot = c.Mins / 60m + c.Ph;
            return new($"<span class=\"dd\">{Fmt.Num(tot)}<em class=\"lv\">{E(c.Sym)}</em>{ot}</span>");
        }
        var main = c.St != "" || c.Open || c.Cls == "o" || c.Mins == 0 ? E(c.Sym) : Fmt.Num(c.Mins / 60m);
        var sub = new List<string>();
        if (c.Neg != 0 && c.Mins != 0) sub.Add($"<em>−{Fmt.Num(c.Neg)}</em>");
        if (ot != "") sub.Add(ot);
        if (c.Neg != 0 && c.Mins == 0 && sub.Count == 0) return new(main);
        return sub.Count > 0 && c.Cls != "o"
            ? new($"<span class=\"dd\">{(c.Neg != 0 && c.Mins != 0 ? Fmt.Num(c.Mins / 60m) : main)}{string.Concat(sub)}</span>")
            : new(main);
    }
}
