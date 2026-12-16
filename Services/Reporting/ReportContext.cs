using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Services.Reporting;

/// <summary>A follow-up listed in a test report.</summary>
public sealed record ReportFollowUp(string Title, string? Severity, bool IsOpen, string? TestId = null);

/// <summary>
/// RPT.13: what happened at the unit since the previous test session, beside the result changes (which the renderer works out from
/// the two sessions): follow-ups opened and closed since then, and units added at the site.
/// </summary>
public sealed record ReportSinceLastVisit(DateTime PreviousDate, int FollowUpsOpened, int FollowUpsClosed, int UnitsAdded);

/// <summary>RPT.16: the site's primary contact for the cover page and the <c>{site.contact…}</c> tokens.</summary>
public sealed record ReportSiteContact(string Name, string? Role, string? Email, string? Phone);

/// <summary>
/// The approved peer review of a test session (D306): who approved it, when, with what comment, and the trainee who tested it
/// when it was a supervised trainee's test (null otherwise).
/// </summary>
public sealed record ReportReview(string ReviewedBy, DateTime ReviewedDate, string? Comment, string? TestedBy);

/// <summary>One point of a reading's history for a chart in a test report.</summary>
public sealed record ReportHistoryPoint(DateTime Date, double? Value, string? Status)
{
    /// <summary>"Imported by Dr Test on 2026-12-15" when the point is of an imported test (Q37), else null.</summary>
    public string? ImportedText { get; init; }
}

/// <summary>One column of a printed page table: the header text (label, then the unit in brackets) and the column kind.</summary>
public sealed record ReportPageColumn(string Id, string Header, string Kind);

/// <summary>One used row of a printed page table: the row label (fixed row label, or the row number of an open table) and one text per column.</summary>
public sealed record ReportPageRow(string Label, IReadOnlyList<string> Cells);

/// <summary>A page table as printed: the title, the row label column header, the columns and the used rows only.</summary>
public sealed record ReportPageGrid(string Title, string RowHeader, IReadOnlyList<ReportPageColumn> Columns, IReadOnlyList<ReportPageRow> Rows);

/// <summary>A page cell as printed: its label (with unit) and its value text.</summary>
public sealed record ReportPageValue(string Label, string Value);

/// <summary>An input page as printed under a test: its name, its tables and its page cells (label and value).</summary>
public sealed record ReportPageTable(string PageId, string PageName, IReadOnlyList<ReportPageGrid> Tables, IReadOnlyList<ReportPageValue> Cells);

/// <summary>
/// RPT.18: one table of a dose report or annual summary for a Document Table block: column headers, rows of cell texts, relative column
/// widths (null: equal), the cells printed in the fail colour (row, column) and the text printed when there are no rows.
/// </summary>
public sealed record ReportDocumentTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    public IReadOnlyList<double>? Widths { get; init; }
    public IReadOnlyCollection<(int Row, int Column)> Warn { get; init; } = Array.Empty<(int, int)>();
    public string? EmptyText { get; init; }

    /// <summary>A one-column table of lines; blank lines are left out.</summary>
    public static ReportDocumentTable Lines(string header, IEnumerable<string?> lines, string? emptyText = null) =>
        new(new[] { header }, lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => (IReadOnlyList<string>)new[] { l!.Trim() }).ToList())
        { EmptyText = emptyText };
}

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

    /// <summary>Input pages to print by readings block id, then by suite test id (case-insensitive); see <see cref="PagesFor"/>.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>> Pages { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<ReportPageTable>>>();

    /// <summary>The pages the readings block prints under the test; empty when there are none.</summary>
    public IReadOnlyList<ReportPageTable> PagesFor(string blockId, string testId) =>
        Pages.TryGetValue(blockId, out var byTest) && byTest.TryGetValue(testId, out var list) ? list : Array.Empty<ReportPageTable>();

    /// <summary>
    /// The unit's attribute values as suite formulas read them through <c>{unit.key}</c> (yes/no fields are true/false), for a
    /// block's <c>when</c> and the data chart. Built once by the report context builder; empty when unknown.
    /// </summary>
    public IReadOnlyDictionary<string, UnitAttributeValue> UnitAttributes { get; init; } =
        new Dictionary<string, UnitAttributeValue>(StringComparer.Ordinal);

    /// <summary>
    /// The session's input page values (stored entries plus calculated cells) by page id, for the page table and data chart
    /// blocks; null until the renderer prepares them (<see cref="ReportPageData.Prepare"/>), and for a session without a suite.
    /// </summary>
    public IReadOnlyDictionary<string, PageSlots>? Slots { get; init; }

    /// <summary>
    /// The QuestPDF section the page number tokens count within, when a cover page makes the body's numbering start at 1;
    /// null to count every page of the document. Set only by the renderer.
    /// </summary>
    public string? PageSection { get; init; }

    /// <summary>Pages to take off the printed page number and count (a cover before turned pages, RPT.08); set only by the renderer.</summary>
    public int PageOffset { get; init; }

    /// <summary>The key images to show.</summary>
    public IReadOnlyList<ReportImage> KeyImages { get; init; } = Array.Empty<ReportImage>();

    /// <summary>The practice brand for the letterhead.</summary>
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;

    /// <summary>
    /// The handwritten signature picture of the user who signed the session (PNG), or null: set only when the session is signed
    /// and the signer has uploaded one, so it never prints on an unsigned draft.
    /// </summary>
    public byte[]? SignatureImage { get; init; }

    /// <summary>Why this PDF has no certificate signature although the signer has a certificate (Q88); the signature block prints it.</summary>
    public string? CertificateNote { get; init; }

    /// <summary>The approved peer review of the session (<c>{review.by}</c>, <c>{review.date}</c>, the supervised line); null when none.</summary>
    public ReportReview? Review { get; init; }

    /// <summary>The email of the user who signed the session (<c>{session.signedEmail}</c>).</summary>
    public string? SignedEmail { get; init; }

    /// <summary>The email of the session's physicist (<c>{session.physicistEmail}</c>).</summary>
    public string? PhysicistEmail { get; init; }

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

    /// <summary>The test session's sync Uid, for the verification QR code (RPT.04); null when no block needs it.</summary>
    public string? SessionUid { get; init; }

    /// <summary>The standard finding that fits each failed test, by test id (RPT.06); empty when no block needs them.</summary>
    public IReadOnlyDictionary<string, StandardFinding> StandardTexts { get; init; } =
        new Dictionary<string, StandardFinding>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Follow-ups and units since the previous test session (RPT.13); null when no block needs it or there is none.</summary>
    public ReportSinceLastVisit? SinceLastVisit { get; init; }

    /// <summary>The shared texts by name (RPT.07) for the Shared Text blocks; empty when no block needs them.</summary>
    public IReadOnlyDictionary<string, string> Snippets { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>The site's own picture (its logo) as PNG or JPEG bytes, for a co-branded cover (RPT.16); null when none or not needed.</summary>
    public byte[]? SiteLogo { get; init; }

    /// <summary>The site's primary contact (RPT.16); null when none or not needed.</summary>
    public ReportSiteContact? SiteContact { get; init; }

    /// <summary>
    /// RPT.18: the values of a dose report or annual summary by token name (<c>dose.*</c>, <c>annual.*</c>); empty for a test report.
    /// </summary>
    public IReadOnlyDictionary<string, string> DocumentValues { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>RPT.18: the tables of a dose report or annual summary by name, for the Document Table blocks; empty for a test report.</summary>
    public IReadOnlyDictionary<string, ReportDocumentTable> DocumentTables { get; init; } =
        new Dictionary<string, ReportDocumentTable>(StringComparer.Ordinal);

    /// <summary>RPT.18: the PDF title of a dose report or annual summary; null for a test report (its title comes from the session).</summary>
    public string? DocumentTitle { get; init; }

    /// <summary>The layout being drawn; set only by the renderer.</summary>
    public ReportLayout Layout { get; init; } = new();

    /// <summary>The options of this render; set only by the renderer.</summary>
    public RenderOptions Options { get; init; } = new();
}
