using System;
using System.Globalization;

namespace Olympus_2.Models.Testing;

/// <summary>
/// An imported test (Q37, glossary "Imported test"): past results read from a spreadsheet or from the report of the company that tested
/// the unit before. It was not done in Olympus: it has no signature, no review and no readings, it is never changed or signed here, and
/// every place that shows it says who imported it and when. The physicist and the date are kept as the source gives them.
/// </summary>
public sealed partial class TestSession
{
    /// <summary>The <see cref="Status"/> of an imported test: neither a draft nor a test completed in Olympus.</summary>
    public const string Imported = "Imported";

    public bool IsImported => Status == Imported;

    /// <summary>The import it came with (<c>PastResultImports</c>); null when that record is gone.</summary>
    public int? ImportId { get; set; }

    /// <summary>When it was imported (UTC).</summary>
    public DateTime? ImportedDate { get; set; }

    /// <summary>The account that imported it, and its name as it was then.</summary>
    public int? ImportedByUserId { get; set; }

    public string? ImportedBy { get; set; }

    /// <summary>The test date as the source writes it ("3/4/2021"); <see cref="TestDate"/> is the day it was read as.</summary>
    public string? OriginalDateText { get; set; }

    /// <summary>"Imported by Dr Test on 2026-12-15", or null for a test done in Olympus.</summary>
    public string? ImportedText => IsImported ? ImportedTextOf(ImportedBy, ImportedDate) : null;

    /// <summary>"Imported by Dr Test on 2026-12-15" (the day on this computer's clock); without a name "Imported on 2026-12-15".</summary>
    public static string ImportedTextOf(string? by, DateTime? at)
    {
        var day = at is { } d ? " on " + DateTime.SpecifyKind(d, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty;
        return (string.IsNullOrWhiteSpace(by) ? "Imported" : $"Imported by {by.Trim()}") + day;
    }
}
