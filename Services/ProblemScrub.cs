using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services.Assistant;

namespace Olympus_2.Services;

/// <summary>
/// Cuts personal data out of log lines before they go into a problem report (Q23): passwords, keys and tokens; e-mail addresses,
/// telephone numbers and labelled patient identifiers (<see cref="AssistantPrivacy"/>); folders and file names (both can hold a
/// person's name); web and network addresses; street addresses; long numbers and DICOM ids; and the names of the people Olympus knows.
/// It rather cuts too much than too little, and the person still sees and can change the result. Stack frames keep the code's names.
/// </summary>
public static partial class ProblemScrub
{
    public const string Name = "[name]", File = "[file]", Secret = "[secret]", Number = "[number]", Address = "[address]";

    private const RegexOptions Plain = RegexOptions.CultureInvariant;
    private const RegexOptions AnyCase = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    // A PEM block, whole.
    [GeneratedRegex(@"-----BEGIN [^-]+-----.*?(-----END [^-]+-----|\z)", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Pem();

    // "Authorization: Bearer abc", "Cookie: a=b; c=d": the rest of the line.
    [GeneratedRegex(@"\b(authorization|proxy-authorization|cookie|set-cookie)(""?\s*[:=]\s*)[^\r\n]+", AnyCase)]
    private static partial Regex SecretHeader();

    // "Data Source=C:\x.db;Password=abc", "Server=10.0.0.1;User Id=sa;Pwd=x": a connection string, to the end of the line.
    [GeneratedRegex(@"\b(?:data source|datasource|server|initial catalog|user id|uid)\s*=\s*[^\r\n]+", AnyCase)]
    private static partial Regex ConnectionString();

    // password=abc, "refresh_token": "abc", api-key: abc, PIN 1234, pwd 'a b c'.
    [GeneratedRegex(@"\b([\w-]*(?:password|passwd|passphrase|pwd|secret|token|api[_-]?key|access[_-]?key|private[_-]?key|credential|signature|one-time code|pin))(\b[""']?(?:\s*[:=]\s*|\s+(?:is|was)\s+|\s+(?=\S*\d)))(""[^""\r\n]*""|'[^'\r\n]*'|[^\s,;)""']+)", AnyCase)]
    private static partial Regex LabelledSecret();

    [GeneratedRegex(@"\bbearer\s+\S+", AnyCase)]
    private static partial Regex Bearer();

    // A long run of letters and digits with both in it: a key, a token, a hash, a record id.
    [GeneratedRegex(@"(?<![\w.])(?=[\w+/=.~-]*\d)(?=[\w+/=.~-]*[A-Za-z])(?:eyJ[\w.=-]{10,}|sk-[\w-]{8,}|[A-Za-z0-9_=~-]{20,}|[A-Za-z0-9+/=]{40,})(?!\w)", Plain)]
    private static partial Regex LongToken();

    [GeneratedRegex(@"\b([a-z][a-z0-9+.-]*)://[^\s'""<>)]+", AnyCase)]
    private static partial Regex Url();

    // "2026-12-15 09:14:02.118 [ERROR] ": the start of a log entry stays as it is.
    [GeneratedRegex(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} \[\w+\] ", Plain)]
    private static partial Regex Stamp();

    // A stack frame: "   at Olympus_2.X.Y() in C:\src\Olympus\X.cs:line 5".
    [GeneratedRegex(@"^\s+at\s", Plain)]
    private static partial Regex Frame();

    [GeneratedRegex(@"\sin\s.*?([^\\/\r\n]+):line\s(\d+)", Plain)]
    private static partial Regex FrameFile();

    // C:\..., \\server\..., /Users/..., /home/..., %APPDATA%\...: to the closing quote, or to the end of the line (a name can have spaces).
    [GeneratedRegex(@"(?<=(['""]))(?:[A-Z]:[\\/]|\\\\|/(?:Users|home|var|tmp|Volumes|mnt|private|media)/|%\w+%[\\/]|~/).*?(?=\1)", AnyCase)]
    private static partial Regex QuotedPath();

    [GeneratedRegex(@"(?<!\w)(?:[A-Z]:[\\/]|\\\\\w|/(?:Users|home|var|tmp|Volumes|mnt|private|media)/|%\w+%[\\/]|~/)[^\r\n'""<>|]*", AnyCase)]
    private static partial Regex OpenPath();

    // 'Jane Doe dose report.pdf': a file name without its folder.
    [GeneratedRegex(@"(['""])[^'""\r\n\\/]+\.(pdf|csv|xlsx?|docx?|dcm|jpe?g|png|tiff?|txt|zip|eml|msg|rtf|xml|json|bak|db)\1", AnyCase)]
    private static partial Regex QuotedFileName();

    [GeneratedRegex(@"\b\d{1,3}(?:\.\d{1,3}){3}(?::\d+)?\b", Plain)]
    private static partial Regex Ip();

    [GeneratedRegex(@"(?<![\w:])(?:[0-9a-f]{0,4}:){3,7}[0-9a-f]{1,4}(?![\w:])", AnyCase)]
    private static partial Regex IpV6();

    [GeneratedRegex(@"\b\d{1,6}[A-Za-z]?,?\s+(?:\p{Lu}[\p{L}'.-]*\s+){1,4}(?:Street|St|Road|Rd|Avenue|Ave|Lane|Ln|Drive|Dr|Boulevard|Blvd|Court|Ct|Way|Place|Pl|Square|Sq|Highway|Hwy)\b\.?", Plain)]
    private static partial Regex Street();

    // A DICOM id (1.2.840...), and a run of 7 digits or more (a record number, a telephone number in one piece).
    [GeneratedRegex(@"(?<![\w.])\d+(?:\.\d+){4,}(?![\w.])|(?<![\w.])\d{7,}(?!\w)", Plain)]
    private static partial Regex LongNumber();

    [GeneratedRegex(@"\b(Dr|Mr|Mrs|Ms|Miss|Prof)\.?\s+\p{Lu}[\p{L}'’-]+(?:\s+\p{Lu}[\p{L}'’-]+)?", Plain)]
    private static partial Regex TitledName();

    [GeneratedRegex(@"\b(user(?:name)?|account|signed in as|contact|physicist|operator|first name|last name|full name|computer|machine|host)(""?\s*[:=]\s*)(""[^""\r\n]*""|'[^'\r\n]*'|[^\r\n,;]+)", AnyCase)]
    private static partial Regex LabelledName();

    [GeneratedRegex(@"[\p{L}\p{N}](?:[\p{L}\p{M}\p{N}._'’-]*[\p{L}\p{M}\p{N}])?", Plain)]
    private static partial Regex Word();

    [GeneratedRegex(@"\p{L}[\p{L}\p{M}]+", Plain)]
    private static partial Regex Letters();

    /// <summary>
    /// The text with the personal data cut out. <paramref name="names"/> are people's names and usernames (<see cref="KnownNames"/>), each word of them
    /// is cut; <paramref name="phrases"/> are the names of sites and site groups and serial numbers (<see cref="KnownPhrases"/>), cut as a whole, from 2 characters.
    /// </summary>
    public static string Clean(string? text, IEnumerable<string> names, IEnumerable<string>? phrases = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var (whole, parts) = NameSets(names);
        var known = (phrases ?? []).Where(p => p.Trim().Length >= 2 && p.Any(char.IsLetterOrDigit)).Select(p => p.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(p => p.Length).ToList();
        var cut = Pem().Replace(text.Replace("\r\n", "\n", StringComparison.Ordinal), Secret);
        return string.Join('\n', cut.Split('\n').Select(line => 
        {
            var stamp = Stamp().Match(line).Value;
            return stamp + CleanLine(line[stamp.Length..], whole, parts, known);
        }));
    }

    private static string CleanLine(string line, HashSet<string> whole, HashSet<string> parts, List<string> known)
    {
        var isFrame = Frame().IsMatch(line);
        if (isFrame) line = FrameFile().Replace(line, " in $1:line $2");
        line = SecretHeader().Replace(line, "$1$2" + Secret);
        line = Bearer().Replace(line, Secret);
        line = ConnectionString().Replace(line, Secret);
        line = LabelledSecret().Replace(line, "$1$2" + Secret);
        line = Url().Replace(line, "$1://" + Address);
        line = QuotedPath().Replace(line, File);
        line = OpenPath().Replace(line, File);
        line = QuotedFileName().Replace(line, "$1" + File + "$1");
        if (isFrame) return line;   // only code names are left
        foreach (var phrase in known)
            if (line.Contains(phrase, StringComparison.OrdinalIgnoreCase))
                line = Regex.Replace(line, $@"(?<!\w){Regex.Escape(phrase)}(?!\w)", Name, AnyCase);
        line = AssistantPrivacy.Scrub(line).Text;
        line = LongToken().Replace(line, Secret);
        line = Ip().Replace(line, Address);
        line = IpV6().Replace(line, Address);
        line = Street().Replace(line, Address);
        line = LongNumber().Replace(line, Number);
        line = LabelledName().Replace(line, "$1$2" + Name);
        line = TitledName().Replace(line, Name);
        return Word().Replace(line, m => whole.Contains(m.Value) ? Name : Letters().Replace(m.Value, p => parts.Contains(p.Value) ? Name : p.Value));
    }

    /// <summary>Whole names and usernames, and each word of a name ("Dana", "Lee"). A one-letter part is no name.</summary>
    private static (HashSet<string> Whole, HashSet<string> Parts) NameSets(IEnumerable<string> names)
    {
        var whole = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            whole.Add(name.Trim());
            foreach (Match part in Letters().Matches(name))
                if (!NotNames.Contains(part.Value)) parts.Add(part.Value);
        }
        return (whole, parts);
    }

    /// <summary>Words that usernames and contacts often have and every log needs.</summary>
    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
        { "Olympus", "System", "Administrator", "Admin", "User", "Test", "Error", "The", "and", "or", "of", "in", "at", "to", "not", "Service", "Desk", "Physics", "Department", "Office", "Info", "Warn" };

    /// <summary>The names of the accounts and contacts of this practice, and of this computer and its Windows user.</summary>
    public static IReadOnlyList<string> KnownNames()
    {
        var names = new List<string> { Environment.UserName, Environment.MachineName };
        foreach (var sql in new[] { "SELECT FirstName, LastName, Username FROM Users", "SELECT Name, NULL, NULL FROM SiteContacts" })
            foreach (var row in Db.Query(sql, r => new[] { r.Str(0), r.Str(1), r.Str(2) }))
                names.AddRange(row.OfType<string>());
        return names;
    }

    /// <summary>The names of the sites and site groups and the units' serial numbers of this practice.</summary>
    public static IReadOnlyList<string> KnownPhrases() =>
        Db.Query("SELECT FacilityName FROM Sites UNION SELECT SiteName FROM Sites UNION SELECT Name FROM HealthSystems UNION SELECT SerialNumber FROM Units", r => r.Str(0)).OfType<string>().ToList();
}
