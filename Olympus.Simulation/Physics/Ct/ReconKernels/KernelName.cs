using System.Globalization;

namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>Type of a Siemens reconstruction kernel, the first letter of its name (B, H, Q, U, S, T).</summary>
public enum SiemensKernelType
{
    /// <summary>B: body.</summary>
    Body,
    /// <summary>H: head.</summary>
    Head,
    /// <summary>Q: quantitative (no over- or undershoot; dual energy, calcium scoring).</summary>
    Quantitative,
    /// <summary>U: ultra-high resolution (needs the UHR comb; not modelled).</summary>
    UltraHighResolution,
    /// <summary>S: special (Sa: kV-independent HU, Sd: electron density; not modelled).</summary>
    Special,
    /// <summary>T: topogram (not used for slices).</summary>
    Topogram,
}

/// <summary>
/// A Siemens reconstruction kernel name in the current scheme (Somaris VB10 and later, e.g. "Br40f"): type letter, sub-type letter, the
/// two-digit resolution index (see <see cref="ResolutionIndex"/>) and an optional scan-mode letter, which describes the acquisition, not the
/// kernel. Olympus offers these as "Siemens-style" kernels (plan decision P14): approximations, never Siemens' filters.
/// <see cref="Parse(string?, SiemensStyleTable?)"/> also reads older names (e.g. "B30f") and maps them to a current one.
/// </summary>
public sealed record KernelName
{
    /// <summary>Largest resolution index (two digits).</summary>
    public const int MaxIndex = 99;

    /// <summary>Sub-type letter of the regular kernels (Br, Hr, Qr).</summary>
    public const char RegularSubType = 'r';

    /// <summary>Sub-type letter of the vascular kernels (Bv, Hv), whose target ρ50 is raised by the vascular factor.</summary>
    public const char VascularSubType = 'v';

    /// <summary>Shown beside the decode line (tooltip, Details): why the target sits below Siemens' table.</summary>
    public const string MeasuredScannersNote = "Measured scanners read below Siemens' table.";

    /// <summary>Shown beside the decode line (tooltip, Details): what its "(table …)" value is.</summary>
    public const string TableNote =
        "In the decode line, \u201ctable\u201d is the 50 % MTF Siemens' table gives for the index (nominal); the first value is the target the kernel is fitted to.";

    /// <summary>Shown beside the decode line (tooltip, Details): the scan-mode letter (Siemens VA40 kernel descriptions).</summary>
    public const string ScanModeNote =
        "The last letter is the scan mode, part of the acquisition, not the kernel (VA40: f = no flying focal spot, s and h = with it, u = UHR comb). The simulated unit has none.";

    private static readonly Dictionary<SiemensKernelType, (char Letter, string Word)[]> SubTypes = new()
    {
        [SiemensKernelType.Body] = [('r', "regular"), ('f', "fine noise"), ('v', "vascular"), ('l', "lung")],
        [SiemensKernelType.Head] = [('r', "regular"), ('f', "fine noise"), ('v', "vascular"), ('c', "crisp"), ('p', "pediatric")],
        [SiemensKernelType.Quantitative] = [('r', "regular")],
        [SiemensKernelType.UltraHighResolution] = [('b', "body"), ('h', "head"), ('l', "lung"), ('q', "quantitative"), ('r', "regular")],
        [SiemensKernelType.Special] = [('a', "kV-independent HU"), ('d', "electron density")],
        [SiemensKernelType.Topogram] = [('r', "regular")],
    };

    /// <summary>Creates a name; throws <see cref="ArgumentOutOfRangeException"/> for a sub-type the type lacks, an index outside 0–99 or a bad scan mode.</summary>
    public KernelName(SiemensKernelType type, char subType, int index, char? scanMode = null)
    {
        if (!SubTypes.TryGetValue(type, out var subTypes)) throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown kernel type.");
        if (!subTypes.Any(s => s.Letter == subType))
            throw new ArgumentOutOfRangeException(nameof(subType), subType, $"Type {LetterOf(type)} has sub-types {SubTypeList(type)}.");
        if (index is < 0 or > MaxIndex) throw new ArgumentOutOfRangeException(nameof(index), index, "The resolution index has two digits (0–99).");
        if (scanMode is { } m && m is not (>= 'a' and <= 'z')) throw new ArgumentOutOfRangeException(nameof(scanMode), m, "The scan mode is a lower-case letter.");
        Type = type;
        SubType = subType;
        Index = index;
        ScanMode = scanMode;
    }

    /// <summary>The type (first letter).</summary>
    public SiemensKernelType Type { get; }

    /// <summary>The sub-type letter (second letter, lower case).</summary>
    public char SubType { get; }

    /// <summary>The resolution index (the two digits).</summary>
    public int Index { get; }

    /// <summary>The scan-mode letter, when the name has one.</summary>
    public char? ScanMode { get; }

    /// <summary>The type letter (B, H, Q, U, S, T).</summary>
    public char TypeLetter => LetterOf(Type);

    /// <summary>Type and sub-type letters, e.g. "Br".</summary>
    public string Family => string.Concat(TypeLetter, SubType);

    /// <summary>The name without the scan mode, e.g. "Br40".</summary>
    public string ShortName => Family + Index.ToString("00", CultureInfo.InvariantCulture);

    /// <summary>The full name, e.g. "Br40f".</summary>
    public string Text => ShortName + (ScanMode is { } m ? m.ToString() : "");

    /// <summary>The type in words, e.g. "body".</summary>
    public string TypeWord => TypeWordOf(Type);

    /// <summary>The sub-type in words, e.g. "fine noise".</summary>
    public string SubTypeWord => SubTypes[Type].First(s => s.Letter == SubType).Word;

    /// <inheritdoc />
    public override string ToString() => Text;

    /// <summary>The same kernel with scan mode <paramref name="scanMode"/>.</summary>
    public KernelName WithScanMode(char? scanMode) => new(Type, SubType, Index, scanMode);

    /// <summary>
    /// Reads a typed or stored name (current scheme like "Br40f", older like "B30f" or "I30f"; case-insensitive, a trailing "-style" is
    /// ignored) into its parts, the decode line and any warning or reason it is not offered; never throws. Errors name the 1-based
    /// position where the name stops making sense.
    /// </summary>
    public static ParsedKernelName Parse(string? text, SiemensStyleTable? table = null) => KernelNameParser.Parse(text, table ?? SiemensStyleTable.BuiltIn);

    /// <summary>The current-scheme kernel <paramref name="text"/> names or maps to; throws <see cref="FormatException"/> with the parser's message.</summary>
    public static KernelName Of(string text, SiemensStyleTable? table = null)
    {
        ParsedKernelName p = Parse(text, table);
        return p.Kernel ?? throw new FormatException(p.Error is { } e ? $"'{text}', position {e.Position}: {e.Message}" : p.NotOfferedReason);
    }

    /// <summary>The meaning of scan-mode letter <paramref name="mode"/> (Siemens VA40 kernel descriptions), or null when it has none there.</summary>
    public static string? ScanModeMeaning(char mode) => mode switch
    {
        'f' => "fast: no flying focal spot",
        's' => "standard: flying focal spot",
        'h' => "high resolution: flying focal spot",
        'u' => "ultra-high resolution: flying focal spot and UHR comb",
        _ => null,
    };

    /// <summary>The letter of <paramref name="type"/>.</summary>
    public static char LetterOf(SiemensKernelType type) => type switch
    {
        SiemensKernelType.Body => 'B',
        SiemensKernelType.Head => 'H',
        SiemensKernelType.Quantitative => 'Q',
        SiemensKernelType.UltraHighResolution => 'U',
        SiemensKernelType.Special => 'S',
        SiemensKernelType.Topogram => 'T',
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown kernel type."),
    };

    /// <summary>The type whose letter is <paramref name="letter"/> (upper case), or null.</summary>
    public static SiemensKernelType? TypeOf(char letter) => letter switch
    {
        'B' => SiemensKernelType.Body,
        'H' => SiemensKernelType.Head,
        'Q' => SiemensKernelType.Quantitative,
        'U' => SiemensKernelType.UltraHighResolution,
        'S' => SiemensKernelType.Special,
        'T' => SiemensKernelType.Topogram,
        _ => null,
    };

    /// <summary>True when <paramref name="type"/> has sub-type <paramref name="subType"/>.</summary>
    public static bool HasSubType(SiemensKernelType type, char subType) => SubTypes[type].Any(s => s.Letter == subType);

    /// <summary>The sub-type letters of <paramref name="type"/>, e.g. "r, f, v, l".</summary>
    public static string SubTypeList(SiemensKernelType type) => string.Join(", ", SubTypes[type].Select(s => s.Letter));

    private static string TypeWordOf(SiemensKernelType type) => type switch
    {
        SiemensKernelType.Body => "body",
        SiemensKernelType.Head => "head",
        SiemensKernelType.Quantitative => "quantitative",
        SiemensKernelType.UltraHighResolution => "ultra-high resolution",
        SiemensKernelType.Special => "special",
        _ => "topogram",
    };
}

/// <summary>An older-scheme Siemens kernel name (before VB10, e.g. "B30f", "H40s", "I30f"): region or algorithm letter, two digits, scan mode.</summary>
/// <param name="Letter">B body, C child head, D dual energy, H head, U ultra-high resolution, S special, T topogram; iterative algorithms
/// I (body), J (head), Q (dual energy), V (ultra-high resolution).</param>
/// <param name="Digits">The two digits: sharpness (first) and version (second; e.g. B31 is B30's finer-noise version).</param>
/// <param name="ScanMode">f, s, h or u, when present.</param>
public sealed record OlderKernelName(char Letter, int Digits, char? ScanMode)
{
    /// <summary>The name, e.g. "B30f".</summary>
    public string Text => Letter + Digits.ToString("00", CultureInfo.InvariantCulture) + (ScanMode is { } m ? m.ToString() : "");

    /// <summary>True for the iterative-algorithm letters I, J, Q and V.</summary>
    public bool IsIterative => Letter is 'I' or 'J' or 'Q' or 'V';

    /// <summary>The FBP kernel letter the name corresponds to in use (I ↔ B, J ↔ H, Q ↔ D, V ↔ U; others themselves).</summary>
    public char FbpTwinLetter => Letter switch { 'I' => 'B', 'J' => 'H', 'Q' => 'D', 'V' => 'U', _ => Letter };

    /// <summary>The key of the older-name mapping: the FBP twin letter and the two digits, e.g. "B30" for "I30f".</summary>
    public string MappingKey => FbpTwinLetter + Digits.ToString("00", CultureInfo.InvariantCulture);

    /// <summary>The region in words, e.g. "body" (of the FBP twin for an iterative letter).</summary>
    public string RegionWord => FbpTwinLetter switch
    {
        'B' => "body",
        'C' => "child head",
        'D' => "dual energy",
        'H' => "head",
        'U' => "ultra-high resolution",
        'S' => "special",
        _ => "topogram",
    };
}

/// <summary>Where and why a kernel name could not be read: 1-based character position and a message for the user.</summary>
public sealed record KernelNameError(int Position, string Message);

/// <summary>
/// The result of <see cref="KernelName.Parse(string?, SiemensStyleTable?)"/>. <see cref="Kernel"/> is the current-scheme kernel the text
/// names or maps to (null on an error or an older name without a mapping); <see cref="Older"/> is set for older names.
/// <see cref="DecodeLines"/> is the decode line shown under the name box: two lines for a valid name ("Br40f · body, regular, index 40" /
/// "50 % MTF 3.6 lp/cm (table 4.0)", short enough for two lines at the inspector's width; the tooltip says what "table" and the
/// scan-mode letter mean), the error message otherwise. <see cref="Warning"/> names a Siemens range the
/// index lies outside (allowed); <see cref="NotOfferedReason"/> says why a recognised kernel cannot be used.
/// </summary>
public sealed record ParsedKernelName(string Text, KernelName? Kernel, OlderKernelName? Older, KernelNameError? Error, string? Warning,
    string? NotOfferedReason, IReadOnlyList<string> DecodeLines)
{
    /// <summary>True when the text is a well-formed name.</summary>
    public bool IsValid => Error is null;

    /// <summary>True when the name gives a kernel Olympus can reconstruct with.</summary>
    public bool IsOffered => Error is null && Kernel is not null && NotOfferedReason is null;
}

/// <summary>The parser behind <see cref="KernelName.Parse(string?, SiemensStyleTable?)"/>.</summary>
internal static class KernelNameParser
{
    private const string StyleSuffix = "-style";
    private const string OlderLetters = "BCDHUSTIJQV";
    private const string OlderScanModes = "fshu";
    private const string Example = "Br40f";

    public static ParsedKernelName Parse(string? text, SiemensStyleTable table)
    {
        string s = (text ?? "").Trim();
        if (s.EndsWith(StyleSuffix, StringComparison.OrdinalIgnoreCase)) s = s[..^StyleSuffix.Length];
        if (s.Length == 0) return Fail(s, 1, $"Type a kernel name, e.g. {Example}.");
        char first = char.ToUpperInvariant(s[0]);
        if (KernelName.TypeOf(first) is null && !OlderLetters.Contains(first))
            return Fail(s, 1, $"'{s[0]}' is not a kernel type: B (body), H (head), Q (quantitative), U, S or T; older names also use C, D, I, J and V.");
        if (s.Length == 1) return Fail(s, 2, "Expected a sub-type letter (e.g. r in Br40) or, in an older name, two digits (e.g. B30).");
        if (char.IsAsciiLetter(s[1])) return ParseCurrent(s, first, table);
        if (char.IsAsciiDigit(s[1])) return ParseOlder(s, first, table);
        return Fail(s, 2, "Expected a sub-type letter (e.g. r in Br40) or, in an older name, a digit (e.g. B30).");
    }

    private static ParsedKernelName ParseCurrent(string s, char first, SiemensStyleTable table)
    {
        if (KernelName.TypeOf(first) is not { } type)
            return Fail(s, 2, $"'{first}' starts only older names, which have two digits next (e.g. {first}30s).");
        char sub = char.ToLowerInvariant(s[1]);
        if (!KernelName.HasSubType(type, sub))
            return Fail(s, 2, $"'{s[1]}' is not a sub-type of {first}: use {KernelName.SubTypeList(type)}.");
        for (int p = 2; p < 4; p++)
            if (p >= s.Length || !char.IsAsciiDigit(s[p]))
                return Fail(s, p + 1, "Expected the two-digit resolution index (e.g. 40 in Br40).");
        int index = (s[2] - '0') * 10 + (s[3] - '0');
        char? mode = null;
        if (s.Length > 4)
        {
            if (!char.IsAsciiLetter(s[4])) return Fail(s, 5, "Expected a scan-mode letter (e.g. f in Br40f) or the end of the name.");
            mode = char.ToLowerInvariant(s[4]);
        }
        if (s.Length > 5) return Fail(s, 6, $"Unexpected '{s[5..]}' after the scan mode.");
        var kernel = new KernelName(type, sub, index, mode);
        string? reason = NotOfferedReason(kernel, table);
        string line1 = $"{kernel.Text} · {kernel.TypeWord}, {kernel.SubTypeWord}, index {kernel.Index}";
        return new ParsedKernelName(kernel.Text, kernel, null, null, RangeWarning(kernel, table), reason, [line1, reason ?? ResolutionLine(kernel, table)]);
    }

    private static ParsedKernelName ParseOlder(string s, char first, SiemensStyleTable table)
    {
        if (!OlderLetters.Contains(first)) return Fail(s, 1, $"'{s[0]}' does not start an older kernel name (B, C, D, H, U, S, T, I, J, Q, V).");
        if (s.Length < 3 || !char.IsAsciiDigit(s[2])) return Fail(s, 3, $"Expected the second digit of the older name (e.g. {first}30).");
        int digits = (s[1] - '0') * 10 + (s[2] - '0');
        char? mode = null;
        if (s.Length > 3)
        {
            char m = char.ToLowerInvariant(s[3]);
            if (!OlderScanModes.Contains(m)) return Fail(s, 4, "Expected the scan mode of the older name (f, s, h or u) or the end of the name.");
            mode = m;
        }
        if (s.Length > 4) return Fail(s, 5, $"Unexpected '{s[4..]}' after the scan mode.");
        var older = new OlderKernelName(first, digits, mode);
        string what = older.IsIterative ? $"older Siemens iterative name, {older.RegionWord}" : "older Siemens name";
        if (table.CurrentNameFor(older.MappingKey) is not { } current)
        {
            string reason = $"No Siemens-style match for {older.MappingKey} yet; type a current name such as {Example}.";
            return new ParsedKernelName(older.Text, null, older, null, null, reason, [$"{older.Text} ({what})", reason]);
        }
        KernelName kernel = Parse(current, table).Kernel!.WithScanMode(mode);
        string line1 = $"{older.Text} ({what}) ≈ {kernel.ShortName}, approximate";
        return new ParsedKernelName(older.Text, kernel, older, null, RangeWarning(kernel, table), null, [line1, ResolutionLine(kernel, table)]);
    }

    /// <summary>
    /// "50 % MTF 3.6 lp/cm (table 4.0)": target and nominal (Siemens table) ρ50, one decimal. The scan-mode letter's meaning is in the tooltip
    /// and Details only (<see cref="KernelName.ScanModeNote"/>): with it the line wrapped at the inspector's width (lead's decision).
    /// </summary>
    private static string ResolutionLine(KernelName kernel, SiemensStyleTable table)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"50 % MTF {ResolutionIndex.TargetRho50LpPerCm(kernel, table):0.0} lp/cm (table {ResolutionIndex.NominalRho50LpPerCm(kernel.Index, table):0.0})");
    }

    private static string? RangeWarning(KernelName kernel, SiemensStyleTable table)
    {
        if (table.Family(kernel.Family) is not { } f || (kernel.Index >= f.MinIndex && kernel.Index <= f.MaxIndex)) return null;
        string range = f.MinIndex == f.MaxIndex ? $"index {f.MinIndex} only" : $"range {f.MinIndex}–{f.MaxIndex}";
        return $"{kernel.ShortName} is outside Siemens' {f.Family} {range}.";
    }

    private static string? NotOfferedReason(KernelName kernel, SiemensStyleTable table) => kernel.Type switch
    {
        SiemensKernelType.Topogram => "A topogram kernel, not used for slices.",
        SiemensKernelType.UltraHighResolution => "Ultra-high-resolution kernels are not modelled: the simulated units have no UHR comb.",
        SiemensKernelType.Special => "Special kernels (Sa, Sd) are not modelled yet.",
        _ when table.Family(kernel.Family)?.Shape is null =>
            $"{kernel.Family} is not modelled yet; nearest is {new KernelName(kernel.Type, KernelName.RegularSubType, kernel.Index).ShortName}.",
        _ => null,
    };

    private static ParsedKernelName Fail(string text, int position, string message) =>
        new(text, null, null, new KernelNameError(position, message), null, null, [message]);
}
