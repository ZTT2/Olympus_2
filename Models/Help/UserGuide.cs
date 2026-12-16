using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Olympus_2.Data;
using Olympus_2.Models.Cbt;

namespace Olympus_2.Models.Help;

/// <summary>A place in the user guide: a guide file of docs/user-guide (such as "equipment-manager.md") and an optional heading anchor.</summary>
public sealed record UserGuideLink(string File, string? Anchor = null);

/// <summary>
/// The user guide (glossary: User guide): the Markdown files of docs/user-guide, embedded in the assembly ("UserGuide.&lt;file&gt;"),
/// and the one map from a page (and from a dialog that has a section of its own) to its guide. F1 opens the guide of the page
/// on screen, or of the open dialog when the map has one. Pure: no UI types.
/// </summary>
public static class UserGuide
{
    /// <summary>The index of the guides, shown where a page has no guide of its own.</summary>
    public const string IndexFile = "README.md";

    /// <summary>Each page's guide. Every page the sidebar or the account menu opens is here (<c>UserGuideTests</c>).</summary>
    public static readonly IReadOnlyDictionary<ApplicationPageNames, UserGuideLink> Pages = new Dictionary<ApplicationPageNames, UserGuideLink>
    {
        [ApplicationPageNames.Dashboard] = new("dashboard.md"),
        [ApplicationPageNames.Boards] = new("boards.md"),
        [ApplicationPageNames.Messages] = new("messages.md"),
        [ApplicationPageNames.Compliance] = new("compliance.md"),
        [ApplicationPageNames.Logbook] = new("compliance.md", "logbook"),
        [ApplicationPageNames.EquipmentManager] = new("equipment-manager.md"),
        [ApplicationPageNames.SiteWorkspace] = new("site-workspace.md"),
        [ApplicationPageNames.QualityControl] = new("daily-qc.md"),
        [ApplicationPageNames.FollowUps] = new("follow-ups.md"),
        [ApplicationPageNames.HealthSystems] = new("health-systems.md"),
        [ApplicationPageNames.ServiceAgreements] = new("agreements.md"),
        [ApplicationPageNames.TestEquipment] = new("test-equipment.md"),
        [ApplicationPageNames.Shielding] = new("shielding.md"),
        [ApplicationPageNames.Dosimetry] = new("dosimetry.md"),
        [ApplicationPageNames.DicomViewer] = new("dicom-viewer.md"),
        [ApplicationPageNames.Resource] = new("resources.md"),
        [ApplicationPageNames.TestSuites] = new("test-suites.md"),
        [ApplicationPageNames.ReportTemplates] = new("report-templates.md"),
        [ApplicationPageNames.Simulation] = new("simulation.md"),
        [ApplicationPageNames.SimPhysics] = new(IndexFile, "pages"),
        [ApplicationPageNames.SimMed] = new("sim-med.md"),
        [ApplicationPageNames.Cbt] = new("cbt.md"),
        [ApplicationPageNames.ClientDashboard] = new("client-dashboard.md"),
        [ApplicationPageNames.ClientReportViewer] = new("client-report-viewer.md"),
        [ApplicationPageNames.DailyQc] = new("daily-qc.md", "daily-qc-for-site-technologists"),
        [ApplicationPageNames.Settings] = new("settings.md"),
        [ApplicationPageNames.Admin] = new("admin.md"),
    };

    /// <summary>
    /// Dialogs with a guide section of their own, by the dialog's view model type name. F1 in one of them opens that section instead
    /// of the page's guide; the innermost such dialog wins (the testing dialog inside the survey opens the testing section).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, UserGuideLink> Dialogs = new Dictionary<string, UserGuideLink>(StringComparer.Ordinal)
    {
        ["TestSessionEditorViewModel"] = new("equipment-manager.md", "start-a-test"),
        ["SiteSurveyViewModel"] = new("site-workspace.md", "visit-a-site"),
    };

    /// <summary>
    /// The guide for F1: the first of <paramref name="dialogs"/> (innermost first) that has a section, else the page's guide, else the index.
    /// </summary>
    public static UserGuideLink For(ApplicationPageNames? page, IEnumerable<string>? dialogs = null)
    {
        foreach (var dialog in dialogs ?? [])
            if (Dialogs.TryGetValue(dialog, out var section)) return section;
        return page is { } p && Pages.TryGetValue(p, out var link) ? link : new UserGuideLink(IndexFile);
    }

    /// <summary>The embedded guide file's Markdown, or null when it is not in this build.</summary>
    public static string? Load(string file)
    {
        using var stream = typeof(UserGuide).Assembly.GetManifestResourceStream("UserGuide." + file);
        if (stream is null) return null;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>A heading's anchor as GitHub makes it: lower case, punctuation dropped (letters, digits, spaces, '-' and '_' kept), spaces to '-'.</summary>
    public static string Slug(string heading)
    {
        var text = new StringBuilder();
        foreach (var c in heading.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_') text.Append(c);
            else if (c == ' ') text.Append('-');
        }
        return text.ToString();
    }

    private static readonly Regex Image = new(@"!\[[^\]]*\]\([^)]*\)", RegexOptions.CultureInvariant);
    private static readonly Regex LocalLink = new(@"\[([^\]]+)\]\((?!https?://)[^)]*\)", RegexOptions.CultureInvariant);
    private static readonly Regex CellSplit = new(@"(?<!\\)\|", RegexOptions.CultureInvariant);
    private static readonly Regex TableRule = new(@"^\|?[\s:\-|]+\|?$", RegexOptions.CultureInvariant);
    private static readonly Regex DeepHeading = new(@"^#{4,6}\s", RegexOptions.CultureInvariant);

    /// <summary>
    /// A guide's Markdown made fit for the CBT text view (<see cref="CbtMarkdown"/>), which knows headings, lists, paragraphs and
    /// inline styles only: a table row becomes a bullet ("**first cell**: other cells"), a code block line its own code paragraph,
    /// a link to another guide its text, a rule or picture nothing, a quote its text, and #### headings ### ones.
    /// </summary>
    public static string ForViewer(string markdown)
    {
        var lines = new List<string>();
        var inCode = false;
        var tableRow = 0;
        foreach (var raw in markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                inCode = !inCode;
                lines.Add(string.Empty);
                continue;
            }
            if (inCode)
            {
                if (trimmed.Length == 0) continue;
                lines.Add(trimmed.Contains('`') ? trimmed : $"`{trimmed}`");
                lines.Add(string.Empty);
                continue;
            }
            if (trimmed.StartsWith('|'))
            {
                tableRow++;
                if (tableRow == 1) lines.Add(string.Empty); // a table starts a new block
                if (tableRow == 1 || TableRule.IsMatch(trimmed)) continue; // the header row and the rule under it
                lines.Add(TableBullet(trimmed));
                continue;
            }
            tableRow = 0;
            if (trimmed is "---" or "***" or "___")
            {
                lines.Add(string.Empty);
                continue;
            }
            if (trimmed.StartsWith("> ", StringComparison.Ordinal) || trimmed == ">") trimmed = trimmed.TrimStart('>').TrimStart();
            if (DeepHeading.IsMatch(trimmed)) trimmed = "###" + trimmed.TrimStart('#');
            lines.Add(LocalLink.Replace(Image.Replace(trimmed, string.Empty), "$1"));
        }
        return string.Join("\n", lines);
    }

    private static string TableBullet(string row)
    {
        var cells = CellSplit.Split(row.Trim().Trim('|')).Select(c => LocalLink.Replace(c.Trim().Replace("\\|", "|"), "$1"))
            .Where(c => c.Length > 0).ToList();
        if (cells.Count == 0) return string.Empty;
        var first = cells[0].StartsWith("**", StringComparison.Ordinal) ? cells[0] : $"**{cells[0]}**";
        return cells.Count == 1 ? $"- {first}" : $"- {first}: {string.Join(" · ", cells.Skip(1))}";
    }

    /// <summary>The index of the heading block whose anchor is <paramref name="anchor"/>, or -1.</summary>
    public static int IndexOfAnchor(IReadOnlyList<CbtTextBlock> blocks, string? anchor)
    {
        if (string.IsNullOrEmpty(anchor)) return -1;
        for (var i = 0; i < blocks.Count; i++)
        {
            if (blocks[i].Kind is not (CbtTextBlockKind.Heading1 or CbtTextBlockKind.Heading2 or CbtTextBlockKind.Heading3)) continue;
            if (Slug(string.Concat(blocks[i].Spans.Select(s => s.Text))) == anchor) return i;
        }
        return -1;
    }
}
