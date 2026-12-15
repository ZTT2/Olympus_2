using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>
/// Reads the units, test dates and names of a provider's report from its page texts (Q38), by labels only ("Serial number: …", "Test
/// date: …"). Other dates of a report (its own date, a calibration, a due date) are never taken as the test date. Every regular
/// expression runs in linear time, because the file is untrusted. Pure.
/// </summary>
public static partial class ProviderReportReader
{
    /// <summary>The most lines one report is read for; more are said, not read.</summary>
    public const int MaxLines = 4000;

    /// <summary>A longer line is cut: no result line of a report is this long.</summary>
    public const int MaxLineLength = 400;

    private const RegexOptions Safe = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;

    private enum Fact
    {
        /// <summary>A label whose value is not one of the facts; it ends the value before it.</summary>
        Other,
        Serial,
        Date,
        PlainDate,
        Physicist,
        Company,
        Overall
    }

    // The order counts: "tube serial number" and "report date" come before "serial number" and "date".
    private static readonly (Fact Fact, Regex Label)[] Labels =
    {
        (Fact.Other, OtherLabel()), (Fact.Serial, SerialLabel()), (Fact.Date, DateLabel()), (Fact.Physicist, PhysicistLabel()),
        (Fact.Company, CompanyLabel()), (Fact.Overall, OverallLabel()), (Fact.PlainDate, PlainDateLabel())
    };

    [GeneratedRegex(@"\b(?:(?:x-?ray )?(?:tube|detector|collimator|generator|console|chamber|meter|instrument|probe|dosimeter|electrometer|phantom|multimeter|monitor|insert|housing|workstation)[ ]+(?:serial(?: ?(?:number|no\.?|#))?|s/n)[ ]*[:#]?|(?:report|issue|issued|print|printed|calibration|cal\.?|install(?:ation)?|manufactur\w*|registration|due|expir\w*|license|licence|review|signature|signed|previous|last|next)(?: (?:test|survey|inspection))?(?: due)? (?:date|on)[ ]*:?|date (?:of (?:report|issue|calibration|manufacture|installation|birth|signature|last \w+|next \w+)|issued|printed|signed|calibrated|received|due)[ ]*:?|(?:next (?:test|survey|inspection|due)|calibration due|calibrated)[ ]*:|(?:make|model|manufacturer|room|location|modality|facility|site|address|city|department|tube|console|software|phone|tel|fax|e-?mail|licen[cs]e|registration|customer|client|hospital|clinic|unit id|asset(?: tag)?|control (?:number|no\.?)|page|title|signature|reviewed by|approved by|signed by|contact|protocol|instrument|meter|equipment)(?: (?:name|number|no\.?|#))?[ ]*:)", Safe)]
    private static partial Regex OtherLabel();

    [GeneratedRegex(@"(?:\b(?:unit |system |machine |equipment )?serial(?: ?(?:number|num\.?|no\.?|nr\.?|#))?[ ]*[:#]|\bserial (?:number|num\.?|no\.?|#)[ ]*|\bs/n[ ]*[:#]?|\bsn[ ]*[:#])", Safe)]
    private static partial Regex SerialLabel();

    [GeneratedRegex(@"\b(?:date of (?:the )?(?:test(?:ing|s)?|survey|inspection|evaluation|service|visit|measurements?)|(?:test(?:ing)?|survey|inspection|evaluation|visit|measurement) date|date (?:tested|surveyed|inspected|performed|evaluated)|(?:tested|surveyed|inspected|evaluated|performed) on)\b[ ]*:?", Safe)]
    private static partial Regex DateLabel();

    [GeneratedRegex(@"\b(?:(?:qualified |consulting |testing )?(?:medical )?physicist(?: name)?|(?:tested|performed|surveyed|inspected|evaluated|measured) by|surveyor|inspector)[ ]*:", Safe)]
    private static partial Regex PhysicistLabel();

    [GeneratedRegex(@"\b(?:(?:service |testing |physics )?provider|(?:testing|physics|service|consulting) (?:company|group|firm))[ ]*:", Safe)]
    private static partial Regex CompanyLabel();

    [GeneratedRegex(@"\boverall(?: (?:result|status|assessment|outcome|conclusion|evaluation))?[ ]*:", Safe)]
    private static partial Regex OverallLabel();

    [GeneratedRegex(@"\bdate[ ]*:", Safe)]
    private static partial Regex PlainDateLabel();

    /// <summary>A date at the start of a labelled value: year first, two numbers and a year, or a month by name.</summary>
    [GeneratedRegex(@"^(?:\d{4}[-/.]\d{1,2}[-/.]\d{1,2}|\d{1,2}[-/.]\d{1,2}[-/.](?:\d{4}|\d{2})|\d{1,2}[- ][a-z]{3,9}\.?[- ,]+\d{4}|[a-z]{3,9}\.? \d{1,2}(?:st|nd|rd|th)?,? \d{4})\b", Safe)]
    private static partial Regex DateStart();

    [GeneratedRegex(@"(\d)(?:st|nd|rd|th)\b", Safe)]
    private static partial Regex Ordinal();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9\-/._]{0,39}", Safe)]
    private static partial Regex SerialStart();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Spaces();

    /// <summary>The report's lines: one space between words, no empty line, long lines cut, at most <see cref="MaxLines"/>.</summary>
    public static IReadOnlyList<ReportLine> Lines(IReadOnlyList<string> pages, out bool more)
    {
        var lines = new List<ReportLine>();
        more = false;
        for (var page = 0; page < pages.Count; page++)
            foreach (var raw in pages[page].Split('\n', '\r'))
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (lines.Count == MaxLines)
                {
                    more = true;
                    return lines;
                }

                var text = raw.Length > MaxLineLength ? raw[..MaxLineLength] : raw;
                lines.Add(new ReportLine(lines.Count + 1, page + 1, Spaces().Replace(new string(text.Select(c => char.IsControl(c) || c == '￾' ? ' ' : c).ToArray()), " ").Trim()));
            }

        return lines;
    }

    /// <param name="opened">The unit the import was opened from: taken, with a check, where the report names no serial number at all.</param>
    public static ProviderReport Read(IReadOnlyList<string> pages, IReadOnlyList<PastUnit> units, PastUnit? opened, DateTime today)
    {
        var lines = Lines(pages, out var more);
        var empty = pages.Select((text, i) => (text, Page: i + 1)).Where(p => !p.text.Any(char.IsLetterOrDigit)).Select(p => p.Page).ToList();
        var builder = new Builder(units, today);
        for (var i = 0; i < lines.Count; i++)
        {
            var facts = FactsOf(lines[i].Text);
            // A label alone on its line: the value is the next line, unless that has a label of its own.
            if (facts is [.., { Value.Length: 0, Fact: not Fact.Other } last] && i + 1 < lines.Count && FactsOf(lines[i + 1].Text).Count == 0)
                facts[^1] = last with { Value = lines[++i].Text };
            if (facts.Count == 0) builder.Add(lines[i]);
            else builder.Add(lines[i], facts.Select(f => (f.Fact, f.Value)).ToList());
        }

        return builder.Build(opened, pages.Count, empty, more);
    }

    private readonly record struct Found(Fact Fact, string Value);

    /// <summary>The labelled values of a line, each up to the next label.</summary>
    private static List<Found> FactsOf(string text)
    {
        var marks = new List<(int Start, int End, Fact Fact)>();
        foreach (var (fact, label) in Labels)
            foreach (Match m in label.Matches(text))
                if (!marks.Any(x => m.Index < x.End && x.Start < m.Index + m.Length)) marks.Add((m.Index, m.Index + m.Length, fact));
        marks.Sort((a, b) => a.Start.CompareTo(b.Start));
        return marks.Select((m, i) => new Found(m.Fact, text[m.End..(i + 1 < marks.Count ? marks[i + 1].Start : text.Length)].Trim(' ', ':', '#', '|', ';', ','))).ToList();
    }

    /// <summary>The date at the start of a value, or null.</summary>
    internal static string? DateOf(string value) => DateStart().Match(value) is { Success: true } m ? Ordinal().Replace(m.Value, "$1").Trim() : null;

    /// <summary>Collects the sections in the order of the report.</summary>
    private sealed class Builder(IReadOnlyList<PastUnit> units, DateTime today)
    {
        private sealed class Draft(int page)
        {
            public int Page { get; } = page;
            public PastUnit? Unit { get; set; }
            public string? Serial { get; set; }
            public bool Unlabelled { get; set; }
            public string? Date { get; set; }
            public bool PlainDate { get; set; }
            public string? Physicist { get; set; }
            public string? Overall { get; set; }
            public List<ReportLine> Body { get; } = new();
            public bool HasResults { get; set; }
            public List<string> Checks { get; } = new();
        }

        private readonly ILookup<string, PastUnit> _bySerial = units.Where(u => !string.IsNullOrWhiteSpace(u.Serial)).ToLookup(u => u.Serial.Norm());
        private readonly List<Draft> _drafts = new();
        private readonly List<string> _dates = new();
        private readonly List<string> _physicists = new();
        private string? _company;

        // Facts given since the last result line: they belong to the unit that comes next.
        private string? _newDate, _newPhysicist;
        private bool _newPlainDate;

        private Draft Current(int page)
        {
            if (_drafts.Count == 0) _drafts.Add(new Draft(page));
            return _drafts[^1];
        }

        public void Add(ReportLine line)
        {
            var isResult = ProviderReportLines.LooksLikeResult(line.Text);
            // A heading with a unit's serial number and no label ("CT 1 - SN12345") starts that unit's results.
            if (!isResult && KnownSerialIn(line.Text) is { } unit && Current(line.Page).Unit?.Id != unit.Id) Serial(line, unit.Serial!, unit, unlabelled: true);
            var draft = Current(line.Page);
            draft.Body.Add(line);
            if (!isResult) return;
            draft.HasResults = true;
            _newDate = _newPhysicist = null;
        }

        public void Add(ReportLine line, IReadOnlyList<(Fact Fact, string Value)> facts)
        {
            foreach (var (fact, value) in facts)
                switch (fact)
                {
                    case Fact.Serial when SerialStart().Match(value) is { Success: true } m && m.Value.Any(char.IsDigit):
                        var known = _bySerial[value.Norm()].ToList() is { Count: > 0 } whole ? whole : _bySerial[m.Value.Norm()].ToList();
                        Serial(line, known.Count == 1 ? known[0].Serial! : m.Value.TrimEnd('.', '-'), known.Count == 1 ? known[0] : null, unlabelled: false);
                        break;
                    case Fact.Date or Fact.PlainDate when DateOf(value) is { } date:
                        Date(line, date, fact == Fact.PlainDate);
                        break;
                    case Fact.Physicist when value.Any(char.IsLetter) && value.Length <= 80:
                        _newPhysicist = value;
                        if (!_physicists.Contains(value, StringComparer.OrdinalIgnoreCase)) _physicists.Add(value);
                        Current(line.Page).Physicist ??= value;
                        break;
                    case Fact.Company when value.Any(char.IsLetter) && value.Length <= 120:
                        _company ??= value;
                        break;
                    case Fact.Overall when value.Length is > 0 and <= 60:
                        Overall(Current(line.Page), value);
                        break;
                }
        }

        private static void Overall(Draft draft, string value)
        {
            if (draft.Overall is { } before && !string.Equals(before, value, StringComparison.OrdinalIgnoreCase))
                draft.Checks.Add($"The report gives two overall results: \"{before}\" and \"{value}\".");
            else draft.Overall = value;
        }

        private void Serial(ReportLine line, string serial, PastUnit? unit, bool unlabelled)
        {
            var draft = Current(line.Page);
            if (draft.Serial.Norm() == serial.Norm())
            {
                draft.Unlabelled &= unlabelled;
                return;
            }

            if (draft.Serial is not null || draft.HasResults)
            {
                if (draft is { HasResults: false, Serial: not null } && unlabelled) return;   // a labelled serial number wins over a mention
                _drafts.Add(draft = new Draft(line.Page) { Date = _newDate, PlainDate = _newPlainDate, Physicist = _newPhysicist });
            }

            (draft.Serial, draft.Unit, draft.Unlabelled) = (serial, unit, unlabelled);
        }

        private void Date(ReportLine line, string date, bool plain)
        {
            if (plain && (_dates.Count > 0 || Current(line.Page).Date is not null)) return;   // "Date:" counts only where no test date is labelled
            if (!plain && !_dates.Contains(date, StringComparer.OrdinalIgnoreCase)) _dates.Add(date);
            (_newDate, _newPlainDate) = (date, plain);
            var draft = Current(line.Page);
            if (draft.Date is null || (draft.PlainDate && !plain)) (draft.Date, draft.PlainDate) = (date, plain);
            else if (!SameDay(draft.Date, date))
            {
                if (draft.HasResults) _drafts.Add(new Draft(line.Page) { Serial = draft.Serial, Unit = draft.Unit, Unlabelled = draft.Unlabelled, Date = date, Physicist = draft.Physicist });
                else draft.Checks.Add($"The report gives two test dates: {draft.Date} and {date}.");
            }
        }

        private bool SameDay(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
                                                    || (PastResultText.Date(a, null, today).Day is { } x && PastResultText.Date(b, null, today).Day == x);

        /// <summary>The one unit whose serial number stands in the text as a word of its own; short numbers are too common to count.</summary>
        private PastUnit? KnownSerialIn(string text)
        {
            var found = text.Split(' ', ',', ';', '(', ')', '[', ']', ':', '#').Where(w => w.Length >= 4 && w.Any(char.IsDigit))
                .SelectMany(w => _bySerial[w.Norm()]).DistinctBy(u => u.Id).ToList();
            return found.Count == 1 ? found[0] : null;
        }

        public ProviderReport Build(PastUnit? opened, int pages, IReadOnlyList<int> empty, bool more)
        {
            var drafts = _drafts.Where(d => d.HasResults || _drafts.Count == 1).ToList();
            if (drafts.Count == 0 && _drafts.Count > 0) drafts.Add(_drafts[0]);
            var anySerial = _drafts.Any(d => d.Serial is not null);
            // Facts a cover page gives once count for every unit of the report.
            var serials = _drafts.Where(d => d.Serial is not null).DistinctBy(d => d.Serial.Norm()).ToList();
            var sections = new List<ReportSection>();
            foreach (var d in drafts)
            {
                if (d.Serial is null && serials.Count == 1)
                {
                    (d.Serial, d.Unit, d.Unlabelled) = (serials[0].Serial, serials[0].Unit, serials[0].Unlabelled);
                    if (drafts.Count > 1) d.Checks.Add($"The serial number is from page {serials[0].Page}, where the report gives it once.");
                }

                if (d.Serial is null)
                {
                    d.Unit = anySerial ? null : opened;
                    d.Checks.Add(d.Unit is null ? "No serial number found for these results. Choose the unit." : "The report names no serial number. Check that it is for this unit.");
                }
                else if (d.Unit is null) d.Checks.Add(_bySerial[d.Serial.Norm()].Skip(1).Any()
                    ? $"More than one unit has the serial number {d.Serial}. Choose the unit." : $"No unit in Olympus has the serial number {d.Serial}. Choose the unit, or leave these results out.");
                else if (opened is not null && d.Unit.Id != opened.Id) d.Checks.Add($"The report names another unit than {opened.Label}.");
                if (d is { Serial: not null, Unlabelled: true, Unit: not null }) d.Checks.Add($"{d.Serial} is in the text without a label.");

                if (d.Date is null && _dates.Count == 1)
                {
                    d.Date = _dates[0];
                    if (drafts.Count > 1) d.Checks.Add("The test date is given once in the report. Check that it is the date for this unit.");
                }

                if (d.Date is null) d.Checks.Add("No test date found. Type the date on which the tests were done.");
                else if (PastResultText.Date(d.Date, null, today) is { Problem: { } problem }) d.Checks.Add(problem);
                else if (d.PlainDate) d.Checks.Add($"The report says only \"Date\" for {d.Date}. Check that it is the test date.");
                if (d.Physicist is null && _physicists.Count == 1) d.Physicist = _physicists[0];
                sections.Add(new ReportSection(sections.Count, d.Page, d.Unit, d.Serial, d.Date, d.Physicist, d.Overall, d.Body, d.Checks.Distinct().ToList()));
            }

            return new ProviderReport(sections, _company, pages, empty, more);
        }
    }
}
