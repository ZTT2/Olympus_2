using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>
/// A nuclide whose values differ between the reader before A14-22 and the tolerant reader: <see cref="Fields"/> the file's
/// values now applied, <see cref="NoLongerApplied"/> the ones the old reader applied that the tolerant reader rejects (the
/// built-in value is used again).
/// </summary>
public sealed record RadionuclideDataChange(string Nuclide, IReadOnlyList<string> Fields)
{
    public IReadOnlyList<string> NoLongerApplied { get; init; } = [];

    /// <summary>"Tc-99m (HalfLifeHours, Fits.Wood; no longer applied: Lead)".</summary>
    public string Text => $"{Nuclide} ({string.Join("; ", new[] { string.Join(", ", Fields), NoLongerApplied.Count == 0 ? "" : "no longer applied: " + string.Join(", ", NoLongerApplied) }.Where(s => s.Length > 0))})";

    /// <summary>"Tc-99m (HalfLifeHours, Fits.Wood)": the values the file now gives; null when it gives none.</summary>
    public string? AppliedText => Fields.Count == 0 ? null : $"{Nuclide} ({string.Join(", ", Fields)})";
}

/// <summary>
/// What reading radionuclide-data.json gave (A14-22): whether it exists, why it could not be read at all (that blocks
/// nuclear medicine shielding), the problems found (each bad entry skipped, the rest kept), how many entries apply, and
/// the nuclides whose values differ from what the reader before A14-22 made of the same file. Computed on every load,
/// never stored.
/// </summary>
public sealed record RadionuclideDataFileStatus(
    bool Exists,
    string? BlockReason,
    IReadOnlyList<string> Problems,
    int AppliedEntries,
    IReadOnlyList<RadionuclideDataChange> Changes,
    DateTime? LastWriteTime)
{
    public static readonly RadionuclideDataFileStatus Missing = new(false, null, [], 0, [], null);

    /// <summary>The file could not be parsed at all: nuclear medicine shielding is blocked.</summary>
    public bool Blocked => BlockReason is not null;
}

/// <summary>The tolerant reader's result: the accepted entries, the problems, and why the file can't be used at all (or null).</summary>
internal sealed record RadionuclideDataRead(RadionuclideDataFile File, IReadOnlyList<string> Problems, string? BlockReason, int AppliedEntries);

public static partial class RadionuclideDataService
{
    /// <summary>Problems listed in a notice before "and n more (see the log)".</summary>
    private const int ProblemsShown = 5;

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions EntryOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private sealed record State(IReadOnlyList<Radionuclide> All, RadionuclideDataFileStatus Status);

    private static State? _current;

    // Demo data (and only demo data) uses the built-in table whatever the file holds, so it never fails on a blocked file.
    private static readonly AsyncLocal<bool> BuiltInOnly = new();
    private static readonly Lazy<State> BuiltInState = new(() => new State(Build(new RadionuclideDataFile()), RadionuclideDataFileStatus.Missing));

    // Lock-free: the first loads may race and read the file twice; one result wins and every caller sees it.
    private static State Current
    {
        get
        {
            if (BuiltInOnly.Value) return BuiltInState.Value;
            if (Volatile.Read(ref _current) is { } loaded) return loaded;
            Interlocked.CompareExchange(ref _current, Load(), null);
            return Volatile.Read(ref _current)!;
        }
    }

    /// <summary>Re-reads the file (Settings › About › Reload, or after it was edited while the app is running).</summary>
    public static void Reload() => Volatile.Write(ref _current, Load());

    /// <summary>
    /// Until disposed, this flow (async-local) sees only the built-in table and no block: for demo data, which must not
    /// fail or depend on an installation's file.
    /// </summary>
    public static IDisposable UseBuiltInTable()
    {
        var before = BuiltInOnly.Value;
        BuiltInOnly.Value = true;
        return new Restore(() => BuiltInOnly.Value = before);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>What the last read of the file gave.</summary>
    public static RadionuclideDataFileStatus FileStatus => Current.Status;

    /// <summary>Why nuclear medicine shielding calculations and design reports are blocked, or null when they are not.</summary>
    public static string? BlockedMessage => FileStatus.BlockReason is { } reason
        ? $"{FileName} could not be read ({reason}), so nothing that uses radionuclide data is calculated: nuclear medicine " +
          $"shielding, its design reports and check-source verifications. Fix or remove the file, then press Reload in " +
          $"Settings › About (or restart Olympus). {FilePath}"
        : null;

    /// <summary>
    /// The notice for the nuclear medicine screens and Settings: the block, the nuclides the file now changes (shown while
    /// the file differs from what the reader before A14-22 made of it; there is no stored "seen" flag) and the problems.
    /// Null when there is nothing to say.
    /// </summary>
    public static string? Notice
    {
        get
        {
            var status = FileStatus;
            var lines = new List<string>();
            if (BlockedMessage is { } blocked) lines.Add(blocked);
            if (status.Changes.Count > 0)
                lines.Add($"{FileName} is now read in full: {Entries(status.AppliedEntries)} now apply, and values change on reprint " +
                          $"for {string.Join("; ", status.Changes.Select(c => c.Text))}. They are marked user-entered.");
            if (status.Problems.Count > 0)
            {
                var shown = status.Problems.Take(ProblemsShown).ToList();
                var more = status.Problems.Count - shown.Count;
                lines.Add($"{FileName}: {string.Join(" ", shown)}" +
                          (more > 0 ? $" And {more.ToString(CultureInfo.CurrentCulture)} more (see the log)." : ""));
            }

            return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
        }
    }

    /// <summary>"Not read (missing)", "3 entries apply", "Could not be read" for Settings.</summary>
    public static string StatusText
    {
        get
        {
            var status = FileStatus;
            if (!status.Exists) return "Built-in values only (no file yet)";
            if (status.Blocked) return "Could not be read: nuclear medicine shielding is blocked";
            var problems = status.Problems.Count == 0 ? "" : status.Problems.Count == 1 ? ", 1 problem" : $", {status.Problems.Count.ToString(CultureInfo.CurrentCulture)} problems";
            return status.AppliedEntries == 0 ? $"Built-in values only (no entries apply{problems})" : $"{Entries(status.AppliedEntries)} apply{problems}";
        }
    }

    /// <summary>The nuclides whose values differ between the reader before A14-22 and the tolerant reader.</summary>
    public static IReadOnlySet<string> AffectedNuclides =>
        FileStatus.Changes.Select(c => c.Nuclide).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The report line for a design whose sources use <paramref name="nuclides"/>: "Radionuclide data file applied from
    /// &lt;date&gt;; values from it: &lt;list&gt;", or null when none of them is affected. The date is the file's last-write
    /// date: when the tolerant reader first applied it is not recorded.
    /// </summary>
    public static string? AppliedNoteFor(IEnumerable<string?> nuclides)
    {
        var used = nuclides.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var applied = FileStatus.Changes.Where(c => used.Contains(c.Nuclide)).Select(c => c.AppliedText).OfType<string>().ToList();
        if (applied.Count == 0) return null;
        var date = FileStatus.LastWriteTime is { } d ? d.ToString("d", CultureInfo.CurrentCulture) : "an unknown date";
        return $"Radionuclide data file applied from {date}; values from it: {string.Join("; ", applied)}";
    }

    private static string Entries(int n) => n == 1 ? "1 entry" : $"{n.ToString(CultureInfo.CurrentCulture)} entries";

    private static State Load()
    {
        var builtIn = Build(new RadionuclideDataFile());
        string text;
        DateTime written;
        try
        {
            if (!File.Exists(FilePath))
            {
                WriteTemplate();
                return new State(builtIn, RadionuclideDataFileStatus.Missing);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not write the template {FilePath}. Using the built-in radionuclide data only.", e);
            return new State(builtIn, RadionuclideDataFileStatus.Missing);
        }

        try
        {
            text = File.ReadAllText(FilePath);
            written = File.GetLastWriteTime(FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LogService.Warn($"Could not read {FilePath}. Nuclear medicine shielding is blocked until it can be read.", e);
            return new State(builtIn, new RadionuclideDataFileStatus(true, e.Message, [], 0, [], null));
        }

        var read = Read(text);
        if (read.BlockReason is { } reason)
        {
            LogService.Warn($"Could not read {FilePath} ({reason}). Nuclear medicine shielding is blocked until it is fixed or removed.");
            return new State(builtIn, new RadionuclideDataFileStatus(true, reason, read.Problems, 0, [], written));
        }

        foreach (var p in read.Problems) LogService.Warn($"{FileName}: {p}");
        var all = Build(read.File);
        return new State(all, new RadionuclideDataFileStatus(true, null, read.Problems, read.AppliedEntries, Compare(builtIn, LegacyBuild(text, builtIn), all), written));
    }

    /// <summary>What the reader before A14-22 made of <paramref name="text"/>; the built-ins where it ignored the file or could not merge it.</summary>
    private static IReadOnlyList<Radionuclide> LegacyBuild(string text, IReadOnlyList<Radionuclide> builtIn)
    {
        if (LegacyRead(text) is not { } old) return builtIn;
        try
        {
            return Build(old);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or OverflowException)
        {
            LogService.Warn($"{FileName}: the reader before A14-22 could not use this file either; it is compared as ignored.", e);
            return builtIn;
        }
    }

    /// <summary>
    /// The tolerant reader (A14-22), read the way phantom-materials.json is: names ignore case, comments and
    /// trailing commas are allowed, unknown members are reported (not rejected), and an entry with a wrong value is
    /// reported and skipped while the rest are kept. A file that is not JSON at all, or whose Nuclides is not a list,
    /// can't be used (<see cref="RadionuclideDataRead.BlockReason"/>).
    /// </summary>
    internal static RadionuclideDataRead Read(string text)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(text, DocumentOptions);
        }
        catch (JsonException e)
        {
            return new RadionuclideDataRead(new RadionuclideDataFile(), [], e.Message, 0);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new RadionuclideDataRead(new RadionuclideDataFile(), [], "the file must hold one JSON object", 0);

            var problems = new List<string>();
            var file = new RadionuclideDataFile();
            JsonElement? nuclides = null;
            foreach (var member in root.EnumerateObject())
            {
                if (Is(member.Name, nameof(RadionuclideDataFile.Notes))) file.Notes = member.Value.ValueKind == JsonValueKind.String ? member.Value.GetString() : null;
                else if (Is(member.Name, nameof(RadionuclideDataFile.Nuclides))) nuclides = member.Value;
                else problems.Add($"Unknown member '{member.Name}' was ignored.");
            }

            if (nuclides is not { ValueKind: not JsonValueKind.Null } list) return new RadionuclideDataRead(file, problems, null, 0);
            if (list.ValueKind != JsonValueKind.Array)
                return new RadionuclideDataRead(new RadionuclideDataFile(), problems, "Nuclides must be a list", 0);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var index = 0;
            foreach (var element in list.EnumerateArray())
            {
                if (Entry(element, index++, seen, problems) is { } entry) file.Nuclides.Add(entry);
            }

            return new RadionuclideDataRead(file, problems, null, file.Nuclides.Count);
        }
    }

    /// <summary>One entry of Nuclides checked and turned into an override, or null (with the problems added) when it is skipped.</summary>
    private static RadionuclideOverride? Entry(JsonElement element, int index, HashSet<string> seen, List<string> problems)
    {
        var where = $"Nuclides[{index.ToString(CultureInfo.InvariantCulture)}]";
        NuclideEntryJson? json;
        try
        {
            json = element.Deserialize<NuclideEntryJson>(EntryOptions);
        }
        catch (JsonException e)
        {
            var name = element.ValueKind == JsonValueKind.Object ? NameOf(element) : null;
            problems.Add($"{where}{(name is null ? "" : $" ({name})")} could not be read ({e.Message}) and was skipped.");
            return null;
        }

        var key = json?.Name?.Trim();
        if (json is null || string.IsNullOrEmpty(key))
        {
            problems.Add($"{where} has no Name and was skipped.");
            return null;
        }

        where += $" ({key})";
        Unknown(where, json.Extra, problems);
        if (!seen.Add(key))
        {
            problems.Add($"{where}: {key} is listed more than once; only the first entry is used.");
            return null;
        }

        var builtIn = RadionuclideTable.Entries.Any(e => string.Equals(e.Name, key, StringComparison.OrdinalIgnoreCase));
        var entryProblems = new List<string>();
        Positive(nameof(RadionuclideOverride.HalfLifeHours), json.HalfLifeHours, entryProblems);
        Positive(nameof(RadionuclideOverride.ExposureRateConstant), json.ExposureRateConstant, entryProblems);
        Positive(nameof(RadionuclideOverride.DoseRateConstant), json.DoseRateConstant, entryProblems);
        if (!builtIn && json.HalfLifeHours is null)
            entryProblems.Add($"{key} is not a built-in nuclide, so it needs HalfLifeHours.");
        RadionuclideTable.LeadLayers? lead = null;
        if (json.Lead is { } l)
        {
            Unknown($"{where} Lead", l.Extra, problems);
            if (l is { Hvl: { } h, Qvl: { } q, Tvl: { } t, Cvl: { } c, Mvl: { } m } && h > 0 && h < q && q < t && t < c && c < m && double.IsFinite(m))
                lead = new RadionuclideTable.LeadLayers(h, q, t, c, m);
            else
                entryProblems.Add("Lead: Hvl, Qvl, Tvl, Cvl and Mvl must all be given, positive and increasing.");
        }

        var fits = new Dictionary<string, RadionuclideFitOverride>(StringComparer.OrdinalIgnoreCase);
        var written = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (fitKey, fit) in json.Fits ?? new Dictionary<string, FitJson?>())
        {
            var material = fitKey.Trim();
            var known = ShieldingOptions.CalculationMaterials.FirstOrDefault(m => string.Equals(m, material, StringComparison.OrdinalIgnoreCase));
            if (known is null)
            {
                entryProblems.Add($"Fits.{material}: there is no barrier material '{material}' (use {string.Join(", ", ShieldingOptions.CalculationMaterials)}).");
                continue;
            }

            if (written.TryGetValue(known, out var first))
            {
                entryProblems.Add($"Fits.{material} repeats Fits.{first}.");
                continue;
            }

            written[known] = material;
            if (fit is null)
            {
                entryProblems.Add($"Fits.{material} is empty.");
                continue;
            }

            Unknown($"{where} Fits.{material}", fit.Extra, problems);
            if (fit is { Alpha: { } a, Beta: { } b, Gamma: { } g } && a != 0 && g != 0 && double.IsFinite(a) && double.IsFinite(b) && double.IsFinite(g))
                fits[known] = new RadionuclideFitOverride { Alpha = a, Beta = b, Gamma = g, Source = fit.Source };
            else
                entryProblems.Add($"Fits.{material} needs Alpha, Beta and Gamma (Alpha and Gamma not zero).");
        }

        // Any bad field skips the whole entry, so a nuclide never mixes the file's values with built-in ones it meant to replace.
        if (entryProblems.Count > 0)
        {
            problems.AddRange(entryProblems.Select(p => $"{where}: {p}"));
            problems.Add($"{where} was skipped; {(builtIn ? "the built-in values are used" : "the nuclide is not added")}.");
            return null;
        }

        var entry = new RadionuclideOverride
        {
            Name = key, HalfLifeHours = json.HalfLifeHours, ExposureRateConstant = json.ExposureRateConstant,
            DoseRateConstant = json.DoseRateConstant, Lead = lead, Fits = fits, Note = json.Note
        };
        if (builtIn && entry is { HalfLifeHours: null, ExposureRateConstant: null, DoseRateConstant: null, Lead: null, Note: null, Fits.Count: 0 })
        {
            problems.Add($"{where} changes nothing.");
            return null;
        }

        return entry;
    }

    /// <summary>
    /// The nuclides whose values differ between <paramref name="before"/> (the reader before A14-22) and
    /// <paramref name="after"/> (the tolerant reader), with the fields that differ.
    /// </summary>
    internal static IReadOnlyList<RadionuclideDataChange> Compare(IReadOnlyList<Radionuclide> builtIn, IReadOnlyList<Radionuclide> before,
        IReadOnlyList<Radionuclide> after)
    {
        var table = builtIn.ToDictionary(n => n.Name, StringComparer.OrdinalIgnoreCase);
        var old = before.ToDictionary(n => n.Name, StringComparer.OrdinalIgnoreCase);
        var changes = new List<RadionuclideDataChange>();
        foreach (var n in after)
        {
            if (!old.Remove(n.Name, out var o))
            {
                changes.Add(new RadionuclideDataChange(n.Name, ["new nuclide"]));
                continue;
            }

            // A differing value is applied from the file unless it is the built-in one again (the old reader's value was rejected).
            table.TryGetValue(n.Name, out var b);
            var fields = new List<string>();
            var dropped = new List<string>();
            void Field(string name, bool differs, bool isBuiltIn)
            {
                if (differs) (isBuiltIn ? dropped : fields).Add(name);
            }

            Field(nameof(RadionuclideOverride.HalfLifeHours), o.HalfLifeHours != n.HalfLifeHours, b is not null && b.HalfLifeHours == n.HalfLifeHours);
            Field(nameof(RadionuclideOverride.ExposureRateConstant), o.ExposureRateConstant != n.ExposureRateConstant,
                b is not null && b.ExposureRateConstant == n.ExposureRateConstant);
            Field(nameof(RadionuclideOverride.DoseRateConstant), o.TabulatedDoseRateConstant != n.TabulatedDoseRateConstant,
                b is not null && b.TabulatedDoseRateConstant == n.TabulatedDoseRateConstant);
            Field(nameof(RadionuclideOverride.Lead), !Nullable.Equals(o.Lead, n.Lead), b is not null && Nullable.Equals(b.Lead, n.Lead));
            foreach (var material in o.Fits.Keys.Union(n.Fits.Keys, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
            {
                o.Fits.TryGetValue(material, out var of);
                n.Fits.TryGetValue(material, out var nf);
                Field($"Fits.{material}", of != nf, nf is not { UserEntered: true });
            }

            if (fields.Count > 0 || dropped.Count > 0) changes.Add(new RadionuclideDataChange(n.Name, fields) { NoLongerApplied = dropped });
        }

        changes.AddRange(old.Values.Select(n => new RadionuclideDataChange(n.Name, []) { NoLongerApplied = ["the added nuclide"] }));
        return changes;
    }

    private static bool Is(string member, string name) => string.Equals(member, name, StringComparison.OrdinalIgnoreCase);

    private static string? NameOf(JsonElement entry)
    {
        foreach (var p in entry.EnumerateObject())
            if (Is(p.Name, "Name") && p.Value.ValueKind == JsonValueKind.String) return p.Value.GetString();
        return null;
    }

    private static void Positive(string name, double? value, List<string> problems)
    {
        if (value is { } v && !(v > 0 && double.IsFinite(v))) problems.Add($"{name} must be a positive number.");
    }

    private static void Unknown(string where, Dictionary<string, JsonElement>? extra, List<string> problems)
    {
        foreach (var name in extra?.Keys ?? Enumerable.Empty<string>())
            problems.Add($"{where}: unknown member '{name}' was ignored.");
    }

    // What the tolerant reader reads an entry into: every value optional, unknown members collected to be reported.
    private sealed class NuclideEntryJson
    {
        public string? Name { get; set; }
        public double? HalfLifeHours { get; set; }
        public double? ExposureRateConstant { get; set; }
        public double? DoseRateConstant { get; set; }
        public LeadJson? Lead { get; set; }
        public Dictionary<string, FitJson?>? Fits { get; set; }
        public string? Note { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    private sealed class LeadJson
    {
        public double? Hvl { get; set; }
        public double? Qvl { get; set; }
        public double? Tvl { get; set; }
        public double? Cvl { get; set; }
        public double? Mvl { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    }

    private sealed class FitJson
    {
        public double? Alpha { get; set; }
        public double? Beta { get; set; }
        public double? Gamma { get; set; }
        public string? Source { get; set; }
        [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    }
}
