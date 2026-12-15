using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Import;
using Olympus_2.Services;

namespace Olympus_2.Models.Testing.PastResults;

/// <summary>What a column of a spreadsheet of past results fills (Q37); <see cref="Ignore"/> fills nothing.</summary>
public enum PastResultField
{
    Ignore,
    Unit,
    Date,
    Test,
    Value,
    ResultUnit,
    Status,
    LimitMin,
    LimitMax,
    Physicist,
    TestType,
    Overall,
    Note,

    /// <summary>The column is one test: its header is the test's name and each cell a result.</summary>
    ResultsOfHeader
}

/// <summary>A field a column can be mapped to, with the header names that map to it on their own (shared block #17).</summary>
public sealed record PastResultFieldInfo(PastResultField Field, string Label, params string[] Headers) : ICsvField
{
    IReadOnlyList<string> ICsvField.Headers => Headers;

    public bool IsIgnore => Field == PastResultField.Ignore;

    public override string ToString() => Label;
}

/// <summary>One past result as its source gives it: text only, nothing judged yet. <see cref="Row"/> is its row in the file (the header is row 1) or its line in a report.</summary>
public sealed record PastResultLine(int Row)
{
    public string? Unit { get; init; }
    public string? Date { get; init; }
    public string? Test { get; init; }
    public string? Value { get; init; }
    public string? ResultUnit { get; init; }
    public string? Status { get; init; }
    public string? LimitMin { get; init; }
    public string? LimitMax { get; init; }
    public string? Physicist { get; init; }
    public string? TestType { get; init; }
    public string? Overall { get; init; }
    public string? Note { get; init; }

    /// <summary>The unit the person already chose for this line (a report's line, Q38); null finds it by <see cref="Unit"/>.</summary>
    public int? UnitId { get; init; }

    /// <summary>The suite test the person already chose for this line (a report's line, Q38); null finds it by <see cref="Test"/>.</summary>
    public string? TestId { get; init; }
}

/// <summary>
/// The Columns step of Import Past Results: the fields, the guess, and the lines of the mapped table. A table has one result per row
/// (columns Test and Value) or one test per column (each such column set to "Results of the test in the header"). Pure.
/// </summary>
public static class PastResultLines
{
    public static readonly IReadOnlyList<PastResultFieldInfo> Fields = new PastResultFieldInfo[]
    {
        new(PastResultField.Ignore, "(don't import)"),
        new(PastResultField.Unit, "Unit (serial number)", "serialnumber", "serial", "sn", "serialno", "unitserial", "unitserialnumber", "unit", "unitid", "localid", "machine", "room", "equipment"),
        new(PastResultField.Date, "Test date", "testdate", "date", "dateoftest", "surveydate", "dateofsurvey", "tested", "inspectiondate", "dateofinspection"),
        new(PastResultField.Test, "Test", "test", "testname", "parameter", "measurement", "item", "check", "testperformed"),
        new(PastResultField.Value, "Value", "value", "result", "measured", "reading", "resultvalue", "measuredvalue"),
        new(PastResultField.ResultUnit, "Unit of the value", "units", "unitofmeasure", "uom", "resultunit", "unitofvalue", "valueunit", "unit"),
        new(PastResultField.Status, "Pass or fail", "status", "passfail", "passorfail", "outcome", "verdict", "compliance"),
        new(PastResultField.LimitMin, "Lower limit", "limitmin", "lowerlimit", "min", "minimum", "lowlimit"),
        new(PastResultField.LimitMax, "Upper limit", "limitmax", "upperlimit", "max", "maximum", "highlimit"),
        new(PastResultField.Physicist, "Physicist", "physicist", "testedby", "performedby", "by", "surveyor", "inspector", "medicalphysicist"),
        new(PastResultField.TestType, "Test type", "testtype", "type", "surveytype", "visittype"),
        new(PastResultField.Overall, "Overall result", "overall", "overallresult", "overallstatus"),
        new(PastResultField.Note, "Note", "note", "notes", "comment", "comments", "remarks"),
        new(PastResultField.ResultsOfHeader, "Results of the test in the header"),
    };

    public static PastResultFieldInfo Info(PastResultField field) => Fields.First(f => f.Field == field);

    /// <summary>
    /// Guesses each column's field from its header; without a Test column, a header that names a known test is that test's results.
    /// <paramref name="isTest"/> says whether a header does (<see cref="PastTestNames.Find"/>). With <paramref name="unitGiven"/> a column
    /// headed "Unit" is the unit of the value, not the machine.
    /// </summary>
    public static List<PastResultField> Guess(IReadOnlyList<string> headers, Func<string, bool> isTest, bool unitGiven)
    {
        var fields = unitGiven ? Fields.Where(f => f.Field != PastResultField.Unit).Concat(Fields.Where(f => f.Field == PastResultField.Unit)) : Fields;
        var mapping = CsvMapping.Guess(headers, fields, Info(PastResultField.Ignore)).Select(f => f.Field).ToList();
        if (mapping.Contains(PastResultField.Test)) return mapping;
        for (var i = 0; i < headers.Count; i++)
            if (mapping[i] is PastResultField.Ignore or PastResultField.Value && headers[i].Length > 0 && isTest(headers[i])) mapping[i] = PastResultField.ResultsOfHeader;
        return mapping;
    }

    /// <summary>Why a mapping can't go on, or null. <paramref name="unitGiven"/>: the import was opened from one unit.</summary>
    public static string? MappingProblem(IReadOnlyList<PastResultField> mapping, bool unitGiven)
    {
        if (!unitGiven && !mapping.Contains(PastResultField.Unit)) return "Choose the column with the unit's serial number.";
        if (!mapping.Contains(PastResultField.Date)) return "Choose the column with the test date.";
        var wide = mapping.Contains(PastResultField.ResultsOfHeader);
        if (wide && (mapping.Contains(PastResultField.Test) || mapping.Contains(PastResultField.Value)))
            return "Use a Test column with a Value column, or columns with one test each, not both.";
        if (!wide && !mapping.Contains(PastResultField.Test)) return "Choose the column with the test's name, or set each column that holds one test to \"Results of the test in the header\".";
        if (!wide && !mapping.Contains(PastResultField.Value) && !mapping.Contains(PastResultField.Status)) return "Choose the column with the value, or the column with pass or fail.";
        return CsvMapping.ChosenTwiceProblem(mapping.Where(f => f != PastResultField.ResultsOfHeader).Select(Info));
    }

    /// <summary>The lines of the first <paramref name="maxRows"/> rows. With one test per column, a blank cell is no result and gives no line.</summary>
    public static List<PastResultLine> From(CsvTable table, IReadOnlyList<PastResultField> mapping, int maxRows)
    {
        var lines = new List<PastResultLine>();
        var testColumns = Enumerable.Range(0, mapping.Count).Where(i => mapping[i] == PastResultField.ResultsOfHeader).ToList();
        for (var index = 0; index < table.Rows.Count && index < maxRows; index++)
        {
            var row = table.Rows[index];
            string? Get(PastResultField field) => CsvMapping.Cell(row, mapping, field);
            var line = new PastResultLine(table.RowNumbers is { } numbers && index < numbers.Count ? numbers[index] : index + 2)
            {
                Unit = Get(PastResultField.Unit), Date = Get(PastResultField.Date), Test = Get(PastResultField.Test), Value = Get(PastResultField.Value),
                ResultUnit = Get(PastResultField.ResultUnit), Status = Get(PastResultField.Status), LimitMin = Get(PastResultField.LimitMin),
                LimitMax = Get(PastResultField.LimitMax), Physicist = Get(PastResultField.Physicist), TestType = Get(PastResultField.TestType),
                Overall = Get(PastResultField.Overall), Note = Get(PastResultField.Note)
            };
            if (testColumns.Count == 0)
            {
                lines.Add(line);
                continue;
            }

            var any = false;
            foreach (var column in testColumns)
            {
                if (CsvTable.Cell(row, column).NullIfBlank() is not { } cell) continue;
                any = true;
                lines.Add(line with { Test = table.Headers[column], Value = cell });
            }

            if (!any) lines.Add(line);   // said as refused: the row names no result
        }

        return lines;
    }
}
