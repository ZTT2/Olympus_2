using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Reporting;

namespace Olympus_2.Services;

/// <summary>One place a typed shortcut was found: the characters from <see cref="Start"/> for <see cref="Length"/> become <see cref="Text"/>.</summary>
public sealed record ShortcutExpansion(int Start, int Length, string Word, string Text);

/// <summary>
/// Q61: text shortcuts. A word typed as ";word" (at the start of a text or after a space or line break) becomes its text when space, Tab or
/// Enter follows. Three sources, first match wins: your own (Settings › Writing aids, this computer), the practice's (a shared report
/// snippet named with one word, kept by administrators under Report Templates), and the starters shipped with the app.
/// </summary>
public static class TextShortcuts
{
    /// <summary>The starters: short phrases a physicist writes every day.</summary>
    public static IReadOnlyDictionary<string, string> Starters { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["nsf"] = "No significant findings; all tests within limits.",
        ["rt"] = "Retest after service.",
        ["pass"] = "All measurements are within the limits.",
        ["nf"] = "No findings.",
        ["fu"] = "Follow-up required; see the follow-up list.",
        ["rd"] = "Reference data confirmed against the manufacturer's specification.",
    };

    /// <summary>Your own shortcuts; replaced by Settings (and by tests).</summary>
    internal static Func<IReadOnlyDictionary<string, string>> Personal { get; set; } =
        () => UiScaleService.Settings.Writing?.Shortcuts ?? new Dictionary<string, string>();

    /// <summary>The practice's shortcuts (one-word snippet names); replaced by tests.</summary>
    internal static Func<IReadOnlyDictionary<string, string>> Practice { get; set; } = ReadPractice;

    private static IReadOnlyDictionary<string, string>? _practice;
    private static DateTime _practiceRead;

    private static IReadOnlyDictionary<string, string> ReadPractice()
    {
        if (_practice is not null && DateTime.UtcNow - _practiceRead < TimeSpan.FromMinutes(2)) return _practice;
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var s in ReportSnippets.List())
                if (IsWord(s.Name) && !string.IsNullOrWhiteSpace(s.Text)) found[s.Name.Trim()] = s.Text;
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            // No database yet (start-up, tests): the starters still work.
        }
        _practiceRead = DateTime.UtcNow;
        return _practice = found;
    }

    /// <summary>Puts the real sources back (tests replace them).</summary>
    internal static void ResetSources()
    {
        Personal = () => UiScaleService.Settings.Writing?.Shortcuts ?? new Dictionary<string, string>();
        Practice = ReadPractice;
    }

    /// <summary>Forgets the cached practice shortcuts (after snippets changed).</summary>
    public static void Refresh() => _practice = null;

    private static readonly Regex WordPattern = new(@"^[A-Za-z][A-Za-z0-9]{0,23}$", RegexOptions.Compiled);

    /// <summary>True for a shortcut word: a letter then letters or digits, at most 24 characters (no ";", no spaces).</summary>
    public static bool IsWord(string? word) => word is not null && WordPattern.IsMatch(word.Trim());

    /// <summary>The text of a shortcut word (without the ";"), or null.</summary>
    public static string? Lookup(string word)
    {
        static string? Find(IReadOnlyDictionary<string, string> from, string word) =>
            from.FirstOrDefault(p => string.Equals(p.Key.Trim(), word, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(p.Value)).Value;
        return Find(Personal(), word) ?? Find(Practice(), word) ?? Find(Starters, word);
    }

    /// <summary>The shortcuts whose word starts with <paramref name="prefix"/> (an empty prefix lists the first few), sorted, at most <paramref name="max"/>.</summary>
    public static IReadOnlyList<(string Word, string Text)> Matches(string prefix, int max = 6)
    {
        var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (w, t) in Starters) all[w] = t;
        foreach (var (w, t) in Practice()) all[w] = t;
        foreach (var (w, t) in Personal()) if (IsWord(w) && !string.IsNullOrWhiteSpace(t)) all[w.Trim()] = t;
        return all.Where(p => p.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Take(max).Select(p => (p.Key, p.Value)).ToList();
    }

    /// <summary>The ";word" ending at <paramref name="caret"/> (the typed part so far), or null when the caret is not right after one.</summary>
    public static (int Start, string Word)? WordBefore(string? text, int caret)
    {
        if (string.IsNullOrEmpty(text) || caret < 2 || caret > text.Length) return null;
        var i = caret;
        while (i > 0 && (char.IsLetterOrDigit(text[i - 1]))) i--;
        if (i == caret || i == 0 || text[i - 1] != ';') return null;
        var semicolon = i - 1;
        if (semicolon > 0 && !char.IsWhiteSpace(text[semicolon - 1])) return null;   // "a;b" is not a shortcut
        return (semicolon, text[i..caret]);
    }

    /// <summary>The expansion for the ";word" just before <paramref name="caret"/>, or null when there is none or it names no shortcut.</summary>
    public static ShortcutExpansion? TryExpand(string? text, int caret)
    {
        if (WordBefore(text, caret) is not { } found || Lookup(found.Word) is not { } expansion) return null;
        return new ShortcutExpansion(found.Start, caret - found.Start, found.Word, expansion);
    }
}
