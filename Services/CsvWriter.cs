using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>
/// Writes CSV that Excel, LibreOffice and statistics packages all open. Fields are quoted when needed, and text
/// that a spreadsheet could read as a formula (a leading =, +, - or @) is prefixed with an apostrophe so it stays text.
/// </summary>
public static class CsvWriter
{
    public static string Build(IEnumerable<string> headers, IEnumerable<IEnumerable<string?>> rows)
    {
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(",", headers.Select(Field)));
        foreach (var row in rows)
            builder.AppendLine(string.Join(",", row.Select(Field)));
        return builder.ToString();
    }

    /// <summary>Text a spreadsheet could read as a formula (a leading =, +, -, @, tab or return) gets a leading apostrophe; numbers stay.</summary>
    public static string Guard(string? value)
    {
        var text = value ?? string.Empty;
        // Negative numbers (a value of -2.1) are left alone so they stay numeric in a spreadsheet.
        var isNumber = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
        if (!isNumber && text.Length > 0 && "=+-@\t\r".Contains(text[0], StringComparison.Ordinal))
            text = "'" + text;
        return text;
    }

    public static string Field(string? value)
    {
        var text = Guard(value);
        var needsQuotes = text.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
        return needsQuotes ? "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : text;
    }

    public static string Number(double? value, int decimals = 4) =>
        value is { } v ? v.ToString("F" + decimals, CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>
    /// ADM.01: audit trail entries, one row each: the time (local, and UTC for an auditor comparing machines), user, record kind
    /// and ID, action, field, old and new value.
    /// </summary>
    public static string AuditTrail(IEnumerable<Olympus_2.Models.Audit.AuditEntry> entries) => Build(AuditTrailHeaders, AuditTrailRows(entries));

    /// <summary>The audit trail's columns (the CSV's, and Copy and Print of the list).</summary>
    public static readonly string[] AuditTrailHeaders = { "Time", "Time (UTC)", "User", "Record", "Record ID", "Action", "Field", "Old value", "New value" };

    public static IEnumerable<string?[]> AuditTrailRows(IEnumerable<Olympus_2.Models.Audit.AuditEntry> entries) =>
        entries.Select(e => new string?[]
        {
            e.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            e.At.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            e.UserName, e.Entity, e.EntityId, e.Action, e.Field, e.OldValue, e.NewValue
        });

    /// <summary>Units, one row each (pass only the units the reader may see).</summary>
    public static string UnitList(IEnumerable<Units> units) => Build(
        new[] { "Site ID", "Unit ID", "Modality", "Make", "Model", "Serial number", "Room", "Local ID", "Last tested", "Status", "Next due interval (months)" },
        units.Select(u => new string?[]
        {
            u.SiteID?.ToString(CultureInfo.InvariantCulture), u.id?.ToString(CultureInfo.InvariantCulture), u.Modality, u.Make,
            u.Model, u.SerialNumber, u.Room, u.LocalID,
            u.LastTested?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), u.CurrentStatus,
            u.TestIntervalMonths?.ToString(CultureInfo.InvariantCulture)
        }));

    /// <summary>
    /// Stored results, one row per result, for the given units (or all when null). The last column says which were imported from before
    /// Olympus, by whom and when (Q37); it is empty for a test done in Olympus.
    /// </summary>
    public static string Results(IReadOnlyCollection<int>? unitIds) => Build(
        new[] { "Unit ID", "Session ID", "Test date", "Test ID", "Test name", "Section", "Method", "Value", "Unit", "Status", "Limit min", "Limit max", "Imported" },
        TestManager.GetResults(unitIds).Select(p => new string?[]
        {
            p.UnitId.ToString(CultureInfo.InvariantCulture), p.SessionId.ToString(CultureInfo.InvariantCulture),
            p.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), p.TestId, p.TestName, p.Section, p.Method,
            Number(p.Value, p.Decimals), p.Unit, p.Status, Number(p.LimitMin, p.Decimals), Number(p.LimitMax, p.Decimals), p.ImportedText
        }));
}
