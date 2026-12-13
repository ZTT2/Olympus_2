using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Import;
using Olympus_2.Services;

namespace Olympus_2.Models.Qc;

/// <summary>What a column of an imported QC log fills (Import QC history…, QC.10); <see cref="Ignore"/> fills nothing.</summary>
public enum QcHistoryField
{
    Ignore,
    Date,
    Check,
    Value,
    PerformedBy,
    Notes
}

/// <summary>A field a QC log column can be mapped to, with the header names that map to it on their own (shared block #17).</summary>
public sealed record QcHistoryFieldInfo(QcHistoryField Field, string Label, params string[] Headers) : ICsvField
{
    IReadOnlyList<string> ICsvField.Headers => Headers;

    public bool IsIgnore => Field == QcHistoryField.Ignore;

    public override string ToString() => Label;
}

/// <summary>One row of a QC log as Preview shows it: the record it adds, or why it is skipped.</summary>
public sealed record QcHistoryRow
{
    /// <summary>The row in the file (the header is row 1).</summary>
    public int RowNumber { get; init; }

    public DateTime? Date { get; init; }
    public string CheckName { get; init; } = string.Empty;

    /// <summary>The unit's check the row goes to; null for a check to add (<see cref="IsNewCheck"/>) or a skipped row.</summary>
    public QcCheck? Check { get; init; }

    /// <summary>The check is not on the unit and will be added (Add missing checks).</summary>
    public bool IsNewCheck { get; init; }

    public double? Value { get; init; }
    public string? PerformedBy { get; init; }
    public string? Notes { get; init; }

    /// <summary>Pass, Fail or Recorded against the check's limits (Recorded for a new check: it has none).</summary>
    public string Status { get; init; } = QualityControl.Recorded;

    public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

    public bool IsSkipped => Problems.Count > 0;

    /// <summary>"2021-03-04 · Water phantom: mean CT number".</summary>
    public string RecordText => $"{Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "(no date)"} · {CheckName.TextOr("(no check)")}";

    /// <summary>"1.2 · Pass · J. Lee".</summary>
    public string DetailText => string.Join(" · ", new[]
    {
        Value?.ToString("0.###", CultureInfo.CurrentCulture) ?? "no value", Status, PerformedBy.NullIfBlank(), IsNewCheck ? "new check" : null
    }.Where(t => t is not null));

    public string ActionText => IsSkipped ? "Skipped" : "Add";
    public string ProblemsText => string.Join(" ", Problems);
}

/// <summary>The checked rows of a QC log, and the checks Import adds for names the unit does not have.</summary>
public sealed record QcHistoryPlan(int UnitId, IReadOnlyList<QcHistoryRow> Rows, IReadOnlyList<string> NewChecks)
{
    public IReadOnlyList<QcHistoryRow> Ready => Rows.Where(r => !r.IsSkipped).ToList();

    public int Skipped => Rows.Count(r => r.IsSkipped);

    /// <summary>"840 records to add · 2 new checks · 3 rows skipped".</summary>
    public string Summary =>
        string.Join(" · ", new[]
        {
            Ready.Count == 0 ? "No records to add" : $"{Ready.Count.Plural("record")} to add",
            NewChecks.Count == 0 ? null : $"{NewChecks.Count.Plural("new check")}",
            Skipped == 0 ? null : $"{Skipped.Plural("row")} skipped"
        }.Where(t => t is not null));

    /// <summary>"2019-01-02 to 2026-12-01", or null with no record to add.</summary>
    public string? Span
    {
        get
        {
            var days = Ready.Where(r => r.Date is not null).Select(r => r.Date!.Value).ToList();
            return days.Count == 0 ? null : $"{days.Min():yyyy-MM-dd} to {days.Max():yyyy-MM-dd}";
        }
    }
}

/// <summary>
/// Import QC history… (QC.10): a client's old QC log (date, check, value, optionally who and a note) from a CSV file, so a check's
/// trend starts with years of history instead of nothing. Rows are matched to the unit's checks by name (retired ones too); a
/// name the unit lacks is skipped unless Add missing checks is on (then it becomes a daily check with no limits). A row already
/// stored (same check, day and value) or twice in the file is skipped. Each record's status is worked out from its check's limits,
/// and it is written as staff history (never Awaiting review). Uses the shared CSV import parts (<see cref="CsvMapping"/>, block #17).
/// </summary>
public static class QcHistoryImport
{
    /// <summary>The most rows one import takes (about 25 years of daily values for a few checks).</summary>
    public const int MaxRows = 50000;

    public static readonly IReadOnlyList<QcHistoryFieldInfo> Fields = new QcHistoryFieldInfo[]
    {
        new(QcHistoryField.Ignore, "(don't import)"),
        new(QcHistoryField.Date, "Date", "date", "day", "performed", "performeddate", "datetime", "when"),
        new(QcHistoryField.Check, "Check", "check", "checkname", "test", "qccheck", "measurement", "item", "parameter"),
        new(QcHistoryField.Value, "Value", "value", "result", "reading", "measured", "resultvalue"),
        new(QcHistoryField.PerformedBy, "Performed by", "performedby", "by", "technologist", "tech", "initials", "user", "operator"),
        new(QcHistoryField.Notes, "Notes", "notes", "note", "comment", "comments", "remarks"),
    };

    public static QcHistoryFieldInfo Info(QcHistoryField field) => Fields.First(f => f.Field == field);

    public static List<QcHistoryField> GuessMapping(IReadOnlyList<string> headers) =>
        CsvMapping.Guess(headers, Fields, Info(QcHistoryField.Ignore)).Select(f => f.Field).ToList();

    /// <summary>Why a mapping can't be previewed (no date or check column, a field chosen twice), or null.</summary>
    public static string? MappingProblem(IReadOnlyList<QcHistoryField> mapping)
    {
        if (!mapping.Contains(QcHistoryField.Date)) return "Choose the column with the date.";
        if (!mapping.Contains(QcHistoryField.Check)) return "Choose the column with the check's name.";
        return CsvMapping.ChosenTwiceProblem(mapping.Select(Info));
    }

    /// <summary>
    /// Checks every row against the unit's checks (<paramref name="checks"/>, retired ones included) and its stored records
    /// (<paramref name="stored"/>: check id, day and value). Pure.
    /// </summary>
    public static QcHistoryPlan Plan(int unitId, CsvTable table, IReadOnlyList<QcHistoryField> mapping, IReadOnlyList<QcCheck> checks,
        IEnumerable<(int CheckId, DateTime Day, double? Value)> stored, bool addMissingChecks, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(table);
        // An active check wins over a retired one of the same name.
        var byName = checks.OrderByDescending(c => c.Active).GroupBy(c => c.Name.Norm()).ToDictionary(g => g.Key, g => g.First());
        var names = checks.Where(c => c.Id is not null).ToDictionary(c => c.Id!.Value, c => c.Name.Norm());
        var seen = new HashSet<(string, DateTime, double?)>();
        foreach (var (checkId, day, value) in stored)
            if (names.TryGetValue(checkId, out var checkName)) seen.Add((checkName, day.Date, value));
        var newChecks = new List<string>();
        var rows = new List<QcHistoryRow>();

        for (var index = 0; index < table.Rows.Count && index < MaxRows; index++)
        {
            var cells = table.Rows[index];
            string? Get(QcHistoryField field) => CsvMapping.Cell(cells, mapping, field);
            var problems = new List<string>();

            var date = EquipmentImport.ParseDate(Get(QcHistoryField.Date), "Date", problems);
            if (date is null && problems.Count == 0) problems.Add("The row has no date.");
            else if (date > today.Date) problems.Add("The date is in the future.");

            var name = Get(QcHistoryField.Check) ?? string.Empty;
            QcCheck? check = null;
            var isNew = false;
            if (name.Length == 0) problems.Add("The row has no check.");
            else if (byName.TryGetValue(name.Norm(), out var found)) check = found;
            else if (addMissingChecks)
            {
                isNew = true;
                if (!newChecks.Any(n => n.Norm() == name.Norm())) newChecks.Add(name.Trim());
            }
            else problems.Add($"The unit has no check \"{name}\". Add it first, or tick Add missing checks.");

            double? value = null;
            if (Get(QcHistoryField.Value) is { } valueText)
            {
                if (DoseWorksheet.TryNumber(valueText, out var v)) value = v;
                else problems.Add($"Value \"{valueText}\" is not a number.");
            }
            else if (check?.HasLimits == true) problems.Add("The row has no value, and the check is judged against limits.");

            if (problems.Count == 0 && !seen.Add((name.Norm(), date!.Value, value)))
                problems.Add("Already recorded (same check, day and value).");

            rows.Add(new QcHistoryRow
            {
                RowNumber = index + 2, Date = date, CheckName = check?.Name ?? name.Trim(), Check = check, IsNewCheck = isNew, Value = value,
                PerformedBy = Get(QcHistoryField.PerformedBy), Notes = Get(QcHistoryField.Notes),
                Status = check is null ? QualityControl.Recorded : QualityControl.Evaluate(check, value), Problems = problems
            });
        }

        // A new check whose every row was skipped is not added.
        var used = rows.Where(r => !r.IsSkipped && r.IsNewCheck).Select(r => r.CheckName.Norm()).ToHashSet();
        return new QcHistoryPlan(unitId, rows, newChecks.Where(n => used.Contains(n.Norm())).ToList());
    }

    /// <summary>The unit's checks (retired ones too) and the check, day and value of each of its stored records, for <see cref="Plan"/>.</summary>
    public static (List<QcCheck> Checks, List<(int CheckId, DateTime Day, double? Value)> Stored) ReadUnit(int unitId) =>
        (QualityControl.ChecksFor(unitId, includeRetired: true),
            Db.Query("SELECT CheckID, PerformedDate, ResultValue FROM QcRecords WHERE UnitID = $u",
                r => (r.Int(0) ?? 0, r.Date(1) ?? DateTime.MinValue, r.Real(2)), ("$u", unitId)));

    /// <summary>
    /// Adds the plan's new checks (daily, no limits, added today) and its ready rows as QC records in one transaction (all or
    /// nothing), each audited and marked as imported (ImportedDate <paramref name="now"/>, ImportedBy <paramref name="by"/>, the account that imports).
    /// <paramref name="source"/> names the file in a row without Performed by and in the audit. Returns the records added.
    /// </summary>
    public static int Import(QcHistoryPlan plan, string source, DateTime now, string? by = null)
    {
        ClientAccess.EnsureCanEdit();
        var ready = plan.Ready;
        if (ready.Count == 0) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var ids = new Dictionary<string, int>();
        foreach (var name in plan.NewChecks)
        {
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO QcChecks (UnitID, Frequency, Name, CreatedDate, Active, WorkingDays)
                                                 VALUES ($u, $f, $n, $created, 1, $days)
                                                 """,
                ("$u", plan.UnitId), ("$f", QcCheck.Daily), ("$n", name), ("$created", now.Date), ("$days", QcWorkingDays.MondayToFriday));
            AuditTrail.Record(transaction, "QcCheck", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created, "Name", null, name);
            ids[name.Norm()] = id;
        }

        var fromFile = $"Imported from {source}";
        foreach (var row in ready)
        {
            var checkId = row.Check?.Id ?? ids[row.CheckName.Norm()];
            var id = (int)Db.Insert(transaction, """
                                                 INSERT INTO QcRecords (CheckID, UnitID, PerformedDate, PerformedBy, ResultValue, Status, Notes,
                                                                        ImportedDate, ImportedBy)
                                                 VALUES ($c, $u, $d, $by, $v, $s, $n, $imported, $importedBy)
                                                 """,
                ("$c", checkId), ("$u", plan.UnitId), ("$d", row.Date!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                ("$by", row.PerformedBy.NullIfBlank() ?? fromFile), ("$v", row.Value), ("$s", row.Status), ("$n", row.Notes.NullIfBlank()),
                ("$imported", now), ("$importedBy", by.NullIfBlank()));
            AuditTrail.Record(transaction, "QcRecord", id.ToString(CultureInfo.InvariantCulture), AuditTrail.Created,
                "Value", null, (row.Value?.ToString("R", CultureInfo.InvariantCulture) ?? "(none)") + $" (imported from {source})");
        }

        transaction.Commit();
        return ready.Count;
    }
}
