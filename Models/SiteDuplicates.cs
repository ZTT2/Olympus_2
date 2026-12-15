using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Olympus_2.Models;

/// <summary>One existing site that looks like the one being added (Q36): why it looks alike.</summary>
public sealed record SiteMatch(Sites Site, string Reason, bool SameName);

/// <summary>
/// Q36: finds existing sites whose name or street address is the same as, or very close to, a new site's. Pure: case, punctuation and
/// the common short forms (St / Street, Rd / Road, Ave / Avenue …) are ignored; names also match by token overlap or a small edit
/// distance. It only advises: the Add Site dialog shows the matches, it never blocks.
/// </summary>
public static class SiteDuplicates
{
    private static readonly Dictionary<string, string> Short = new(StringComparer.Ordinal)
    {
        ["street"] = "st", ["str"] = "st", ["road"] = "rd", ["avenue"] = "ave", ["av"] = "ave", ["drive"] = "dr", ["boulevard"] = "blvd",
        ["lane"] = "ln", ["court"] = "ct", ["place"] = "pl", ["parkway"] = "pkwy", ["highway"] = "hwy", ["suite"] = "ste", ["floor"] = "fl",
        ["north"] = "n", ["south"] = "s", ["east"] = "e", ["west"] = "w", ["mount"] = "mt", ["saint"] = "st", ["center"] = "ctr",
        ["centre"] = "ctr", ["hospital"] = "hosp", ["medical"] = "med", ["and"] = "",
    };

    /// <summary>Lower case, punctuation to spaces, short forms for the common words.</summary>
    public static string Normalise(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Trim().ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        var words = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => Short.TryGetValue(w, out var s) ? s : w)
            .Where(w => w.Length > 0);
        return string.Join(' ', words);
    }

    /// <summary>The existing sites that look like the new one, best first. <paramref name="editingId"/> is skipped.</summary>
    public static IReadOnlyList<SiteMatch> Find(string? name, string? addressLine1, string? zip, IEnumerable<Sites> existing, int? editingId = null)
    {
        var n = Normalise(name);
        var a = Normalise(addressLine1);
        var z = Digits(zip);
        var found = new List<(SiteMatch Match, int Rank)>();
        foreach (var site in existing)
        {
            if (editingId is not null && site.SiteID == editingId) continue;
            var sn = Normalise(site.Name);
            var sa = Normalise(site.AddressLine1);
            var sz = Digits(site.ZIP);

            var sameName = n.Length > 0 && n == sn;
            var similarName = !sameName && n.Length > 0 && sn.Length > 0 && NamesAlike(n, sn);
            var sameAddress = a.Length > 0 && a == sa && !(z.Length > 0 && sz.Length > 0 && z != sz);

            if (!sameName && !similarName && !sameAddress) continue;
            var reason = sameName && sameAddress ? "Same name and address"
                : sameName ? "Same name"
                : sameAddress && similarName ? "Similar name, same address"
                : sameAddress ? "Same address"
                : "Similar name";
            found.Add((new SiteMatch(site, reason, sameName), sameName ? 0 : sameAddress ? 1 : 2));
        }
        return found.OrderBy(f => f.Rank).Select(f => f.Match).ToList();
    }

    private static string Digits(string? text) => new((text ?? "").Where(char.IsDigit).Take(5).ToArray());

    /// <summary>Token overlap of at least 80 % or an edit distance of at most 15 % of the longer name.</summary>
    internal static bool NamesAlike(string a, string b)
    {
        var ta = a.Split(' ').ToHashSet();
        var tb = b.Split(' ').ToHashSet();
        var overlap = ta.Intersect(tb).Count() / (double)Math.Max(ta.Count, tb.Count);
        if (overlap >= 0.8 && Math.Min(ta.Count, tb.Count) >= 2) return true;
        var longest = Math.Max(a.Length, b.Length);
        return longest >= 6 && Distance(a, b) <= Math.Max(1, (int)(longest * 0.15));
    }

    /// <summary>Levenshtein distance.</summary>
    internal static int Distance(string a, string b)
    {
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) prev[j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }
}
