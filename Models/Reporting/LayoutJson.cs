using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Reporting;

/// <summary>One problem found while reading a layout's JSON: where, a short code and a readable message.</summary>
public sealed record LayoutJsonIssue(string Path, string Code, string Message);

/// <summary>The outcome of reading a layout's JSON: the layout (null when refused) and the errors.</summary>
public sealed class LayoutJsonReadResult
{
    /// <summary>The layout, or null when the text was refused.</summary>
    public ReportLayout? Layout { get; init; }

    /// <summary>Why the text was refused; empty when it was read.</summary>
    public IReadOnlyList<LayoutJsonIssue> Errors { get; init; } = Array.Empty<LayoutJsonIssue>();
}

/// <summary>Reads and writes the stored JSON of a test report template version.</summary>
public static class LayoutJson
{
    /// <summary>Reads a layout from JSON; bad text gives errors, not an exception.</summary>
    public static LayoutJsonReadResult Read(string json) => throw new NotImplementedException();

    /// <summary>The layout as readable JSON.</summary>
    public static string Write(ReportLayout layout) => throw new NotImplementedException();

    /// <summary>The layout as canonical JSON (fixed order, no spaces), the text the content hash is computed over.</summary>
    public static string Canonical(ReportLayout layout) => throw new NotImplementedException();

    /// <summary>The lower-case hex SHA-256 of the canonical text, as for a suite version.</summary>
    public static string ComputeHash(string canonical) => throw new NotImplementedException();
}
