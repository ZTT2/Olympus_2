using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>A word the spell checker does not know: where it starts, how long it is and the word itself.</summary>
public sealed record Misspelling(int Start, int Length, string Word);

/// <summary>What looks a word up in a general English dictionary (a seam, so tests can use a small fake).</summary>
public interface ISpellEngine
{
    bool IsCorrect(string word);
    IReadOnlyList<string> Suggest(string word);
}

/// <summary>
/// Q25: the spell checker for notes and findings. The English word list is the one Windows ships (the Windows Spell Checking API, en-US,
/// works offline; nothing is bundled and no package is added). On other systems there is no engine yet, so nothing is underlined and
/// Settings says so. On top of the engine sits the physics dictionary: the terms of <see cref="PhysicsTerms"/>, the words of
/// <c>Glossary/SpellWords.txt</c> (abbreviations, units, manufacturers), the names of your sites and units, your own words (Add to
/// dictionary, kept in Settings) and the words you chose to ignore this session. Words with digits, all-capital words and words with a
/// capital inside (kVp, mAs, CTDIvol) are never checked.
/// </summary>
public static class SpellCheck
{
    private static readonly Regex WordPattern = new(@"[\p{L}][\p{L}'’]*", RegexOptions.Compiled);
    private static readonly object Gate = new();
    private static ISpellEngine? _engine;
    private static bool _engineTried;
    private static HashSet<string>? _builtIn;
    private static HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private static DateTime _namesRead = DateTime.MinValue;
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The English engine; null when this system has none. Tests may set their own.</summary>
    public static ISpellEngine? Engine
    {
        get
        {
            lock (Gate)
            {
                if (_engine is null && !_engineTried)
                {
                    _engineTried = true;
                    _engine = OperatingSystem.IsWindows() ? WindowsSpellEngine.TryCreate() : null;
                }
                return _engine;
            }
        }
        set { lock (Gate) { _engine = value; _engineTried = true; } }
    }

    /// <summary>True when the spell check is on in Settings.</summary>
    public static bool IsOn => UiScaleService.Settings.Writing?.SpellCheck != false;

    /// <summary>Replaces what the names of sites and units come from (tests).</summary>
    internal static Func<IEnumerable<string>> NameSource { get; set; } = ReadNames;

    private static IEnumerable<string> ReadNames()
    {
        var names = new List<string>();
        try
        {
            foreach (var s in EquipmentManager.GetSites()) { names.Add(s.Name ?? ""); names.Add(s.FacilityName ?? ""); names.Add(s.City ?? ""); }
            foreach (var u in EquipmentManager.GetUnits()) { names.Add(u.Make ?? ""); names.Add(u.Model ?? ""); names.Add(u.Department ?? ""); names.Add(u.Room ?? ""); }
            // Resources: every make and model of the reference models, and the publisher and title of each document.
            foreach (var m in ReferenceDataManager.GetReferenceModels()) { names.Add(m.Make ?? ""); names.Add(m.Model ?? ""); }
            foreach (var d in ReferenceDataManager.GetResources()) { names.Add(d.Publisher ?? ""); names.Add(d.Title ?? ""); }
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or InvalidOperationException or NullReferenceException) { }
        return names;
    }

    private static IEnumerable<string> WordsOf(string? text) =>
        string.IsNullOrWhiteSpace(text) ? [] : WordPattern.Matches(text).Select(m => m.Value.Trim('\'', '’'));

    private static HashSet<string> BuiltIn()
    {
        lock (Gate)
        {
            if (_builtIn is not null) return _builtIn;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var term in PhysicsTerms.All)
            {
                foreach (var w in WordsOf(term.Term)) set.Add(w);
                foreach (var m in term.Match) foreach (var w in WordsOf(m)) set.Add(w);
            }
            using var stream = typeof(SpellCheck).Assembly.GetManifestResourceStream("Glossary.SpellWords.txt");
            if (stream is not null)
            {
                using var reader = new StreamReader(stream);
                while (reader.ReadLine() is { } line)
                    if (line.Length > 0 && line[0] != '#') foreach (var w in WordsOf(line)) set.Add(w);
            }
            return _builtIn = set;
        }
    }

    private static bool IsKnownName(string word)
    {
        lock (Gate)
        {
            if (DateTime.UtcNow - _namesRead > TimeSpan.FromMinutes(2))
            {
                _names = new HashSet<string>(NameSource().SelectMany(WordsOf), StringComparer.OrdinalIgnoreCase);
                _namesRead = DateTime.UtcNow;
            }
            return _names.Contains(word);
        }
    }

    /// <summary>True when <paramref name="word"/> is in the physics dictionary, your sites and units, your own words or the ignore list.</summary>
    public static bool IsKnown(string word)
    {
        var personal = UiScaleService.Settings.Writing?.PersonalWords;
        lock (Gate) { if (Ignored.Contains(word)) return true; }
        return BuiltIn().Contains(word) || IsKnownName(word)
            || (personal is not null && personal.Any(p => string.Equals(p, word, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The words this text is not sure of. Safe to call off the UI thread. Empty when there is no engine.</summary>
    public static IReadOnlyList<Misspelling> Find(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || Engine is not { } engine) return [];
        var found = new List<Misspelling>();
        foreach (Match m in WordPattern.Matches(text))
        {
            var start = m.Index;
            var word = m.Value;
            while (word.Length > 0 && word[^1] is '\'' or '’') word = word[..^1];
            if (word.Length < 3 || !IsCheckable(text, start, word)) continue;
            if (IsKnown(word)) continue;
            bool ok;
            try { ok = engine.IsCorrect(word); }
            catch (Exception e) when (e is COMException or InvalidCastException or NotSupportedException) { return []; }
            if (!ok) found.Add(new Misspelling(start, word.Length, word));
        }
        return found;
    }

    /// <summary>False for a word that is a code more than a word: capitals inside, all capitals, digits next to it, part of an address.</summary>
    internal static bool IsCheckable(string text, int start, string word)
    {
        if (word.Skip(1).Any(char.IsUpper)) return false;                    // ALL CAPS, kVp, mAs, CTDIvol
        var before = start > 0 ? text[start - 1] : ' ';
        var afterIndex = start + word.Length;
        var after = afterIndex < text.Length ? text[afterIndex] : ' ';
        if (char.IsDigit(before) || char.IsDigit(after)) return false;     // 5mm, mm2
        if (before is '@' or '/' or '\\' or '_' or '#' or '%' || after is '@' or '/' or '\\' or '_') return false;
        if (text.LastIndexOf('{', start) is var open and >= 0 && open > text.LastIndexOf('}', start)) return false;   // a report token {Client}
        if (before == '.' && start > 1 && char.IsLetterOrDigit(text[start - 2])) return false;     // file.txt, www.site
        if (after == '.' && afterIndex + 1 < text.Length && char.IsLetter(text[afterIndex + 1])) return false;
        return true;
    }

    /// <summary>Up to five suggestions for a word, from the engine.</summary>
    public static IReadOnlyList<string> Suggest(string word)
    {
        try { return Engine?.Suggest(word).Take(5).ToList() ?? []; }
        catch (Exception e) when (e is COMException or InvalidCastException or NotSupportedException) { return []; }
    }

    /// <summary>Adds a word to your own dictionary (this computer; Settings › Writing aids).</summary>
    public static void AddToDictionary(string word)
    {
        var w = UiScaleService.Settings.Writing ??= new WritingOptions();
        if (!w.PersonalWords.Any(p => string.Equals(p, word, StringComparison.OrdinalIgnoreCase))) w.PersonalWords.Add(word);
        UiScaleService.Save();
    }

    /// <summary>Stops marking a word until Olympus closes.</summary>
    public static void IgnoreForNow(string word)
    {
        lock (Gate) Ignored.Add(word);
    }

    internal static void ResetForTests()
    {
        lock (Gate) { Ignored.Clear(); _namesRead = DateTime.MinValue; _names = new(StringComparer.OrdinalIgnoreCase); NameSource = ReadNames; _engineTried = false; _engine = null; }
    }
}

/// <summary>The English (en-US) engine of Windows: <c>ISpellCheckerFactory</c> from Windows 8 on. Calls are serialised.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class WindowsSpellEngine : ISpellEngine
{
    private readonly ISpellChecker _checker;
    private readonly object _gate = new();

    private WindowsSpellEngine(ISpellChecker checker) => _checker = checker;

    public static ISpellEngine? TryCreate()
    {
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"));
            if (type is null || Activator.CreateInstance(type) is not ISpellCheckerFactory factory) return null;
            return factory.IsSupported("en-US") ? new WindowsSpellEngine(factory.CreateSpellChecker("en-US")) : null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or PlatformNotSupportedException or NotSupportedException or TypeLoadException) { return null; }
    }

    public bool IsCorrect(string word)
    {
        lock (_gate)
        {
            var errors = _checker.Check(word);
            var hr = errors.Next(out var error);
            if (hr != 0) return true;                       // S_FALSE: no error
            if (error is not null) Marshal.ReleaseComObject(error);
            return false;
        }
    }

    public IReadOnlyList<string> Suggest(string word)
    {
        var list = new List<string>();
        lock (_gate)
        {
            var strings = _checker.Suggest(word);
            var buffer = new string[1];
            while (list.Count < 8 && strings.Next(1, buffer, IntPtr.Zero) == 0) list.Add(buffer[0]);
        }
        return list;
    }

    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellCheckerFactory
    {
        IEnumString SupportedLanguages { get; }
        [return: MarshalAs(UnmanagedType.Bool)] bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag);
        ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string languageTag);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISpellChecker
    {
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetLanguageTag();
        IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumSpellingError
    {
        [PreserveSig] int Next([MarshalAs(UnmanagedType.Interface)] out object? error);
    }
}
