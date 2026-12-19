using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing.Faults;

/// <summary>One condition of a fault rule: the named test kind is in the given state (ok, pass, marginal, fail, low, high or off).</summary>
public sealed record FaultCondition(string Test, string State);

/// <summary>
/// How a test kind is recognised in a session: by suite test id, or by text in the test's name (case-insensitive). <see cref="TwoSided"/>
/// marks a kind whose rules read "ok" as unchanged, so a pass counts as ok only when the test has both a lower and an upper limit.
/// </summary>
public sealed record FaultKind(IReadOnlyList<string>? Ids, IReadOnlyList<string>? Names, bool TwoSided = false);

/// <summary>
/// One fault rule (glossary "Fault rule"): <see cref="Requires"/> must all hold; <see cref="Supports"/> raise the rank when they hold;
/// <see cref="Against"/> lower it when they hold. <see cref="Predicts"/> says what each next measurement (a key of the file's checks)
/// would show if this fault were the cause, so the finder can pick the measurement that tells the candidates apart.
/// </summary>
public sealed record FaultRule
{
    public string Id { get; init; } = string.Empty;
    public IReadOnlyList<string>? Groups { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Fault { get; init; } = string.Empty;
    public string? Because { get; init; }
    public IReadOnlyList<FaultCondition>? Requires { get; init; }
    public IReadOnlyList<FaultCondition>? Supports { get; init; }
    public IReadOnlyList<FaultCondition>? Against { get; init; }
    public double Weight { get; init; } = 1.0;
    public IReadOnlyDictionary<string, string>? Predicts { get; init; }
    public bool Disabled { get; init; }
    /// <summary>True for a rule that comes from the practice's own file (it replaced or added to the shipped rules).</summary>
    [JsonIgnore] public bool FromPractice { get; init; }
}

/// <summary>The rules, test kinds and measurements of one fault-rule file.</summary>
public sealed record FaultRuleSet(
    IReadOnlyDictionary<string, FaultKind> Kinds,
    IReadOnlyDictionary<string, string> Checks,
    IReadOnlyList<FaultRule> Rules);

/// <summary>
/// The fault rules (B4.09): the shipped file <c>FaultRules/fault-rules.json</c> (an embedded resource, physicist-curated, rules only: no
/// AI guesses) with the practice's own <c>fault-rules.json</c> in the data folder put on top. A practice rule with the same id replaces
/// the shipped one, a new id adds one, <c>"disabled": true</c> switches one off; the practice's kinds and checks add to or replace the
/// shipped ones by key. An unreadable practice file is ignored (the shipped rules stay) and the reason is in <see cref="PracticeProblem"/>.
/// </summary>
public static class FaultRuleLibrary
{
    public const string ResourceName = "FaultRules.fault-rules.json";
    public const string PracticeFileName = "fault-rules.json";
    public const string ShippedCopyName = "fault-rules-shipped.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private sealed record FileShape(Dictionary<string, FaultKind>? Kinds, Dictionary<string, string>? Checks, List<FaultRule>? Rules);

    private static readonly Lazy<FaultRuleSet> Shipped = new(() => Parse(ShippedJson()));

    /// <summary>The practice's file in the data folder (may not exist). Tests point this elsewhere.</summary>
    internal static Func<string> PracticePath { get; set; } = () => Path.Combine(GlobalConfig.appFolder, PracticeFileName);

    /// <summary>Why the practice's file was ignored, or null.</summary>
    public static string? PracticeProblem { get; private set; }

    /// <summary>The shipped file's text (the starting point for a practice file).</summary>
    public static string ShippedJson()
    {
        using var stream = typeof(FaultRuleLibrary).Assembly.GetManifestResourceStream(ResourceName) ?? throw new FileNotFoundException(ResourceName);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>The shipped rules alone.</summary>
    public static FaultRuleSet BuiltIn => Shipped.Value;

    /// <summary>The shipped rules with the practice's file put on top (read every time: the file is small and the finder runs on a click).</summary>
    public static FaultRuleSet Current()
    {
        PracticeProblem = null;
        string? path;
        try
        {
            path = PracticePath();
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            return BuiltIn;
        }

        if (!File.Exists(path)) return BuiltIn;
        try
        {
            return Merge(BuiltIn, Parse(File.ReadAllText(path), practice: true));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            PracticeProblem = "The practice's fault rules file could not be read (" + e.Message + "), so the shipped rules are used.";
            return BuiltIn;
        }
    }

    /// <summary>
    /// Reads one rule file; throws <see cref="JsonException"/> or <see cref="InvalidDataException"/> when it is not a rule file: empty, a
    /// kind or check that is null, or a condition without a test or a state (so a broken practice file falls back to the shipped rules).
    /// </summary>
    public static FaultRuleSet Parse(string json, bool practice = false)
    {
        var file = JsonSerializer.Deserialize<FileShape>(json, Json) ?? throw new InvalidDataException("The fault rules file is empty.");
        Validate(file);
        var rules = (file.Rules ?? [])
            .Where(r => !string.IsNullOrWhiteSpace(r.Id))
            .Select(r => practice ? r with { FromPractice = true } : r)
            .ToList();
        return new FaultRuleSet(
            new Dictionary<string, FaultKind>(file.Kinds ?? [], StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, string>(file.Checks ?? [], StringComparer.OrdinalIgnoreCase),
            rules);
    }

    private static void Validate(FileShape file)
    {
        foreach (var (key, kind) in file.Kinds ?? [])
            if (kind is null) throw new InvalidDataException($"The kind \"{key}\" is empty.");
        foreach (var (key, text) in file.Checks ?? [])
            if (text is null) throw new InvalidDataException($"The check \"{key}\" is empty.");
        foreach (var rule in file.Rules ?? [])
        {
            if (rule is null) throw new InvalidDataException("A rule is empty.");
            var conditions = (rule.Requires ?? []).Concat(rule.Supports ?? []).Concat(rule.Against ?? []);
            foreach (var c in conditions)
                if (c is null || string.IsNullOrWhiteSpace(c.Test) || string.IsNullOrWhiteSpace(c.State))
                    throw new InvalidDataException($"A condition of the rule \"{rule.Id}\" has no test or no state.");
            if (rule.Predicts is { } predicts && predicts.Values.Any(v => v is null))
                throw new InvalidDataException($"A prediction of the rule \"{rule.Id}\" is empty.");
        }
    }

    /// <summary>The practice's set on top of the shipped one (see the class summary).</summary>
    public static FaultRuleSet Merge(FaultRuleSet shipped, FaultRuleSet practice)
    {
        var kinds = new Dictionary<string, FaultKind>(shipped.Kinds, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, kind) in practice.Kinds) kinds[key] = kind;
        var checks = new Dictionary<string, string>(shipped.Checks, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, text) in practice.Checks) checks[key] = text;
        var rules = shipped.Rules.ToList();
        foreach (var rule in practice.Rules)
        {
            var at = rules.FindIndex(r => string.Equals(r.Id, rule.Id, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) rules[at] = rule;
            else rules.Add(rule);
        }
        return new FaultRuleSet(kinds, checks, rules.Where(r => !r.Disabled).ToList());
    }

    /// <summary>
    /// Makes the practice's file when it is missing (an empty rule list with the shipped text beside it as a reference) and returns its
    /// path, so a physicist can edit it. Never overwrites the practice's file.
    /// </summary>
    public static string EnsurePracticeFile()
    {
        var path = PracticePath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, ShippedCopyName), ShippedJson());
        if (!File.Exists(path))
            File.WriteAllText(path, "{\n  \"kinds\": {},\n  \"checks\": {},\n  \"rules\": []\n}\n");
        return path;
    }
}
