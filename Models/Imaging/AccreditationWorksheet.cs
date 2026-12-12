using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Olympus_2.Models.Imaging;

/// <summary>How a worksheet field is judged: by the phantom analysis' own verdict, by the field's min and max, or only recorded.</summary>
public enum WorksheetDecision
{
    /// <summary>The verdict the QA tab showed when the series was accepted (criteria table or baseline rule).</summary>
    Verdict,
    /// <summary>The field's <see cref="WorksheetField.Min"/> and <see cref="WorksheetField.Max"/>.</summary>
    Range,
    /// <summary>No pass or fail: the value is only written on the sheet (kVp, echo time).</summary>
    Record,
}

/// <summary>The result of one worksheet field for one series.</summary>
public enum WorksheetVerdict
{
    Pass,
    Fail,
    /// <summary>The physicist must judge or confirm it (read by eye and not confirmed, or no limit judged it).</summary>
    Confirm,
    /// <summary>The analysis did not measure it.</summary>
    Missing,
    /// <summary>Written on the sheet with no pass or fail.</summary>
    Recorded,
}

/// <summary>The state of one module for one series (the pill on the QA tab and the summary page).</summary>
public enum WorksheetModuleState
{
    /// <summary>Every judged field passes.</summary>
    Ok,
    /// <summary>A field to confirm or missing.</summary>
    Confirm,
    /// <summary>A field fails.</summary>
    Fail,
    /// <summary>Only recorded values (no pass or fail).</summary>
    Info,
}

/// <summary>
/// One field of an accreditation worksheet (glossary: Accreditation worksheet): its id, label and unit, the analysis result it reads
/// (<see cref="Result"/>: a metric's test key such as "ct-number:bone", or "reading:" and a raw reading key such as "reading:header:kvp"),
/// the limit text printed on the sheet and how pass or fail is decided.
/// </summary>
public sealed record WorksheetField
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public string Unit { get; init; } = string.Empty;
    public required string Result { get; init; }
    public string Limit { get; init; } = string.Empty;
    public WorksheetDecision Decide { get; init; } = WorksheetDecision.Verdict;
    public double? Min { get; init; }
    public double? Max { get; init; }

    /// <summary>The prefix of a <see cref="Result"/> that names a raw reading (<c>PhantomAnalysisResult.Readings</c>).</summary>
    public const string ReadingPrefix = "reading:";

    /// <summary>The raw reading key when <see cref="Result"/> names one, else null.</summary>
    public string? ReadingKey => Result.StartsWith(ReadingPrefix, StringComparison.Ordinal) ? Result[ReadingPrefix.Length..] : null;
}

/// <summary>One module of a worksheet (one PDF page): its id and title, the phantom stations whose slices it shows, and its fields.</summary>
public sealed record WorksheetModule
{
    public required string Id { get; init; }
    public required string Title { get; init; }

    /// <summary>The short name on the QA tab's state pills ("Module 1", "Geometry"); the title when the JSON gives none.</summary>
    public string? Short { get; init; }

    [JsonIgnore]
    public string ShortName => string.IsNullOrWhiteSpace(Short) ? Title : Short;

    public IReadOnlyList<string> Stations { get; init; } = [];
    public required IReadOnlyList<WorksheetField> Fields { get; init; }
}

/// <summary>
/// The field list of an accreditation worksheet, embedded as JSON (<c>Accreditation/*.json</c>) so a field can be corrected without
/// code: which analyzer it reads, the label of a series column ("Protocol", "Series") and the modules in the ACR's order.
/// </summary>
public sealed record WorksheetDefinition
{
    public required string Key { get; init; }
    public required int Version { get; init; }
    public required string Name { get; init; }
    public required string Modality { get; init; }
    public required string Analyzer { get; init; }
    public required string Phantom { get; init; }
    public string SeriesLabel { get; init; } = "Series";
    public string Note { get; init; } = string.Empty;
    public required IReadOnlyList<WorksheetModule> Modules { get; init; }

    /// <summary>"acr-ct-worksheet version 1".</summary>
    [JsonIgnore]
    public string VersionText => string.Create(CultureInfo.InvariantCulture, $"{Key} version {Version}");

    /// <summary>The caption every page and file carries: the field list version and the reminder to check it against the ACR form.</summary>
    [JsonIgnore]
    public string FieldListCaption => $"Field list {VersionText}: check it against the current ACR form before you submit.";
}

/// <summary>One accepted result: the metric's test key, label and unit, the value (the confirmed one for a line read by eye), the verdict the QA tab showed (null: no limit judged it), its limit text and detail.</summary>
public sealed record AcceptedResult(string Test, string Label, string Unit, double? Value, WorksheetVerdict? Verdict, string LimitText, string Detail);

/// <summary>A station's slice as accepted: the station id, a caption and the PNG (with the analysis ROIs drawn).</summary>
public sealed record AcceptedImage(string Station, string Caption, byte[] Png);

/// <summary>
/// One series accepted for the worksheet ("Accept for worksheet" on the QA tab): a snapshot of its analysis as shown then — the values,
/// verdicts, raw readings and the station slices. <see cref="Label"/> names its column ("Adult Head", "ACR T1"); accepting a series with
/// the same label again replaces it. Held in the viewer's session, never stored.
/// </summary>
public sealed record AcceptedSeries(string Label, string AnalyzerId, string Description, string CriteriaText, DateTime AcceptedAt,
    IReadOnlyList<AcceptedResult> Results, IReadOnlyDictionary<string, double> Readings, IReadOnlyList<AcceptedImage> Images)
{
    /// <summary>The accepted result of a metric's test key, or null.</summary>
    public AcceptedResult? ResultOf(string test) => Results.FirstOrDefault(r => r.Test == test);
}

/// <summary>One row of a worksheet: a field's value for one series, its limit and verdict, and a note (why it is missing or to confirm).</summary>
public sealed record WorksheetRow(string Series, string ModuleId, string Module, string FieldId, string Field, double? Value, string ValueText,
    string Unit, string Limit, WorksheetVerdict Verdict, string Note)
{
    /// <summary>"Pass", "Fail", "Confirm", "Missing", "Recorded".</summary>
    public string VerdictText => AccreditationWorksheet.VerdictText(Verdict);
}

/// <summary>A module's state for one series.</summary>
public sealed record WorksheetModuleStatus(string Series, string ModuleId, string Module, WorksheetModuleState State);

/// <summary>
/// Builds an accreditation worksheet (glossary: Accreditation worksheet; DCM.20) from a field list and the accepted series: one row per
/// module, series and field, in the definition's module order. Pure: no UI, database or file.
/// </summary>
public static class AccreditationWorksheet
{
    public const string ResourcePrefix = "Accreditation.";
    public const string CtResource = "acr-ct-worksheet.json", MrResource = "acr-mr-worksheet.json";
    public const string Dash = "—";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly Lazy<IReadOnlyList<WorksheetDefinition>> Loaded = new(() =>
        new[] { CtResource, MrResource }.Select(Load).ToList());

    /// <summary>The embedded worksheet definitions (ACR CT, ACR MRI).</summary>
    public static IReadOnlyList<WorksheetDefinition> All => Loaded.Value;

    /// <summary>The worksheet that reads <paramref name="analyzerId"/>'s results, or null (no worksheet for that phantom).</summary>
    public static WorksheetDefinition? ForAnalyzer(string? analyzerId) => All.FirstOrDefault(d => d.Analyzer == analyzerId);

    /// <summary>Reads an embedded definition.</summary>
    public static WorksheetDefinition Load(string resource)
    {
        using var stream = typeof(AccreditationWorksheet).Assembly.GetManifestResourceStream(ResourcePrefix + resource)
                           ?? throw new InvalidOperationException($"Embedded worksheet {resource} is missing.");
        using var reader = new StreamReader(stream);
        return Read(reader.ReadToEnd());
    }

    /// <summary>Reads a definition from its JSON.</summary>
    /// <exception cref="InvalidDataException">The JSON is not a worksheet definition.</exception>
    public static WorksheetDefinition Read(string json)
    {
        try
        {
            var definition = JsonSerializer.Deserialize<WorksheetDefinition>(json, JsonOptions) ?? throw new InvalidDataException("The worksheet is empty.");
            var duplicate = definition.Modules.SelectMany(m => m.Fields).GroupBy(f => f.Id).FirstOrDefault(g => g.Count() > 1);
            if (duplicate is not null) throw new InvalidDataException($"The worksheet has two fields with the id '{duplicate.Key}'.");
            return definition;
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("The worksheet can't be read: " + e.Message, e);
        }
    }

    /// <summary>Every row: per module (the definition's order), per series (accepted order), per field.</summary>
    public static IReadOnlyList<WorksheetRow> Build(WorksheetDefinition definition, IReadOnlyList<AcceptedSeries> series)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(series);
        return definition.Modules.SelectMany(m => series.SelectMany(s => m.Fields.Select(f => Row(m, f, s)))).ToList();
    }

    /// <summary>The row of <paramref name="field"/> for <paramref name="series"/>.</summary>
    public static WorksheetRow Row(WorksheetModule module, WorksheetField field, AcceptedSeries series)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(series);
        WorksheetRow Make(double? value, string valueText, string limit, WorksheetVerdict verdict, string note) =>
            new(series.Label, module.Id, module.Title, field.Id, field.Label, value, valueText, field.Unit, limit, verdict, note);
        string limitText = field.Decide == WorksheetDecision.Range && field.Limit.Length == 0 ? RangeText(field.Min, field.Max, field.Unit) : field.Limit;

        if (field.ReadingKey is { } key)
        {
            if (!series.Readings.TryGetValue(key, out double reading) || !double.IsFinite(reading))
                return Make(null, Dash, limitText, WorksheetVerdict.Missing, "Not in the series' header or readings");
            return Make(reading, Number(reading, field.Unit), limitText, Decide(field, reading, null), string.Empty);
        }
        if (series.ResultOf(field.Result) is not { } result)
            return Make(null, Dash, limitText, WorksheetVerdict.Missing, "Not measured by the analysis");
        if (result.Value is not { } value)
            return result.Verdict == WorksheetVerdict.Confirm
                ? Make(null, "To confirm", limitText, WorksheetVerdict.Confirm, "Read it by eye and confirm it on the QA tab, then accept the series again")
                : Make(null, Dash, limitText, WorksheetVerdict.Missing, result.Detail);
        if (field.Decide == WorksheetDecision.Verdict && result.LimitText.Length > 0) limitText = result.LimitText;
        var verdict = Decide(field, value, result.Verdict);
        string note = verdict == WorksheetVerdict.Confirm && field.Decide == WorksheetDecision.Verdict ? "No limit judged it: judge it against the ACR form" : string.Empty;
        return Make(value, Number(value, field.Unit), limitText, verdict, note);
    }

    private static WorksheetVerdict Decide(WorksheetField field, double value, WorksheetVerdict? analysis) => field.Decide switch
    {
        WorksheetDecision.Record => WorksheetVerdict.Recorded,
        WorksheetDecision.Range => (field.Min is { } min && value < min) || (field.Max is { } max && value > max) ? WorksheetVerdict.Fail : WorksheetVerdict.Pass,
        _ => analysis switch
        {
            WorksheetVerdict.Pass => WorksheetVerdict.Pass,
            WorksheetVerdict.Fail => WorksheetVerdict.Fail,
            WorksheetVerdict.Missing => WorksheetVerdict.Missing,
            _ => WorksheetVerdict.Confirm,
        },
    };

    /// <summary>The state of each module for each series (module order, then series order).</summary>
    public static IReadOnlyList<WorksheetModuleStatus> Statuses(WorksheetDefinition definition, IReadOnlyList<AcceptedSeries> series)
    {
        var rows = Build(definition, series);
        return definition.Modules.SelectMany(m => series.Select(s =>
            new WorksheetModuleStatus(s.Label, m.Id, m.Title, State(rows.Where(r => r.ModuleId == m.Id && r.Series == s.Label).ToList())))).ToList();
    }

    /// <summary>Fail when a row fails; Confirm when one is to confirm or missing; Info when every row is only recorded; else Ok.</summary>
    public static WorksheetModuleState State(IReadOnlyCollection<WorksheetRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Any(r => r.Verdict == WorksheetVerdict.Fail)) return WorksheetModuleState.Fail;
        if (rows.Any(r => r.Verdict is WorksheetVerdict.Confirm or WorksheetVerdict.Missing)) return WorksheetModuleState.Confirm;
        return rows.All(r => r.Verdict == WorksheetVerdict.Recorded) ? WorksheetModuleState.Info : WorksheetModuleState.Ok;
    }

    public static string VerdictText(WorksheetVerdict verdict) => verdict switch
    {
        WorksheetVerdict.Pass => "Pass",
        WorksheetVerdict.Fail => "Fail",
        WorksheetVerdict.Confirm => "Confirm",
        WorksheetVerdict.Missing => "Missing",
        _ => "Recorded",
    };

    public static string StateText(WorksheetModuleState state) => state switch
    {
        WorksheetModuleState.Ok => "Ok",
        WorksheetModuleState.Fail => "Fail",
        WorksheetModuleState.Confirm => "Confirm",
        _ => "Info",
    };

    /// <summary>A value with its unit: HU to one decimal, other values to two at most.</summary>
    public static string Number(double value, string unit) =>
        value.ToString(unit == "HU" ? "0.0" : "0.0##", CultureInfo.CurrentCulture).Replace("-", "−", StringComparison.Ordinal)
        + (unit.Length > 0 ? " " + unit : string.Empty);

    private static string RangeText(double? min, double? max, string unit)
    {
        string N(double v) => v.ToString("0.###", CultureInfo.CurrentCulture).Replace("-", "−", StringComparison.Ordinal);
        string u = unit.Length > 0 ? " " + unit : string.Empty;
        return (min, max) switch
        {
            ({ } lo, { } hi) => $"{N(lo)} to {N(hi)}{u}",
            ({ } lo, null) => $"≥ {N(lo)}{u}",
            (null, { } hi) => $"≤ {N(hi)}{u}",
            _ => string.Empty,
        };
    }
}
