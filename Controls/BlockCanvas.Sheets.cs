using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Lucide.Avalonia;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The block canvas's sheets: the body is drawn as one sheet per page of the template (a new sheet after each Page Break block), each
/// labelled "Page N", with the header and footer on every sheet as on paper. A dashed line marks where the real PDF starts a new page
/// inside a sheet (from the last preview's <see cref="PageMap"/>), and an Add Page button under the last sheet adds a page. The sheets
/// are drawn at the canvas's <see cref="Zoom"/>.
/// </summary>
public partial class BlockCanvas
{
    private double _scale = 1;

    /// <summary>The current scale of the sheets: <see cref="Zoom"/> as a factor (1 at 100 %).</summary>
    internal double SheetScale => _scale;

    /// <summary>
    /// Adds a page: a Page Break at the end of the body (<see cref="LayoutEditor.AddPage"/>), selected afterwards. False when the host
    /// cannot edit or the edit was refused.
    /// </summary>
    public bool AddPage()
    {
        if (Host is not { CanEdit: true } host) return false;
        var edit = LayoutEditor.AddPage(host.Layout);
        return ApplyEdit(host, edit, edit.BlockId);
    }

    /// <summary>Draws the sheets at the current <see cref="Zoom"/>.</summary>
    private void ApplyZoom()
    {
        var scale = Zoom / 100;
        if (Math.Abs(scale - _scale) < 0.0005) return;
        _scale = scale;
        _scaler.LayoutTransform = new ScaleTransform(scale, scale);
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (ZoomByWheel(e.Delta.Y, e.KeyModifiers)) e.Handled = true;
    }

    /// <summary>
    /// Zooms one step for a mouse wheel movement made with Ctrl (or Cmd) held: in when the wheel turns away from the user, out when
    /// it turns towards them. False (and no change) without the key, so the wheel scrolls the sheets as usual.
    /// </summary>
    internal bool ZoomByWheel(double wheelDelta, KeyModifiers modifiers)
    {
        if ((modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 || wheelDelta == 0) return false;
        SetCurrentValue(ZoomProperty, wheelDelta > 0 ? SheetZoom.In(Zoom) : SheetZoom.Out(Zoom));
        return true;
    }

    /// <summary>Draws the sheets and cards again from the host's layout.</summary>
    private void Rebuild()
    {
        HideDropLine();
        _cards.Clear();
        _cardIds.Clear();
        _dropLists.Clear();
        _chromes.Clear();
        _regions.Children.Clear();
        _paper = false;
        _drawContext = null;
        if (Host?.Layout is not { } layout) return;
        if (Sample is { } sample)
        {
            RebuildPaper(layout, sample);
            PlaceInlineEditor();
            return;
        }

        _regions.Width = SheetBaseWidth;

        var sheets = BodySheets.Split(layout.Body);
        var ends = PageOverflow.Compute(layout, PageMap).ToLookup(e => e.AfterBlockId, StringComparer.Ordinal);
        foreach (var sheet in sheets)
            _regions.Children.Add(BuildSheet(layout, sheet, sheet.Number == sheets.Count, ends));
        if (CanEdit) _regions.Children.Add(BuildAddPage());
        UpdateSelection();
    }

    private Control BuildSheet(ReportLayout layout, BodySheet sheet, bool last, ILookup<string, PdfPageEnd> ends)
    {
        var first = sheet.Number == 1;
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var header = first ? BuildRegion(layout.Header, BlockTarget.Header, "Header") : Ghost(layout.Header, "Header", Border_Bottom);
        var body = BuildRegion(sheet.Blocks, BlockTarget.Body, first ? "Body" : null, sheet.StartIndex, sheet.EndsWithBreak, ends);
        var footer = last ? BuildRegion(layout.Footer, BlockTarget.Footer, "Footer") : Ghost(layout.Footer, "Footer", Border_Top);
        Grid.SetRow(header, 0);
        Grid.SetRow(body, 1);
        Grid.SetRow(footer, 2);
        grid.Children.Add(header);
        grid.Children.Add(body);
        grid.Children.Add(footer);

        var page = layout.Page ?? new PageSettings();
        var ratio = PaperRatio(page);
        var paper = Themed(new Border
        {
            Child = WithUnderlay(grid),
            MinHeight = SheetBaseWidth * ratio,
            BorderThickness = new Thickness(1),
        }, Border.BackgroundProperty, "DocumentPageColor", OrTransparent);
        paper.Classes.Add(SheetClass);
        Themed(paper, Border.BorderBrushProperty, "BorderColor");
        Themed(paper, Border.BoxShadowProperty, "DocumentPageShadow",
            v => v is ISolidColorBrush b ? new BoxShadows(new BoxShadow { Blur = 8, OffsetY = 2, Color = b.Color }) : default(BoxShadows));

        var label = Ink(new TextBlock { Text = "Page " + sheet.Number.ToString(CultureInfo.InvariantCulture), Opacity = MarkersStale ? StaleMarkerOpacity : 1 },
            "AccentColor", "FontSizeCaption");
        label.Classes.Add(SheetLabelClass);
        return Themed(new StackPanel { Children = { label, paper } }, StackPanel.SpacingProperty, "SpaceXs");
    }

    /// <summary>The paper's height over its width for the template's size and orientation.</summary>
    internal static double PaperRatio(PageSettings page)
    {
        var tall = string.Equals(page.Size, "A4", StringComparison.OrdinalIgnoreCase) ? 297.0 / 210.0 : 11.0 / 8.5;
        return string.Equals(page.Orientation, "landscape", StringComparison.OrdinalIgnoreCase) ? 1 / tall : tall;
    }

    private const int Border_Bottom = 1;
    private const int Border_Top = 2;

    /// <summary>The header or footer as it repeats on a later sheet: a dimmed, read-only copy (the one editable copy is on the first / last sheet).</summary>
    private Control Ghost(List<ReportBlock>? blocks, string label, int edge)
    {
        var list = Themed(new StackPanel { Children = { Caption(label + " (repeats on every page)") } }, StackPanel.SpacingProperty, "SpaceXs");
        foreach (var block in blocks?.Where(b => b is not null) ?? Enumerable.Empty<ReportBlock>())
        {
            list.Children.Add(Ink(new TextBlock
            {
                Text = BlockSummaries.Summarize(block, Facts),
                TextTrimming = TextTrimming.CharacterEllipsis,
            }, "DocumentInkColor", "FontSizeSmall"));
        }

        var ghost = Themed(new Border
        {
            Child = list,
            Opacity = 0.5,
            IsHitTestVisible = false,
            BorderThickness = edge == Border_Bottom ? new Thickness(0, 0, 0, 1) : new Thickness(0, 1, 0, 0),
        }, Border.PaddingProperty, "SpaceMd", ToThickness);
        Themed(ghost, Border.BorderBrushProperty, "BorderColor");
        return ghost;
    }

    /// <summary>
    /// One region's drawing: a header, footer or body sheet. <paramref name="offset"/> is the index in the region's list of the first
    /// block drawn here; <paramref name="endsWithBreak"/> is true for a body sheet whose last block is a Page Break.
    /// </summary>
    private Control BuildRegion(IReadOnlyList<ReportBlock>? blocks, string region, string? label, int offset = 0, bool endsWithBreak = false, ILookup<string, PdfPageEnd>? ends = null)
    {
        var list = Themed(new StackPanel(), StackPanel.SpacingProperty, "SpaceXs");
        var content = new StackPanel();
        if (label is not null) content.Children.Add(Caption(label));
        content.Children.Add(list);
        var section = Themed(new Border
        {
            Tag = region,
            BorderThickness = region == BlockTarget.Footer ? new Thickness(0, 1, 0, 0) : region == BlockTarget.Header ? new Thickness(0, 0, 0, 1) : default,
            Child = content,
        }, Border.PaddingProperty, "SpaceMd", ToThickness);
        section.Classes.Add(RegionClass);
        Themed(section, Border.BorderBrushProperty, "BorderColor");
        Themed(section, Border.BackgroundProperty, "DocumentPageColor", OrTransparent);

        var cards = new List<(string Id, Control Card)>();
        _dropLists.Add(new DropList(region, null, 0, section, cards, 0, offset, endsWithBreak));
        var items = blocks?.Where(b => b is not null).ToList() ?? new List<ReportBlock>();
        if (items.Count == 0) list.Children.Add(Hint("Drop blocks here"));
        foreach (var block in items)
        {
            var card = BuildCard(block, region, 1);
            cards.Add((block.Id, card));
            list.Children.Add(card);
            if (ends is not null && !string.IsNullOrEmpty(block.Id))
                foreach (var end in ends[block.Id]) list.Children.Add(PdfPageEndLine(end.PdfPage));
        }

        return section;
    }

    /// <summary>A dashed line labelled "Page N ends here in the PDF", greyed when the preview is older than the draft.</summary>
    private Control PdfPageEndLine(int page)
    {
        var line = new Line
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            Stretch = Stretch.Fill,
            StrokeThickness = 1,
            StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 3 },
            Height = 1,
        };
        Themed(line, Shape.StrokeProperty, "AccentColor");
        var text = Ink(new TextBlock { Text = $"Page {page.ToString(CultureInfo.InvariantCulture)} ends here in the PDF" }, "AccentColor", "FontSizeCaption");
        var marker = Themed(new StackPanel { Children = { line, text }, Opacity = MarkersStale ? StaleMarkerOpacity : 1, IsHitTestVisible = false },
            StackPanel.SpacingProperty, "SpaceXs");
        marker.Classes.Add(PdfPageEndClass);
        return marker;
    }

    private Control BuildAddPage()
    {
        var icon = Themed(new LucideIcon { Kind = LucideIconKind.Plus }, LucideIcon.SizeProperty, "IconSizeSm");
        var content = Themed(new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = "Add Page" } } },
            StackPanel.SpacingProperty, "SpaceSm");
        var button = new Button { Content = content, HorizontalAlignment = HorizontalAlignment.Center };
        button.Classes.Add("Outline");
        button.Click += (_, _) => AddPage();
        return button;
    }
}
