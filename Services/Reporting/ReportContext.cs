using System;
using System.Collections.Generic;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Services.Reporting;

/// <summary>A follow-up listed in a test report.</summary>
public sealed record ReportFollowUp(string Title, string? Severity, bool IsOpen, DateTime? DueDate);

/// <summary>One point of a reading's history for a chart in a test report.</summary>
public sealed record ReportHistoryPoint(DateTime Date, double? Value, string? Status);

/// <summary>
/// Everything a test report needs, as plain data: no database access. Built by the report context builder,
/// used by the renderer and the block renderers.
/// </summary>
public sealed record ReportContext
{
    /// <summary>The site of the unit.</summary>
    public Sites Site { get; init; } = new();

    /// <summary>The unit that was tested.</summary>
    public Units Unit { get; init; } = new();

    /// <summary>The test session the report is about.</summary>
    public TestSession Session { get; init; } = new();

    /// <summary>The resolved suite of the test session; null for an unlinked legacy session.</summary>
    public ResolvedSuite? Suite { get; init; }

    /// <summary>Labels and criteria for readings, also for an unlinked legacy session.</summary>
    public TestProtocol? Protocol { get; init; }

    /// <summary>The name of the release the test session ran under.</summary>
    public string? ReleaseName { get; init; }

    /// <summary>The previous test session of the unit, if any.</summary>
    public TestSession? Previous { get; init; }

    /// <summary>The follow-ups to list.</summary>
    public IReadOnlyList<ReportFollowUp> FollowUps { get; init; } = Array.Empty<ReportFollowUp>();

    /// <summary>History points for each chart block, by block id.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<ReportHistoryPoint>> History { get; init; } =
        new Dictionary<string, IReadOnlyList<ReportHistoryPoint>>();

    /// <summary>The key images to show.</summary>
    public IReadOnlyList<ReportImage> KeyImages { get; init; } = Array.Empty<ReportImage>();

    /// <summary>The practice brand for the letterhead.</summary>
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;

    /// <summary>Who makes the PDF.</summary>
    public string? UserName { get; init; }

    /// <summary>The credentials of who makes the PDF.</summary>
    public string? UserCredentials { get; init; }

    /// <summary>The current date and time.</summary>
    public DateTime Now { get; init; } = DateTime.Now;

    /// <summary>
    /// PNG bytes keyed formula:&lt;testId&gt;, work:&lt;testId&gt;, chart:&lt;blockId&gt;, step:&lt;stored path&gt; and
    /// image:&lt;stored path&gt; (template images).
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> Bitmaps { get; init; } = new Dictionary<string, byte[]>();

    /// <summary>The layout being drawn; set only by the renderer.</summary>
    public ReportLayout Layout { get; init; } = new();

    /// <summary>The options of this render; set only by the renderer.</summary>
    public RenderOptions Options { get; init; } = new();
}
