using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services.Reporting.Blocks;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SkiaSharp;

namespace Olympus_2.Services.Reporting;

/// <summary>Makes the PDF of a test report from a layout (a template version) and a report context.</summary>
public static class ReportRenderer
{
    private const string Ink = "#111113";
    private const string FallbackFont = "Lato";

    // The block renderers of the render running on this thread (null outside a render), and whether the render
    // is the second, "probing" pass that checks each block alone so a failing block can be drawn as a box.
    [ThreadStatic] private static IReadOnlyDictionary<string, IBlockRenderer>? _renderers;
    [ThreadStatic] private static bool _probing;

    // The last-resort pass: no header and no footer, margins clamped, a notice at the top of the body.
    [ThreadStatic] private static bool _fallback;
    [ThreadStatic] private static string? _notice;

    // Which part of the page the blocks being composed belong to (a probe of a body block adds the real header and footer).
    [ThreadStatic] private static PageRegion _region;

    private enum PageRegion { Body, Header, Footer, Cover }

    // How many cover pages the document being built has so far: each gives its body a numbering section of its own.
    [ThreadStatic] private static int _covers;

    private const string CoverType = "coverPage";

    // Header and footer blocks that failed their own probe: the real page boxes them, so a body probe leaves them out.
    [ThreadStatic] private static HashSet<ReportBlock>? _failedChrome;
    [ThreadStatic] private static bool _inProbeChrome;

    private static readonly ConcurrentDictionary<string, bool> FontInstalled = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Makes the PDF of one test report. A failing block is drawn as a visible box; the report is still made.</summary>
    public static byte[] Render(ReportLayout layout, ReportContext context, RenderOptions options)
        => Render(layout, context, options, Registry);

    /// <summary>Makes one PDF of several test reports, each with its own layout and context.</summary>
    public static byte[] RenderCombined(IReadOnlyList<(ReportLayout Layout, ReportContext Context)> reports, string title, RenderOptions options)
    {
        if (reports.Count == 0) throw new ArgumentException("There are no tests to put in the report.", nameof(reports));
        var first = reports[0].Context;
        var metadata = new DocumentMetadata
        {
            Title = title,
            Author = first.Session.Physicist ?? "Olympus",
            Subject = first.Site.Name ?? "Site visit",
            Creator = first.Letterhead.CreatorName,
            Producer = "Olympus (QuestPDF)"
        };
        return RenderDocument(reports.Select(r => (r.Layout, ReportPageData.Prepare(r.Context with { Layout = r.Layout, Options = options }, r.Layout))).ToList(),
            metadata, Registry);
    }

    internal static byte[] Render(ReportLayout layout, ReportContext context, RenderOptions options,
        IReadOnlyDictionary<string, IBlockRenderer> renderers)
    {
        var ctx = ReportPageData.Prepare(context with { Layout = layout, Options = options }, layout);
        var metadata = new DocumentMetadata
        {
            Title = ctx.DocumentTitle ?? $"{ctx.Session.TestType} – {ExportService.UnitLabel(ctx.Unit)}",
            Author = ctx.Session.Physicist ?? "Olympus",
            Subject = ctx.DocumentTitle is null ? $"{ctx.Site.Name} – {ExportService.UnitLabel(ctx.Unit)}" : ctx.Site.Name ?? "Olympus",
            Creator = ctx.Letterhead.CreatorName,
            Producer = "Olympus (QuestPDF)"
        };
        return RenderDocument(new[] { (layout, ctx) }, metadata, renderers);
    }

    /// <summary>The gap above a heading that follows another block in a columns cell, in points.</summary>
    internal const float CellSectionGap = 12f;

    /// <summary>The gap between a heading in a columns cell and the block under it, in points.</summary>
    internal const float CellHeadingGap = 4f;

    /// <summary>The gap between two blocks of the body, in points.</summary>
    internal const float BodyBlockGap = 14f;

    /// <summary>The space above and below the body, inside the margins, in points.</summary>
    internal const float BodyPadding = 10f;

    /// <summary>The page region a block picture is drawn for (the report designer canvas's block pictures).</summary>
    internal enum PictureRegion { Body, Header, Footer, Cover }

    /// <summary>
    /// Sets up the page of a block picture: the template's font and base size on white paper, with no margin (the picture is the
    /// block alone, at the width it has in the report).
    /// </summary>
    internal static void ConfigurePicturePage(PageDescriptor page, PageSettings settings)
    {
        page.Margin(0);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(s => s.FontSize((float)settings.BaseSize).FontColor(Ink).FontFamily(ResolveFont(settings.Font)));
    }

    /// <summary>Draws one block for a block picture, as in the report (not probing: a failing block throws to the picture's caller).</summary>
    internal static void ComposePicture(IContainer container, ReportBlock block, ReportContext context) => DrawBlock(container, block, context);

    /// <summary>
    /// Runs <paramref name="generate"/> (a block picture's document generation, which calls <see cref="ComposePicture"/>) with the
    /// renderer state of a normal pass in the given region, then puts the state back. Thread-safe: the state is per thread.
    /// </summary>
    internal static T InPictureState<T>(PictureRegion region, Func<T> generate)
    {
        TestReportService.Configure();
        var renderers = _renderers;
        var probing = _probing;
        var fallback = _fallback;
        var previous = _region;
        _renderers = Registry;
        _probing = false;
        _fallback = false;
        _region = region switch
        {
            PictureRegion.Header => PageRegion.Header,
            PictureRegion.Footer => PageRegion.Footer,
            PictureRegion.Cover => PageRegion.Cover,
            _ => PageRegion.Body
        };
        try { return generate(); }
        finally
        {
            _renderers = renderers;
            _probing = probing;
            _fallback = fallback;
            _region = previous;
        }
    }

    /// <summary>Draws a list of blocks one under the other (used by the columns block).</summary>
    internal static void ComposeBlocks(IContainer container, IReadOnlyList<ReportBlock> blocks, ReportContext context)
    {
        var kept = blocks.Where(b => !LeftOut(b, context)).ToList();

        // A sole block gets the whole cell, so a panel fills the row's height and a badge can centre in it.
        if (kept.Count == 1)
        {
            DrawBlock(container, kept[0], context);
            return;
        }

        // Blocks in a cell stack without a gap (a template spaces them with spacers), except that a heading after another
        // block gets the gap of a new section above it and a small one below it, as in the body.
        container.Column(col =>
        {
            for (var i = 0; i < kept.Count; i++)
            {
                var block = kept[i];
                var top = i > 0 && block.Type == "heading" ? CellSectionGap : 0f;
                var bottom = block.Type == "heading" && i + 1 < kept.Count ? CellHeadingGap : 0f;
                col.Item().PaddingTop(top).PaddingBottom(bottom).Element(c => DrawBlock(c, block, context));
            }
        });
    }

    // The one place the registry of block renderers is read.
    private static IReadOnlyDictionary<string, IBlockRenderer> Registry => _renderers ?? BlockRenderers.ByType;

    private static byte[] RenderDocument(IReadOnlyList<(ReportLayout Layout, ReportContext Context)> pages,
        DocumentMetadata metadata, IReadOnlyDictionary<string, IBlockRenderer> renderers)
    {
        TestReportService.Configure();
        var previousRenderers = _renderers;
        var previousProbing = _probing;
        var previousFallback = _fallback;
        var previousNotice = _notice;
        var previousRegion = _region;
        _renderers = renderers;
        try
        {
            _fallback = false;
            _region = PageRegion.Body;
            _failedChrome = new HashSet<ReportBlock>();
            _inProbeChrome = false;
            try
            {
                _probing = false;
                return Build(pages, metadata);
            }
            catch (Exception ex)
            {
                LogService.Warn("The test report could not be made in one pass; checking each block on its own.", ex);
            }

            Exception failure;
            try
            {
                _probing = true;
                return Build(pages, metadata);
            }
            catch (Exception ex)
            {
                LogService.Warn("The test report could not be laid out with its header and footer; making it without them.", ex);
                failure = ex;
            }

            // Last resort: only this pass may throw to the caller.
            _probing = true;
            _fallback = true;
            _notice = NoticeText(failure);
            return Build(pages, metadata);
        }
        finally
        {
            _renderers = previousRenderers;
            _probing = previousProbing;
            _fallback = previousFallback;
            _notice = previousNotice;
            _region = previousRegion;
            _failedChrome = null;
            _inProbeChrome = false;
        }
    }

    private static string NoticeText(Exception failure) =>
        $"This test report could not be laid out as designed: {ShortMessage(failure)}";

    // Layout exceptions carry long, multi-line dumps; the printed box shows the first line only.
    private static string ShortMessage(Exception failure)
    {
        var message = failure.Message.Split('\n', '\r')[0].Trim();
        return message.Length > 200 ? message[..200] + "..." : message;
    }

    private static byte[] Build(IReadOnlyList<(ReportLayout Layout, ReportContext Context)> pages, DocumentMetadata metadata)
    {
        using var ms = new MemoryStream();
        _covers = 0;
        _report = 0;
        _sectionsKnown = true;
        var document = Document.Create(doc =>
            {
                foreach (var (layout, context) in pages) ComposePage(doc, layout, context);
            })
            .WithMetadata(metadata);
        // RPT.17: an archive-ready PDF (PDF/A-2b: fonts embedded, document properties set) when every report asks for it.
        if (pages.Count > 0 && pages.All(p => p.Layout.Page.ArchivePdf && !p.Context.Options.NoArchive))
            document = document.WithSettings(new DocumentSettings { PDFA_Conformance = PDFA_Conformance.PDFA_2B });
        try { document.GeneratePdf(ms); }
        finally { _sectionsKnown = false; }
        return ms.ToArray();
    }

    private static void ComposePage(IDocumentContainer doc, ReportLayout layout, ReportContext context)
    {
        _report++;
        // A cover page block first in the body gets a page of its own, without header and footer; the body's page
        // numbers then count from the page after it.
        if (CoverOf(layout, context) is { } cover)
        {
            ComposeCover(doc, layout, cover, context);
            context = context with { PageSection = "olympus-body-" + (++_covers).ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }

        // RPT.08: a page break that turns the pages starts a new run of pages in that orientation. With more than one run, a
        // cover's numbering section becomes a page offset (a section can't span runs).
        var runs = OrientationRuns(layout);
        if (runs.Count > 1)
        {
            var offset = context.PageSection is null ? 0 : 1;
            foreach (var (orientation, blocks) in runs)
            {
                var turned = context with { PageSection = null, PageOffset = offset, Layout = WithOrientation(context.Layout, orientation) };
                ComposeBody(doc, turned.Layout, turned, blocks, null);
            }
            return;
        }

        ComposeBody(doc, layout, context, layout.Body, context.PageSection);
    }

    /// <summary>
    /// The body split into runs of pages of one orientation (RPT.08): a Page Break whose "Pages after it" is portrait or landscape
    /// and differs from the run's ends the run there (the break itself is not drawn; the new run starts a page anyway).
    /// </summary>
    internal static List<(string Orientation, List<ReportBlock> Blocks)> OrientationRuns(ReportLayout layout)
    {
        var runs = new List<(string, List<ReportBlock>)>();
        var current = layout.Page.Orientation;
        var blocks = new List<ReportBlock>();
        foreach (var block in layout.Body)
        {
            if (block.Type == "pageBreak" && block.Str("orientation") is "portrait" or "landscape" && block.Str("orientation") != current)
            {
                runs.Add((current, blocks));
                current = block.Str("orientation")!;
                blocks = new List<ReportBlock>();
                continue;
            }
            blocks.Add(block);
        }
        runs.Add((current, blocks));
        return runs.Where((r, i) => i == 0 || r.Item2.Count > 0).ToList();
    }

    private static ReportLayout WithOrientation(ReportLayout layout, string orientation) => new()
    {
        Page = layout.Page.WithOrientation(orientation), Styles = layout.Styles, Header = layout.Header, Body = layout.Body, Footer = layout.Footer
    };

    private static void ComposeBody(IDocumentContainer doc, ReportLayout layout, ReportContext context, IReadOnlyList<ReportBlock> body, string? section)
    {
        doc.Page(page =>
        {
            ConfigurePage(page, layout.Page, _fallback);
            Watermark(page, layout.Page, context);
            // The header and footer are composed before the body, so a body probe knows which of their blocks failed.
            if (!_fallback)
            {
                page.Header().Column(col => InRegion(PageRegion.Header, () => DrawBlocks(col, layout.Header, context)));
                page.Footer().Column(col => InRegion(PageRegion.Footer, () => DrawBlocks(col, layout.Footer, context)));
            }

            var content = section is null ? page.Content() : page.Content().Section(section);
            content.PaddingVertical(BodyPadding).Column(col =>
            {
                col.Spacing(BodyBlockGap);
                if (_fallback && _notice is { } notice)
                    col.Item().Border(0.75f).BorderColor(Colors.Red.Medium).Padding(6).Text(notice);
                if (context.Session.HasNewerRules)   // WP-69: saved by a newer Olympus with newer formula rules
                    col.Item().Border(0.75f).BorderColor(Colors.Grey.Medium).Padding(6).Text(FormulaRuleSets.NewerReportText);
                InRegion(PageRegion.Body, () => DrawBlocks(col, body, context));
            });
        });
    }

    /// <summary>The cover page block of the layout: the first body block when it is one and applies to this report; otherwise null.</summary>
    private static ReportBlock? CoverOf(ReportLayout layout, ReportContext context) =>
        layout.Body.Count > 0 && string.Equals(layout.Body[0].Type, CoverType, StringComparison.Ordinal) && !LeftOut(layout.Body[0], context)
            ? layout.Body[0]
            : null;

    /// <summary>Draws the cover page block on a page of its own: no margins, no header, no footer.</summary>
    private static void ComposeCover(IDocumentContainer doc, ReportLayout layout, ReportBlock cover, ReportContext context)
    {
        doc.Page(page =>
        {
            ConfigurePage(page, layout.Page, _fallback);
            Watermark(page, layout.Page, context);
            page.Margin(0);
            page.Content().Element(c => InRegion(PageRegion.Cover, () =>
            {
                if (context.Options.Anchors && AnchorFor(cover) is { } marker)
                    c.Layers(layers =>
                    {
                        layers.PrimaryLayer().Element(inner => DrawBlock(inner, cover, context));
                        layers.Layer().Text(marker).FontSize(1).FontColor(Colors.White);
                    });
                else
                    DrawBlock(c, cover, context);
            }));
        });
    }

    /// <summary>
    /// RPT.03: the watermark text of a report page: DRAFT on an unsigned test session when the template asks for it, else INTERNAL on
    /// the internal copy when it asks for that; null for none.
    /// </summary>
    internal static string? WatermarkText(PageSettings page, ReportContext context) =>
        page.DraftWatermark && !context.Session.IsSigned ? "DRAFT"
        : page.InternalWatermark && !context.Options.ClientCopy ? "INTERNAL"
        : null;

    /// <summary>Draws the page's watermark (if any) diagonally over the page, faint, so the content stays readable.</summary>
    private static void Watermark(PageDescriptor page, PageSettings settings, ReportContext context)
    {
        if (WatermarkText(settings, context) is not { } text) return;
        page.Foreground().AlignCenter().AlignMiddle().Rotate(-40).Text(text).FontSize(96).Bold().FontColor(WatermarkColor);
    }

    // A faint grey-red (alpha 0x30) that does not hide the text under it.
    private const string WatermarkColor = "#30B03030";

    /// <summary>Runs <paramref name="compose"/> with the given page region current, then puts the old region back.</summary>
    private static void InRegion(PageRegion region, Action compose)
    {
        var previous = _region;
        _region = region;
        try { compose(); }
        finally { _region = previous; }
    }

    private static void ConfigurePage(PageDescriptor page, PageSettings settings, bool clampMargins)
    {
        var size = ReportStyle.PaperSize(settings);
        var font = ResolveFont(settings.Font);
        var baseSize = (float)settings.BaseSize;
        page.Size(size);
        var margin = clampMargins ? ReportStyle.ClampedMargin(settings) : settings.Margins;
        page.Margin((float)margin);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(s => s.FontSize(baseSize).FontColor(Ink).FontFamily(font));
    }

    /// <summary>The font to use: the template's font when installed, else Lato (one log line per missing family).</summary>
    private static string ResolveFont(string? family)
    {
        if (string.IsNullOrWhiteSpace(family)) return FallbackFont;
        if (string.Equals(family, FallbackFont, StringComparison.OrdinalIgnoreCase)) return FallbackFont;
        if (ReportFonts.IsBundled(family)) return family.Trim();
        var installed = FontInstalled.GetOrAdd(family, name =>
        {
            var found = SKFontManager.Default.FontFamilies.Any(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
            if (!found) LogService.Warn($"The font \"{name}\" of the report template is not installed; using {FallbackFont}.");
            return found;
        });
        return installed ? family : FallbackFont;
    }

    /// <summary>Walks a list of blocks into a column: leaves out the blocks that don't apply, draws the rest.</summary>
    private static void DrawBlocks(ColumnDescriptor col, IReadOnlyList<ReportBlock> blocks, ReportContext context)
    {
        // A cover page is drawn on its own page before the body (ComposeCover), never in the flow.
        var kept = blocks.Where(b => !string.Equals(b.Type, CoverType, StringComparison.Ordinal) && !LeftOut(b, context)
                                     && !(_inProbeChrome && _failedChrome?.Contains(b) == true)).ToList();
        for (var i = 0; i < kept.Count; i++)
        {
            var current = kept[i];
            if (_region == PageRegion.Body && current.Type == "heading" && i + 1 < kept.Count)
            {
                // A heading starts a section that runs to the next heading of the same or a higher level, a page break or the
                // end. A section that fits on a page moves whole to the next page when it does not fit in the space left.
                var end = SectionEnd(kept, i);
                if (end - i > 1)
                {
                    var section = kept.GetRange(i, end - i);
                    if (FitsOnAPage(section, context))
                    {
                        col.Item().PreventPageBreak().Column(whole =>
                        {
                            whole.Spacing(14);
                            foreach (var member in section) whole.Item().Element(c => DrawMarked(c, member, context));
                        });
                        i = end - 1;
                        continue;
                    }
                }

                // A heading keeps with the block after it: the pair moves to the next page unless the heading and the start
                // of that block (a whole data chart) fit here.
                var next = kept[++i];
                col.Item().EnsureSpace((float)KeepTogetherHeight(next, context)).Column(pair =>
                {
                    pair.Spacing(14);
                    pair.Item().Element(c => DrawMarked(c, current, context));
                    pair.Item().Element(c => DrawMarked(c, next, context));
                });
                continue;
            }

            // A header or footer block can be left off the first body page (the cover, a page of its own, does not count).
            if (_region is PageRegion.Header or PageRegion.Footer && current.Flag("skipFirstPage"))
                col.Item().SkipOnce().Element(c => DrawMarked(c, current, context));
            else
                col.Item().Element(c => DrawMarked(c, current, context));
        }
    }

    /// <summary>The index after the section the heading at <paramref name="start"/> begins: the next heading of its level or higher, a page break, or the end.</summary>
    internal static int SectionEnd(IReadOnlyList<ReportBlock> blocks, int start)
    {
        var level = (int)(blocks[start].Num("level") ?? 2);
        for (var i = start + 1; i < blocks.Count; i++)
        {
            var block = blocks[i];
            if (block.Type == "pageBreak") return i;
            if (block.Type == "heading" && (int)(block.Num("level") ?? 2) <= level) return i;
        }
        return blocks.Count;
    }

    /// <summary>
    /// True when the blocks, one under the other, fit on one empty body page (with the real header and footer): a throwaway
    /// document draws them whole (ShowEntire), which fails when they need more than a page. Any failure counts as not fitting.
    /// </summary>
    private static bool FitsOnAPage(IReadOnlyList<ReportBlock> section, ReportContext context)
    {
        var layout = context.Layout;
        var fallback = _fallback;
        var probing = _probing;
        var region = _region;
        var measured = context with { PageSection = null };
        var known = _sectionsKnown;
        _sectionsKnown = false;
        try
        {
            _probing = false;
            using var ms = new MemoryStream();
            Document.Create(doc => doc.Page(page =>
                {
                    ConfigurePage(page, layout.Page, fallback);
                    if (!fallback)
                    {
                        page.Header().Column(col => Unprobed(PageRegion.Header, () => DrawBlocks(col, layout.Header, measured)));
                        page.Footer().Column(col => Unprobed(PageRegion.Footer, () => DrawBlocks(col, layout.Footer, measured)));
                    }

                    page.Content().PaddingVertical(10).ShowEntire().Column(col =>
                    {
                        col.Spacing(14);
                        foreach (var block in section) col.Item().Element(c => InRegion(PageRegion.Body, () => DrawBlock(c, block, measured)));
                    });
                }))
                .GeneratePdf(ms);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            _probing = probing;
            _region = region;
            _sectionsKnown = known;
        }
    }

    /// <summary>The room a heading and the start of the block after it need on a page: about one row, or a whole data chart.</summary>
    private static double KeepTogetherHeight(ReportBlock next, ReportContext context)
    {
        var wanted = 30 + (next.Type == "dataChart" ? Math.Clamp(next.Num("height") ?? 160, 40, 600) + 50 : 70);
        return Math.Min(wanted, ReportStyle.ContentSize(context.Layout.Page).Height * 0.6);
    }

    /// <summary>Draws one block, with its page-break marker layer when the render asks for anchors.</summary>
    private static void DrawMarked(IContainer container, ReportBlock block, ReportContext context)
    {
        // RPT.01: a body heading is a named destination (the contents block links to it and prints its page), and with
        // bookmarks on it is a tagged heading, which the PDF outline lists.
        if (_region == PageRegion.Body && string.Equals(block.Type, "heading", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(block.Id))
        {
            container = container.Section(HeadingSection(block.Id));
            if (context.Layout.Page.Bookmarks)
                container = (int)(block.Num("level") ?? 2) switch
                {
                    1 => container.SemanticHeading1(),
                    2 => container.SemanticHeading2(),
                    _ => container.SemanticHeading3()
                };
        }

        if (context.Options.Anchors && _region == PageRegion.Body && AnchorFor(block) is { } marker)
        {
            // The block's normal drawing is the primary layer (it alone decides the size); the marker is one extra 1 pt white layer.
            container.Layers(layers =>
            {
                layers.PrimaryLayer().Element(c => DrawBlock(c, block, context));
                layers.Layer().Text(marker).FontSize(1).FontColor(Colors.White);
            });
            return;
        }

        DrawBlock(container, block, context);
    }

    /// <summary>The name of the document section (named destination) of a body heading, for the contents block (RPT.01).</summary>
    internal static string HeadingSection(string blockId) =>
        "olympus-heading-" + _report.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + blockId;

    /// <summary>
    /// True while the real report document is composed (not a probe, a fit check or a block picture): only then do the heading
    /// sections exist, so the contents block may print their page numbers (a link to a missing section would fail the page).
    /// </summary>
    internal static bool HeadingSectionsKnown => _sectionsKnown;

    [ThreadStatic] private static bool _sectionsKnown;

    // Which report of the document is being composed (a combined visit report holds several), so heading sections stay unique.
    [ThreadStatic] private static int _report;

    /// <summary>
    /// The page-break marker text of a top-level body block, <c>@@id@@</c>, or null when the block gets none: a block without an id,
    /// and a page break (it has no height to hang a marker on and is not shown on the designer canvas as a page).
    /// </summary>
    internal static string? AnchorFor(ReportBlock block)
    {
        if (string.IsNullOrWhiteSpace(block.Id)) return null;
        if (string.Equals(block.Type, "pageBreak", StringComparison.Ordinal)) return null;
        return PageMap.MarkerFor(block.Id);
    }

    /// <summary>True when the block is not drawn for this report: its <c>when</c> is false, it is internal in a client copy, it is empty and hides then, or it is a columns block none of whose children is drawn.</summary>
    internal static bool LeftOut(ReportBlock block, ReportContext context)
    {
        if (!string.IsNullOrWhiteSpace(block.When) && !WhenHolds(block, context)) return true;
        if (context.Options.ClientCopy && block.HasTag("internal")) return true;
        if (context.Suite is null && string.Equals(block.Type, "formula", StringComparison.Ordinal)) return true;
        // A columns block whose every child is left out shows nothing: leaving it out keeps the body's block gap from opening up.
        if (string.Equals(block.Type, "columns", StringComparison.Ordinal) && block.Children is { } cells
            && cells.Any(cell => cell.Count > 0) && cells.All(cell => cell.All(child => LeftOut(child, context)))) return true;
        if (block.Flag("hideWhenEmpty") && Registry.TryGetValue(block.Type, out var renderer))
        {
            try
            {
                if (renderer.IsEmpty(block, context)) return true;
            }
            catch (Exception ex)
            {
                LogService.Warn($"Could not tell whether the {block.Type} block is empty; keeping it.", ex);
            }
        }
        return false;
    }

    /// <summary>True when the block's <c>when</c> is true; a <c>when</c> that fails to evaluate keeps the block.</summary>
    internal static bool WhenHolds(ReportBlock block, ReportContext context)
    {
        try
        {
            var result = FormulaEvaluator.EvaluateBlockWhen(block.When, SessionScope(context));
            if (result.Ok && result.Value is { } value && value.IsBoolean) return value.Boolean;
            LogService.Warn($"The condition of the {block.Type} block ({block.Id}) could not be evaluated; keeping the block.");
        }
        catch (Exception ex)
        {
            LogService.Warn($"The condition of the {block.Type} block ({block.Id}) could not be evaluated; keeping the block.", ex);
        }
        return true;
    }

    /// <summary>
    /// True when <paramref name="condition"/> (a block-condition formula, as a block's <c>when</c>) is true for this test session;
    /// <paramref name="fallback"/> when it cannot be evaluated (logged, naming <paramref name="block"/>).
    /// </summary>
    internal static bool ConditionHolds(string condition, ReportContext context, ReportBlock block, bool fallback)
    {
        try
        {
            var result = FormulaEvaluator.EvaluateBlockWhen(condition, SessionScope(context));
            if (result.Ok && result.Value is { } value && value.IsBoolean) return value.Boolean;
        }
        catch (Exception ex)
        {
            LogService.Warn($"A condition of the {block.Type} block ({block.Id}) could not be evaluated.", ex);
            return fallback;
        }
        LogService.Warn($"A condition of the {block.Type} block ({block.Id}) could not be evaluated.");
        return fallback;
    }

    private static FormulaScope SessionScope(ReportContext context)
    {
        var session = context.Session;
        var scope = new FormulaScope { Rules = session.Rules };
        scope.Session["overall"] = FormulaValue.Of(session.OverallResult ?? "Incomplete");
        scope.Session["testType"] = FormulaValue.Of(session.TestType ?? string.Empty);
        scope.Session["status"] = FormulaValue.Of(session.Status ?? string.Empty);
        scope.Session["failCount"] = FormulaValue.Of((double)session.Results.Count(r => r.Status == TestStatus.Fail));
        scope.Session["passCount"] = FormulaValue.Of((double)session.Results.Count(r => r.Status == TestStatus.Pass));
        scope.Session["recordedCount"] = FormulaValue.Of((double)session.Results.Count(r => r.Status == TestStatus.Recorded));
        scope.Session["imageCount"] = FormulaValue.Of((double)context.KeyImages.Count);
        scope.Session["instrumentCount"] = FormulaValue.Of((double)session.Instruments.Count);
        scope.Session["isRetest"] = FormulaValue.Of(session.RetestOfSessionId is not null);
        scope.Session["isSigned"] = FormulaValue.Of(session.IsSigned);
        scope.Session["hasNotes"] = FormulaValue.Of(!string.IsNullOrWhiteSpace(session.Notes));
        scope.AddUnitValues(ReportPageData.UnitValues(context));
        scope.TestPerformed = ReportPageData.Performed(session);
        return scope;
    }

    /// <summary>Draws one block. In the probing pass the block is first drawn alone; a failure becomes a visible box.</summary>
    private static void DrawBlock(IContainer container, ReportBlock block, ReportContext context)
    {
        Registry.TryGetValue(block.Type, out var renderer);
        if (!_probing)
        {
            if (renderer is null) throw new InvalidOperationException($"Unknown block type \"{block.Type}\".");
            // A failure here is not caught: the whole render falls back to the probing pass, which draws the failed-block box.
            ImportedMarks.Compose(container, renderer, block, context);
            return;
        }

        var failure = Probe(renderer, block, context);
        if (failure is null)
        {
            ImportedMarks.Compose(container, renderer!, block, context);
            return;
        }

        if (_region != PageRegion.Body) _failedChrome?.Add(block);
        LogService.Error($"The {block.Type} block ({block.Id}) of a test report could not be drawn.", failure);
        container.Border(0.75f).BorderColor(Colors.Red.Medium).Padding(6)
            .Text($"This block could not be drawn: {block.Type} ({ShortMessage(failure)})");
    }

    /// <summary>
    /// Draws the block into a throwaway document laid out as the real page is: a body block with the real header and
    /// footer (composed without probing, so a bad header does not recurse) and the body's padding; a header or footer
    /// block alone. Returns what went wrong, or null.
    /// </summary>
    private static Exception? Probe(IBlockRenderer? renderer, ReportBlock block, ReportContext context)
    {
        if (renderer is null) return new InvalidOperationException($"Unknown block type \"{block.Type}\".");
        // The throwaway document has no numbering section: its page tokens count every page.
        context = context with { PageSection = null };
        var region = _region;
        var fallback = _fallback;
        var layout = context.Layout;
        var known = _sectionsKnown;
        _sectionsKnown = false;
        try
        {
            using var ms = new MemoryStream();
            Document.Create(doc => doc.Page(page =>
                {
                    ConfigurePage(page, layout.Page, fallback);
                    if (region == PageRegion.Cover) page.Margin(0);
                    if (region != PageRegion.Body)
                    {
                        page.Content().Element(c => renderer.Compose(c, block, context));
                        return;
                    }

                    if (!fallback)
                    {
                        page.Header().Column(col => Unprobed(PageRegion.Header, () => DrawBlocks(col, layout.Header, context)));
                        page.Footer().Column(col => Unprobed(PageRegion.Footer, () => DrawBlocks(col, layout.Footer, context)));
                    }

                    page.Content().PaddingVertical(10).Column(col => col.Item().Element(c => renderer.Compose(c, block, context)));
                }))
                .GeneratePdf(ms);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
        finally
        {
            _sectionsKnown = known;
        }
    }

    // Composes the real header or footer inside a probe: not probing, so a failing block there throws instead of recursing.
    private static void Unprobed(PageRegion region, Action compose)
    {
        var probing = _probing;
        var inChrome = _inProbeChrome;
        _probing = false;
        _inProbeChrome = true;
        try { InRegion(region, compose); }
        finally
        {
            _probing = probing;
            _inProbeChrome = inChrome;
        }
    }
}
