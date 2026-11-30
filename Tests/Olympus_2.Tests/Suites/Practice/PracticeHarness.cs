using System.Globalization;
using System.Text.Json;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Reporting;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Suites.Practice;

/// <summary>
/// Replays completed practice reports against a practice suite (<c>PracticeSuites/&lt;folder&gt;</c>) and renders them with its
/// report template. One golden fixture per modality folder, <c>Fixtures/practice-&lt;folder&gt;-golden.json</c>:
/// <code>
/// { "source": "...", "cases": [ {
///     "case": "ct-01", "suite": "ct.olympus-suite.json", "make": "Siemens", "model": "SOMATOM go.Up",
///     "unit": { "aecWall": "Yes", "slices": 64 },                 // unit fields: "Yes"/"No" become yes/no, numbers, text
///     "cells": { "page.cell": 1.2 },                               // page cells
///     "tables": { "page.table.column": [1.2, null, "text"] },      // one value per row, from row 1; null leaves it empty
///     "notPerformed": ["testId"],                                  // the physicist's own N/A
///     "expected": { "testId": { "value": 1.23, "status": "Pass" } },   // the Excel's number (optional) and Pass/Fail/N/A
///     "skip": { "testId": "why the Excel is wrong here" } } ] }
/// </code>
/// No site names, serial numbers or patient data go in a fixture: readings and the Excel's own results only.
/// </summary>
internal static class PracticeHarness
{
    /// <summary>Relative tolerance on a number, plus this much absolute (the Excel prints rounded values).</summary>
    private const double Absolute = 0.006;

    internal static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Olympus_2.sln"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return dir!;
    }

    internal static string Folder(string folder) => Path.Combine(RepoRoot(), "PracticeSuites", folder);

    internal static SuiteDefinition ReadSuite(string folder, string file)
    {
        var read = SuiteJson.Read(File.ReadAllText(Path.Combine(Folder(folder), file)));
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => $"{e.Path}: {e.Message}")));
        return read.Definition!;
    }

    internal static TemplateFileRead ReadTemplate(string folder, string file)
    {
        var read = TemplateExchange.Read(File.ReadAllBytes(Path.Combine(Folder(folder), file)));
        Assert.True(read.Ok, string.Join("; ", read.Errors.Select(e => $"{e.Path}: {e.Message}")));
        return read;
    }

    internal static IReadOnlyList<JsonElement> Cases(string folder)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"practice-{folder}-golden.json")));
        return doc.RootElement.GetProperty("cases").EnumerateArray().Select(c => c.Clone()).ToList();
    }

    internal static JsonElement Case(string folder, string id) => Cases(folder).Single(c => c.GetProperty("case").GetString() == id);

    internal static TheoryData<string> CaseIds(string folder) => new(Cases(folder).Select(c => c.GetProperty("case").GetString()!));

    /// <summary>Every error of the suite's validator, as one message per line (empty when there are none).</summary>
    internal static string ValidationErrors(string folder, string file, string modality) =>
        string.Join("\n", SuiteValidator.Validate(ReadSuite(folder, file), modality: modality).Where(p => p.IsError)
            .Select(e => $"{e.Code} {e.TestId}: {e.Message}"));

    /// <summary>Every warning or error of the template against its suite, one per line (empty when there are none).</summary>
    internal static string TemplateProblems(string folder, string template, string suite, string modality, string make = "Any", string model = "Any")
    {
        var read = ReadTemplate(folder, template);
        Assert.Equal(modality, read.Scope);
        var resolved = SuiteResolver.Resolve(ReadSuite(folder, suite), make, model, new Dictionary<string, UnitAttributeValue>());
        return string.Join("\n", TemplateValidator.Validate(read.Layout!, modality, resolved).Where(p => p.Severity != "Info")
            .Select(p => $"{p.Code} {p.BlockId}: {p.Message}"));
    }

    internal sealed record Run(JsonElement Case, ResolvedSuite Suite, Dictionary<string, SuiteTestResult> Results,
        Dictionary<string, PageEntries> Entries, Dictionary<string, UnitAttributeValue> Unit, ISet<string> NotPerformed,
        IReadOnlyDictionary<string, PageSlots>? Pages = null, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string?>>? Answers = null);

    /// <summary>
    /// Evaluates one case's readings with its suite, for its unit's make, model and fields. <paramref name="sampleAnswers"/> is for
    /// the sample PDFs only: every checklist item and every empty Pass/Fail-style choice cell (in a used row, or any row of a
    /// table that has only choice and text columns) is answered with the first of Pass / Yes / OK the column offers, as a
    /// physicist filling in a clean survey would, so a sample shows a finished report instead of "Incomplete". The golden
    /// comparisons never use it.
    /// </summary>
    internal static Run Evaluate(string folder, JsonElement c, bool sampleAnswers = false)
    {
        var definition = ReadSuite(folder, c.GetProperty("suite").GetString()!);
        var make = c.GetProperty("make").GetString()!;
        var model = c.GetProperty("model").GetString()!;
        var unit = new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal)
        {
            ["make"] = new("Make", FormulaValue.Of(make)),
            ["brand"] = new("Brand", FormulaValue.Of(MakeNames.Brand(make))),
            ["model"] = new("Model", FormulaValue.Of(model)),
        };
        if (c.TryGetProperty("unit", out var fields))
            foreach (var f in fields.EnumerateObject())
                unit[f.Name] = new(f.Name, f.Value.ValueKind switch
                {
                    JsonValueKind.Number => FormulaValue.Of(f.Value.GetDouble()),
                    JsonValueKind.True or JsonValueKind.False => FormulaValue.Of(f.Value.GetBoolean()),
                    _ when f.Value.GetString() is "Yes" or "No" => FormulaValue.Of(f.Value.GetString() == "Yes"),
                    _ => FormulaValue.Of(f.Value.GetString() ?? string.Empty),
                });

        var resolved = SuiteResolver.Resolve(definition, make, model, unit);
        var entries = Entries(c);
        if (sampleAnswers) FillSampleChoices(resolved, entries);
        var pages = resolved.Pages.ToDictionary(p => p.Id, p => PageSlots.From(p, entries.TryGetValue(p.Id, out var e) ? e : new PageEntries()),
            StringComparer.Ordinal);
        var marked = new HashSet<string>(c.TryGetProperty("notPerformed", out var np) ? np.EnumerateArray().Select(e => e.GetString()!) : [],
            StringComparer.Ordinal);
        var answers = new Dictionary<string, IReadOnlyDictionary<string, string?>>(StringComparer.Ordinal);
        if (sampleAnswers)
            foreach (var test in resolved.TestList.Where(t => t.IsChecklist))
                answers[test.Id] = test.Inputs.ToDictionary(i => i.Id, _ => (string?)TestStatus.ItemPass, StringComparer.Ordinal);
        var results = SuiteTestEvaluator.EvaluateSuite(resolved.TestList, definition.Constants,
            answers, notPerformed: marked, unit: unit, pages: pages).ToDictionary(r => r.TestId);
        return new Run(c, resolved, results, entries, unit, marked, pages, answers);
    }

    private static readonly string[] SampleChoices = ["Pass", "Yes", "OK", "Ok"];

    private static void FillSampleChoices(ResolvedSuite suite, Dictionary<string, PageEntries> entries)
    {
        foreach (var page in suite.Pages)
        {
            var e = entries.TryGetValue(page.Id, out var found) ? found : entries[page.Id] = new PageEntries();
            foreach (var table in page.Tables)
            {
                var choiceOnly = table.Columns.All(col => col.Kind is PageColumn.Choice or PageColumn.Text);
                var rows = choiceOnly && table.Rows.Mode == PageRows.Fixed ? Enumerable.Range(1, table.Rows.Labels?.Count ?? 0)
                    : e.Values.Keys.Where(k => k.Table == table.Id).Select(k => k.Row).Distinct().ToList();
                foreach (var column in table.Columns.Where(col => col.Kind == PageColumn.Choice))
                {
                    if (SampleChoices.FirstOrDefault(v => column.Items?.Contains(v) == true) is not { } answer) continue;
                    foreach (var row in rows)
                        if (string.IsNullOrEmpty(e.TableCell(table.Id, column.Id, row)) && !(column.Defaults is { } d && row <= d.Count && d[row - 1] is not null))
                            e.TableCell(table.Id, column.Id, row, answer);
                }
            }
        }
    }

    /// <summary>Where the suite's results differ from the Excel's expected numbers and pass/fail (empty when they all match).</summary>
    internal static List<string> Compare(Run run)
    {
        var problems = new List<string>();
        var skip = run.Case.TryGetProperty("skip", out var s) ? s.EnumerateObject().Select(p => p.Name).ToHashSet() : [];
        foreach (var e in run.Case.GetProperty("expected").EnumerateObject())
        {
            var id = e.Name;
            if (skip.Contains(id)) continue;
            if (!run.Results.TryGetValue(id, out var r)) { problems.Add($"{id}: not in the suite"); continue; }
            var na = r.NotApplicable || r.MarkedNotPerformed;
            var mine = na ? "N/A" : r.Evaluation.Status == TestStatus.Pass ? "Pass" : r.Evaluation.Status == TestStatus.Fail ? "Fail" : r.Evaluation.Status;
            if (e.Value.TryGetProperty("status", out var st) && st.GetString() is { } excel && excel != mine)
                problems.Add($"{id}: {mine} vs Excel {excel} {(r.Error is { } err ? $"({err.Code} {err.Message})" : "")}");
            if (!na && e.Value.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number)
            {
                var actual = r.CompareValue ?? r.StoredValue;
                var expected = v.GetDouble();
                if (actual is null) problems.Add($"{id}: no result ({r.Error?.Code} {r.Error?.Message})");
                else if (Math.Abs(actual.Value - expected) > 1e-6 * Math.Max(1, Math.Abs(expected)) + Absolute)
                    problems.Add($"{id}: {actual:G6} vs Excel {expected:G6}");
            }
        }
        return problems;
    }

    /// <summary>
    /// Renders the case with the template as a signed-off-looking sample (Pat Physicist, two instruments, a comment). Writes
    /// practice-&lt;case&gt;.pdf to OLYMPUS_PRACTICE_PDF_DIR when that is set. Returns the PDF and its pages' text.
    /// </summary>
    internal static (byte[] Pdf, List<string> Pages) Render(string folder, string templateFile, string modality, Run run,
        string localId = "EQ-01", IReadOnlyList<SessionInstrument>? instruments = null, Action<TestSession>? prepare = null)
    {
        var read = ReadTemplate(folder, templateFile);
        // The sample PDFs show a finished survey: checklists and Pass/Fail answers filled in (see Evaluate).
        if (Environment.GetEnvironmentVariable("OLYMPUS_PRACTICE_PDF_DIR") is { Length: > 0 } && run.Answers is not { Count: > 0 })
            run = Evaluate(folder, run.Case, sampleAnswers: true);
        var c = run.Case;
        var session = new TestSession { Id = 1, UnitId = 1, UnitType = modality, TestType = "Annual survey", Physicist = "Pat Physicist",
            TestDate = new DateTime(2026, 4, 22), ProtocolName = read.Name, ProtocolVersion = 1,
            Notes = "The evaluation identified no problems, issues, or defects with this imaging system that would affect the quality of "
                    + "diagnostic scans. This unit can be used for clinical studies." };
        // The stored unit attributes, as the app saves them (make, brand and model first, then the unit's own fields):
        // page columns that read {unit.x} are worked out from this snapshot.
        var snapshot = new System.Text.Json.Nodes.JsonObject
        {
            ["make"] = c.GetProperty("make").GetString(), ["brand"] = MakeNames.Brand(c.GetProperty("make").GetString()!), ["model"] = c.GetProperty("model").GetString(),
        };
        if (c.TryGetProperty("unit", out var unitFields))
            foreach (var f in unitFields.EnumerateObject())
                snapshot[f.Name] = f.Value.ValueKind == JsonValueKind.String && f.Value.GetString() is "Yes" or "No"
                    ? f.Value.GetString() == "Yes" : System.Text.Json.Nodes.JsonNode.Parse(f.Value.GetRawText());
        session.UnitAttributes = snapshot.ToJsonString();
        foreach (var i in instruments ?? [new SessionInstrument(1, "Multimeter", "Unfors X2", "348914", null)]) session.Instruments.Add(i);
        var order = 0;
        foreach (var test in run.Suite.TestList)
        {
            var r = run.Results[test.Id];
            var result = new TestResult
            {
                Id = ++order, SessionId = 1, TestId = test.Id, TestName = test.Name, Section = test.Section, SortOrder = order,
                ResultValue = r.StoredValue, ResultUnit = test.ResultUnit, Decimals = test.Decimals,
                LimitMin = r.LimitMin, LimitMax = r.LimitMax, LimitMinExclusive = r.LimitMinExclusive, LimitMaxExclusive = r.LimitMaxExclusive,
                Status = r.NotApplicable || r.MarkedNotPerformed ? TestStatus.NotPerformed : r.Evaluation.Status,
            };
            foreach (var (page, pageEntries) in run.Entries)
            {
                foreach (var ((table, column, row), value) in pageEntries.Values) result.Inputs[PageKeys.TableCell(page, table, column, row)] = value;
                foreach (var (cell, value) in pageEntries.Cells) result.Inputs[PageKeys.Cell(page, cell)] = value;
            }
            if (run.Answers?.TryGetValue(test.Id, out var answers) == true)
                foreach (var (item, answer) in answers) result.Inputs[item] = answer;
            session.Results.Add(result);
        }

        prepare?.Invoke(session);   // a suite's own touches, e.g. checklist answers the fixture cannot hold
        var sample = ReportTestContext.Sample();
        sample.Site.AddressLine1 = "200 Medical Center Way";
        var context = sample with
        {
            Unit = new Units { id = 1, SiteID = 1, Modality = modality, Make = c.GetProperty("make").GetString(), Model = c.GetProperty("model").GetString(),
                Room = "Room 1", SerialNumber = "SN-1", LocalID = localId },
            Session = session, Suite = run.Suite, UnitAttributes = run.Unit,
            Protocol = TestReportService.ProtocolOf(run.Suite, session),   // as the app does; without it a readings block lists every input
            Bitmaps = read.Images.ToDictionary(kv => "image:" + kv.Key, kv => kv.Value),
        };
        var pdf = ReportRenderer.Render(read.Layout!, context, new RenderOptions());
        if (Environment.GetEnvironmentVariable("OLYMPUS_PRACTICE_PDF_DIR") is { Length: > 0 } dir)
            File.WriteAllBytes(Path.Combine(dir, $"practice-{c.GetProperty("case").GetString()}.pdf"), pdf);
        return (pdf, PdfText.PageTexts(pdf).ToList());
    }

    private static Dictionary<string, PageEntries> Entries(JsonElement c)
    {
        var pages = new Dictionary<string, PageEntries>(StringComparer.Ordinal);
        PageEntries Page(string id) => pages.TryGetValue(id, out var e) ? e : pages[id] = new PageEntries();
        static string? Text(JsonElement v) => v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble().ToString("R", CultureInfo.InvariantCulture),
            JsonValueKind.String => v.GetString(),
            JsonValueKind.True => "Yes",
            JsonValueKind.False => "No",
            _ => null,
        };
        if (c.TryGetProperty("cells", out var cells))
            foreach (var p in cells.EnumerateObject())
            {
                var dot = p.Name.IndexOf('.');
                if (Text(p.Value) is { } t) Page(p.Name[..dot]).Cell(p.Name[(dot + 1)..], t);
            }
        if (c.TryGetProperty("tables", out var tables))
            foreach (var p in tables.EnumerateObject())
            {
                var parts = p.Name.Split('.');
                Assert.True(parts.Length == 3, $"{p.Name}: tables keys are page.table.column");
                var row = 0;
                foreach (var v in p.Value.EnumerateArray())
                {
                    row++;
                    if (Text(v) is { } t) Page(parts[0]).TableCell(parts[1], parts[2], row, t);
                }
            }
        return pages;
    }
}
