using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>What an export is about, for the file name and folder pattern of Settings › Exports (Q17). Any part may be missing.</summary>
public sealed record ExportContext(string? Client = null, string? Site = null, string? Unit = null, string? Test = null,
    DateTime? Date = null, string? Type = null)
{
    /// <summary>The context of an export about one unit: the site's parent facility is the client.</summary>
    public static ExportContext For(Models.Sites? site, Models.Units? unit, string? test = null, DateTime? date = null, string? type = null) =>
        new(site?.FacilityName, site?.Name, unit is null ? null : ExportService.UnitLabel(unit), test, date, type);
}

/// <summary>
/// Q17: builds the path of an export from the Settings › Exports patterns. Pure: no file is touched except through
/// <paramref name="exists"/>. Tokens are <c>{Client} {Site} {Unit} {Test} {Date} {Year} {Type}</c>; a value can never add a folder or
/// climb out of the base folder; the name is safe on Windows, macOS and Linux; a name already taken gets " (2)", " (3)" … and nothing
/// is ever overwritten.
/// </summary>
public static class ExportNaming
{
    public const string DefaultFolderPattern = "{Client}/{Site}/{Year}";
    public const string DefaultFilePattern = "{Site}_{Unit}_{Test}_{Date}";
    public static readonly IReadOnlyList<string> TokenNames = new[] { "Client", "Site", "Unit", "Test", "Date", "Year", "Type" };

    private const int MaxPart = 80;
    private const int MaxFileName = 120;
    private const int MaxPath = 240;

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>One value or pattern segment made safe as a single file or folder name ("" when nothing is left).</summary>
    public static string CleanPart(string? text, int max = MaxPart)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Trim())
            sb.Append(c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' || char.IsControl(c) ? '_' : c);
        var s = Regex.Replace(sb.ToString(), @"\.{2,}", ".").Trim(' ', '.', '_');
        if (s.Length > max) s = s[..max].TrimEnd(' ', '.', '_');
        if (s.Length == 0) return "";
        var stem = s.Contains('.') ? s[..s.IndexOf('.')] : s;
        return Reserved.Contains(stem) ? "_" + s : s;
    }

    /// <summary>The value of one token; empty when the context does not know it.</summary>
    private static string Value(string token, ExportContext c, DateTime today, string extension)
    {
        var date = c.Date ?? today;
        return token.ToLowerInvariant() switch
        {
            "client" => CleanPart(c.Client),
            "site" => CleanPart(c.Site),
            "unit" => CleanPart(c.Unit),
            "test" => CleanPart(c.Test),
            "date" => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "year" => date.ToString("yyyy", CultureInfo.InvariantCulture),
            "type" => CleanPart(c.Type ?? extension.TrimStart('.').ToUpperInvariant()),
            _ => ""
        };
    }

    private static string Expand(string segment, ExportContext c, DateTime today, string extension) =>
        Regex.Replace(segment, @"\{(\w+)\}", m => Value(m.Groups[1].Value, c, today, extension));

    /// <summary>True when the file pattern names one of the tokens that say what the export is about (client, site, unit, test).</summary>
    private static bool AboutTokens(string pattern) =>
        Regex.IsMatch(pattern, @"\{(Client|Site|Unit|Test)\}", RegexOptions.IgnoreCase);

    /// <summary>The folder segments of <paramref name="folderPattern"/> for the context, each safe; empty segments are left out.</summary>
    public static IReadOnlyList<string> FolderParts(string? folderPattern, ExportContext context, DateTime today, string extension) =>
        (folderPattern ?? "").Split('/', '\\').Select(s => CleanPart(Expand(s, context, today, extension))).Where(s => s.Length > 0).ToList();

    /// <summary>The file name without extension: the pattern's result, or <paramref name="fallbackStem"/> when none of its subject tokens had a value.</summary>
    public static string FileStem(string? filePattern, ExportContext context, DateTime today, string extension, string fallbackStem)
    {
        var pattern = string.IsNullOrWhiteSpace(filePattern) ? DefaultFilePattern : filePattern;
        var stem = Expand(pattern.Replace('/', '_').Replace('\\', '_'), context, today, extension);
        stem = Regex.Replace(stem, @"([_ -])[_ -]+", "$1").Trim(' ', '_', '-');
        var subject = new[] { context.Client, context.Site, context.Unit, context.Test }.Any(v => !string.IsNullOrWhiteSpace(v));
        if (!subject || stem.Length == 0 || !AboutTokens(pattern)) stem = CleanPart(fallbackStem, MaxFileName);
        stem = CleanPart(stem, MaxFileName);
        return stem.Length == 0 ? "Export" : stem;
    }

    /// <summary>
    /// The full path for an export: base folder, pattern folders, file name and <paramref name="extension"/> (with the dot). Null when the
    /// base folder is blank or the result would leave it. A taken name gets " (2)", " (3)" … (<paramref name="exists"/> answers for a path).
    /// </summary>
    public static string? Build(string? baseFolder, string? folderPattern, string? filePattern, ExportContext context, DateTime today,
        string extension, string fallbackStem, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(baseFolder)) return null;
        if (!extension.StartsWith('.')) extension = "." + extension;
        var root = Path.GetFullPath(baseFolder.Trim());
        var folder = root;
        foreach (var part in FolderParts(folderPattern, context, today, extension)) folder = Path.Combine(folder, part);
        var stem = FileStem(filePattern, context, today, extension, fallbackStem);
        var room = MaxPath - folder.Length - extension.Length - 6;   // the folder, a separator, " (99)"
        if (room < 8) return null;
        if (stem.Length > room) stem = stem[..room].TrimEnd(' ', '.', '_');
        if (stem.Length > MaxFileName - extension.Length) stem = stem[..(MaxFileName - extension.Length)];

        var path = Path.Combine(folder, stem + extension);
        for (var n = 2; exists(path) && n < 1000; n++) path = Path.Combine(folder, $"{stem} ({n}){extension}");
        if (exists(path)) return null;
        return GlobalConfig.IsUnder(path, root) ? path : null;
    }

    /// <summary>The live example line of Settings › Exports: the path the patterns give for a sample export.</summary>
    public static string Example(string? baseFolder, string? folderPattern, string? filePattern, DateTime today) =>
        Build(string.IsNullOrWhiteSpace(baseFolder) ? "Exports" : baseFolder, folderPattern, filePattern,
            new ExportContext("Mercy Health", "Mercy North", "GE Revolution CT", "CT Dose", today), today, ".pdf", "Report", _ => false)
        ?? "That pattern does not give a usable name.";

    /// <summary>Unknown tokens in a pattern (so Settings can say "{Size} is not a token").</summary>
    public static IReadOnlyList<string> UnknownTokens(string? pattern) =>
        Regex.Matches(pattern ?? "", @"\{(\w*)\}").Select(m => m.Groups[1].Value)
            .Where(t => !TokenNames.Contains(t, StringComparer.OrdinalIgnoreCase)).Distinct().ToList();
}
