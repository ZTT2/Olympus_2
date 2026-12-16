using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Import;
using Olympus_2.Services;

namespace Olympus_2.Models.Compliance;

/// <summary>What a column of a badge vendor's report fills (Q45); <see cref="Ignore"/> fills nothing.</summary>
public enum BadgeField { Ignore, Name, BadgeNumber, Group, PeriodStart, PeriodEnd, Period, Deep, Shallow, Lens, Extremity }

public sealed record BadgeFieldInfo(BadgeField Field, string Label, params string[] Headers) : ICsvField
{
    IReadOnlyList<string> ICsvField.Headers => Headers;

    public bool IsIgnore => Field == BadgeField.Ignore;

    /// <summary>True for a column the import reads and keeps nothing from: the page names it in a warning.</summary>
    public bool IsNotImported => Field is BadgeField.Ignore or BadgeField.Extremity;

    public override string ToString() => Label;
}

/// <summary>The unit the doses of a file are written in. A vendor's file may be in mrem or rem; the app keeps mSv.</summary>
public sealed record BadgeDoseUnit(string Key, string Label, double ToMsv)
{
    public override string ToString() => Label;
}

/// <summary>One row of a badge report as Preview shows it. It holds a dose, so it never leaves the import dialog.</summary>
public sealed record BadgeImportRow(int RowNumber, BadgeResult? Result, IReadOnlyList<string> Problems, bool ReadAsZero)
{
    public bool IsSkipped => Problems.Count > 0 || Result is null;
}

public sealed record BadgeImportPlan(IReadOnlyList<BadgeImportRow> Rows)
{
    public IReadOnlyList<BadgeResult> Ready => Rows.Where(r => !r.IsSkipped).Select(r => r.Result!).ToList();

    public int Skipped => Rows.Count(r => r.IsSkipped);

    public int ReadAsZero => Rows.Count(r => !r.IsSkipped && r.ReadAsZero);

    /// <summary>The number of different wearers among the rows to import.</summary>
    public int People => Ready.Select(r => r.WearerName.Norm()).Distinct().Count();

    /// <summary>The highest dose of any kind among the rows to import, in mSv; null when none.</summary>
    public double? Highest { get { var doses = Ready.SelectMany(r => new[] { r.DeepMsv, r.ShallowMsv, r.LensMsv }).Where(d => d.HasValue).Select(d => d!.Value).ToList(); return doses.Count == 0 ? null : doses.Max(); } }

    /// <summary>The first start and the last end of the rows to import, or null when none.</summary>
    public (DateTime Start, DateTime End)? Period => Ready.Count == 0 ? null : (Ready.Min(r => r.PeriodStart), Ready.Max(r => r.PeriodEnd));

    /// <summary>
    /// "Is the unit right?" when the doses look wrong for the unit chosen: a lens or skin dose below the whole body dose of the same row (the usual order is the other way), or a dose over
    /// the annual limit. Null when nothing looks wrong. A check only: the person decides.
    /// </summary>
    public string? UnitDoubt(BadgeLevels limits)
    {
        var order = Ready.Count(r => r.DeepMsv is { } d && (r.LensMsv is { } l && l < d || r.ShallowMsv is { } s && s < d));
        var over = Ready.Count(r => r.DeepMsv > limits.WholeBodyAnnualMsv || r.LensMsv > limits.LensAnnualMsv || r.ShallowMsv > limits.SkinAnnualMsv);
        if (order == 0 && over == 0) return null;
        var parts = new List<string>();
        if (order > 0) parts.Add($"{order} row{(order == 1 ? " has" : "s have")} a lens or skin dose below the whole body dose");
        if (over > 0) parts.Add($"{over} row{(over == 1 ? " is" : "s are")} over an annual limit");
        return "Is the unit right? " + string.Join(" and ", parts) + ". Check the dose unit and the columns before you import.";
    }
}

/// <summary>
/// Import badge results (Q45) from any CSV or Excel file through a column mapper: no vendor format is known, so every column is chosen by the person (the headers a vendor
/// is likely to use are guessed). The period comes from two columns, from one column that holds "2026 Q3" or "2026-07-01 to 2026-09-30", or from the dialog when the file has none.
/// A dose written "M", "minimal", "ND" or "&lt;0.1" is read as zero and counted, so the person sees how many were. A row already stored (same site, period, name and badge)
/// is skipped, so a file can be imported again without doubling. Pure apart from reading the stored rows the caller passes in.
/// </summary>
public static class BadgeImport
{
    public const int MaxRows = 20000;

    public static readonly IReadOnlyList<BadgeFieldInfo> Fields = new BadgeFieldInfo[]
    {
        new(BadgeField.Ignore, "(don't import)"),
        new(BadgeField.Name, "Name", "name", "wearer", "wearername", "participant", "participantname", "employee", "employeename", "individual", "person", "user", "fullname"),
        new(BadgeField.BadgeNumber, "Badge number", "badge", "badgenumber", "badgeid", "badgeno", "dosimeter", "dosimeterid", "serial", "serialnumber", "id", "participantid", "wearerid"),
        new(BadgeField.Group, "Group", "group", "role", "job", "jobcategory", "department", "location", "occupation", "position"),
        new(BadgeField.PeriodStart, "Period start", "periodstart", "start", "startdate", "from", "wearstart", "beginning", "begin"),
        new(BadgeField.PeriodEnd, "Period end", "periodend", "end", "enddate", "to", "wearend", "through"),
        new(BadgeField.Period, "Period (one column)", "period", "wearperiod", "monitoringperiod", "quarter", "reportperiod"),
        new(BadgeField.Deep, "Whole body (deep, Hp(10))", "deep", "dde", "hp10", "wholebody", "deepdose", "deepdosequivalent", "deepdoseequivalent", "tede", "eff", "effective", "wb", "dosewholebody", "ddehp10"),
        new(BadgeField.Shallow, "Skin (shallow, Hp(0.07))", "shallow", "sde", "hp007", "skin", "shallowdose", "shallowdoseequivalent", "sdehp007", "hp0.07", "hp007skin"),
        new(BadgeField.Lens, "Lens of the eye", "lens", "lensdose", "eye", "lensofeye", "lensofeyedose", "ldehp3", "ldee", "lde3", "lde", "hp3", "lensdoseequivalent", "lensofeyedoseequivalent"),
        new(BadgeField.Extremity, "Extremity (ring or wrist, not imported)", "extremity", "extremitydose", "ring", "ringdose", "wrist", "sdeme", "sdeextremity", "sdeme", "hands"),
    };

    public static readonly IReadOnlyList<BadgeDoseUnit> Units =
    [
        new("mSv", "mSv", 1), new("mrem", "mrem", 0.01), new("rem", "rem", 10), new("uSv", "µSv", 0.001)
    ];

    public static BadgeFieldInfo Info(BadgeField field) => Fields.First(f => f.Field == field);

    public static List<BadgeField> GuessMapping(IReadOnlyList<string> headers) => CsvMapping.Guess(headers, Fields, Info(BadgeField.Ignore)).Select(f => f.Field).ToList();

    /// <summary>Why a mapping can't be previewed, or null. <paramref name="periodFromDialog"/> is true when the person gave the period in the dialog.</summary>
    public static string? MappingProblem(IReadOnlyList<BadgeField> mapping, bool periodFromDialog)
    {
        if (!mapping.Contains(BadgeField.Name)) return "Choose the column with the wearer's name.";
        if (!mapping.Any(f => f is BadgeField.Deep or BadgeField.Shallow or BadgeField.Lens)) return "Choose at least one dose column (whole body, skin or lens).";
        if (!periodFromDialog && !mapping.Contains(BadgeField.Period) && !(mapping.Contains(BadgeField.PeriodStart) && mapping.Contains(BadgeField.PeriodEnd)))
            return "The file has no period. Choose the period columns, or enter the period above the table.";
        return CsvMapping.ChosenTwiceProblem(mapping.Select(Info));
    }

    private static readonly string[] ZeroWords = ["m", "min", "minimal", "nd", "n/d", "bdl", "<mdl", "-", "--", "none", "nil", "0"];

    /// <summary>A dose in the file's unit, converted to mSv. Zero words and "&lt;x" are zero. Null for an empty cell; false for text that is no dose.</summary>
    public static bool TryDose(string? text, double toMsv, out double? msv, out bool zeroWord)
    {
        msv = null;
        zeroWord = false;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var t = text.Trim();
        if (ZeroWords.Contains(t, StringComparer.OrdinalIgnoreCase) || t.StartsWith('<'))
        {
            msv = 0;
            zeroWord = !t.Equals("0", StringComparison.Ordinal);
            return true;
        }

        if (!Olympus_2.Models.Dosimetry.DoseWorksheet.TryNumber(t, out var value) || double.IsNaN(value) || double.IsInfinity(value) || value < 0) return false;
        msv = Math.Round(value * toMsv, 6);
        return true;
    }

    /// <summary>
    /// Reads a period from a single cell: "2026 Q3", "Q3 2026", "Jul-Sep 2026", "2026-07-01 to 2026-09-30" or "2026-07-01 - 2026-09-30"; null when it is none of these.
    /// </summary>
    public static (DateTime Start, DateTime End)? ParsePeriod(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim();
        var quarter = System.Text.RegularExpressions.Regex.Match(t, @"^(?:(?<y>\d{4})\s*[-/ ]?\s*Q(?<q>[1-4])|Q(?<q>[1-4])\s*[-/ ]?\s*(?<y>\d{4}))$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (quarter.Success)
        {
            var y = int.Parse(quarter.Groups["y"].Value, CultureInfo.InvariantCulture);
            var q = int.Parse(quarter.Groups["q"].Value, CultureInfo.InvariantCulture);
            var start = new DateTime(y, (q - 1) * 3 + 1, 1);
            return (start, start.AddMonths(3).AddDays(-1));
        }

        foreach (var separator in new[] { " to ", " - ", " – ", "–", " through ", "/" })
        {
            var at = t.IndexOf(separator, StringComparison.OrdinalIgnoreCase);
            if (at <= 0) continue;
            var a = new List<string>();
            var b = new List<string>();
            var from = EquipmentImport.ParseDate(t[..at].Trim(), "", a);
            var to = EquipmentImport.ParseDate(t[(at + separator.Length)..].Trim(), "", b);
            if (a.Count == 0 && b.Count == 0 && from is not null && to is not null && to >= from) return (from.Value, to.Value);
        }

        return null;
    }

    /// <summary>
    /// Checks every row: the name, the period (the columns, or <paramref name="dialogStart"/> and <paramref name="dialogEnd"/>), the doses in the file's unit, and whether the row is
    /// stored already (<paramref name="stored"/>: period start and end, name and badge number). Pure.
    /// </summary>
    public static BadgeImportPlan Plan(int siteId, CsvTable table, IReadOnlyList<BadgeField> mapping, BadgeDoseUnit unit, DateTime? dialogStart, DateTime? dialogEnd,
        IEnumerable<(DateTime Start, DateTime End, string Name, string? Badge)> stored, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(table);
        var seen = new HashSet<string>(stored.Select(s => Key(s.Start, s.End, s.Name, s.Badge)));
        var rows = new List<BadgeImportRow>();
        for (var index = 0; index < table.Rows.Count && index < MaxRows; index++)
        {
            var cells = table.Rows[index];
            string? Get(BadgeField f) => CsvMapping.Cell(cells, mapping, f);
            var problems = new List<string>();
            var name = Get(BadgeField.Name);
            if (name is null) problems.Add("The row has no name.");
            DateTime? start = dialogStart, end = dialogEnd;
            if (Get(BadgeField.PeriodStart) is { } s && Get(BadgeField.PeriodEnd) is { } e)
            {
                start = EquipmentImport.ParseDate(s, "Period start", problems);
                end = EquipmentImport.ParseDate(e, "Period end", problems);
            }
            else if (Get(BadgeField.Period) is { } p)
            {
                if (ParsePeriod(p) is { } period) (start, end) = period;
                else problems.Add($"Period \"{p}\" is not a period I can read.");
            }

            if (start is null || end is null) { if (problems.Count == 0) problems.Add("The row has no period."); }
            else if (end < start) problems.Add("The period ends before it starts.");
            else if (start > today.Date) problems.Add("The period is in the future.");

            double? deep = null, shallow = null, lens = null;
            var zero = false;
            foreach (var (field, label) in new[] { (BadgeField.Deep, "Whole body"), (BadgeField.Shallow, "Skin"), (BadgeField.Lens, "Lens") })
            {
                if (!TryDose(Get(field), unit.ToMsv, out var dose, out var word)) problems.Add($"{label} dose \"{Get(field)}\" is not a number.");
                zero |= word;
                if (field == BadgeField.Deep) deep = dose;
                else if (field == BadgeField.Shallow) shallow = dose;
                else lens = dose;
            }

            if (problems.Count == 0 && deep is null && shallow is null && lens is null) problems.Add("The row has no dose.");
            BadgeResult? result = null;
            if (problems.Count == 0)
            {
                result = new BadgeResult(0, siteId, start!.Value, end!.Value, name!, Get(BadgeField.BadgeNumber), Get(BadgeField.Group), deep, shallow, lens, null, null, null, "", null, null, null);
                if (!seen.Add(Key(start.Value, end.Value, name!, result.BadgeNumber))) problems.Add("Already stored (same period, name and badge).");
            }

            rows.Add(new BadgeImportRow(index + 2, result, problems, zero));
        }

        return new BadgeImportPlan(rows);
    }

    private static string Key(DateTime start, DateTime end, string name, string? badge) =>
        $"{start:yyyy-MM-dd}|{end:yyyy-MM-dd}|{name.Norm()}|{badge.Norm()}";

    /// <summary>The stored results of one site, as <see cref="Plan"/> wants them. Call only for a site the account may open.</summary>
    public static List<(DateTime Start, DateTime End, string Name, string? Badge)> StoredOf(Microsoft.Data.Sqlite.SqliteConnection connection, int siteId) =>
        Db.Query(connection, "SELECT PeriodStart, PeriodEnd, WearerName, BadgeNumber FROM BadgeResults WHERE SiteID = $s",
            r => (r.Date(0) ?? DateTime.MinValue, r.Date(1) ?? DateTime.MinValue, r.Str(2) ?? "", r.Str(3)), ("$s", siteId));
}
