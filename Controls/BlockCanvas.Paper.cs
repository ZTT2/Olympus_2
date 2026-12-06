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
using Avalonia.Threading;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using ReportStyle = Olympus_2.Services.Reporting.Blocks.ReportStyle;
using RenderOptions = Olympus_2.Services.Reporting.RenderOptions;
using Olympus_2.ViewModels;
using PictureRegion = Olympus_2.Services.Reporting.ReportRenderer.PictureRegion;

namespace Olympus_2.Controls;

/// <summary>
/// The block canvas's paper (D288): with <see cref="Sample"/> set, every block is drawn as a picture made by the real renderer
/// (<see cref="BlockPictures"/>) with the sample data, at its true size on a sheet of the template's paper, so the canvas shows what
/// the PDF prints. The body flows over the sheets as the PDF does (an estimate; the Preview tab stays exact): a block that does not
/// fit goes to the next sheet, a heading keeps with the block after it, and a long table goes on over the next sheet. The header and
/// footer repeat on every sheet; a cover page has a sheet of its own. Cards keep their gestures: a card is the picture with a quiet
/// outline on hover and a strong one when selected. The <see cref="View"/> shows the pages, all pages side by side, or the client
/// copy beside the internal copy; <see cref="Redline"/> adds the margins and each block's size in points.
/// </summary>
public partial class BlockCanvas
{
    /// <summary>The sample data the block pictures are drawn with; null draws the block cards of the outline (no pictures).</summary>
    public static readonly StyledProperty<SampleReport?> SampleProperty =
        AvaloniaProperty.Register<BlockCanvas, SampleReport?>(nameof(Sample));

    /// <summary>How the sheets are laid out: pages, page spread, or client and internal copies side by side.</summary>
    public static readonly StyledProperty<CanvasView> ViewProperty =
        AvaloniaProperty.Register<BlockCanvas, CanvasView>(nameof(View));

    /// <summary>True to draw the redline: the page margins and each block's size, in points.</summary>
    public static readonly StyledProperty<bool> RedlineProperty =
        AvaloniaProperty.Register<BlockCanvas, bool>(nameof(Redline));

    internal const string ChromeClass = "BlockChrome";
    internal const string PaperClass = "Paper";
    internal const string HiddenCardClass = "HiddenBlock";
    internal const string ContinuedClass = "ContinuedPiece";
    internal const string GhostClass = "DropGhost";

    /// <summary>The picture's pixels per screen pixel at 100 % zoom (pictures stay sharp up to about 200 %).</summary>
    private const double Oversample = 2;

    /// <summary>The height given to a block whose picture is still being drawn, in points.</summary>
    private const double PendingHeight = 36;

    /// <summary>The space a block needs below a heading for the heading to stay on the page, in points.</summary>
    private const double KeepWithNext = 48;

    /// <summary>The least room left on a page that a long table starts in, in points.</summary>
    private const double MinPiece = 40;

    private const double SpreadScale = 0.5;
    private const double GhostOpacity = 0.55;
    private const double GhostMaxHeight = 260;

    /// <summary>The block types that go on over the next page when they do not fit (tables and lists), as the PDF splits them.</summary>
    private static readonly HashSet<string> Splittable = new(StringComparer.Ordinal)
        { "summaryTable", "readings", "pageData", "notes", "instruments", "followUps", "columns" };

    private readonly Dictionary<string, List<Border>> _chromes = new(StringComparer.Ordinal);
    private readonly Image _ghost = new() { Stretch = Stretch.Fill, VerticalAlignment = VerticalAlignment.Top };
    private Border? _ghostFrame;
    private DispatcherTimer? _rebuildTimer;
    private bool _paper;
    private double _k = 1;
    private ReportContext? _drawContext;
    private string? _ghostFor;
    private ReportBlock? _ghostBlock;
    private double _lastSpreadWidth;

    /// <summary>One piece of a body block on a sheet: the whole block, or part of a long table (from <c>Offset</c>, <c>Height</c> points).</summary>
    private sealed record Piece(ReportBlock Block, int Index, double Offset, double Height, bool First);

    /// <summary>A sheet of the paper: a cover page, or a body page with its pieces.</summary>
    private sealed class FlowPage
    {
        public List<Piece> Pieces { get; } = new();
        public bool Cover { get; init; }
        public bool Flowed { get; init; }
        public int Offset { get; set; } = -1;
        public int NextIndex { get; set; }
        public bool EndsWithBreak { get; set; }
        public double Used { get; set; }
    }

    /// <summary>The sample data the block pictures are drawn with; null draws block cards.</summary>
    public SampleReport? Sample
    {
        get => GetValue(SampleProperty);
        set => SetValue(SampleProperty, value);
    }

    /// <summary>How the sheets are laid out.</summary>
    public CanvasView View
    {
        get => GetValue(ViewProperty);
        set => SetValue(ViewProperty, value);
    }

    /// <summary>True to draw the redline.</summary>
    public bool Redline
    {
        get => GetValue(RedlineProperty);
        set => SetValue(RedlineProperty, value);
    }

    /// <summary>True when the last drawing was the paper (block pictures), false for block cards.</summary>
    internal bool IsPaper => _paper;

    /// <summary>The screen pixels per point of paper at 100 % zoom.</summary>
    internal double PixelsPerPoint => _k;

    /// <summary>How many sheets the last paper drawing has (the cover page included; both copies count once).</summary>
    internal int PaperSheetCount { get; private set; }

    private static BlockPictureCache Cache => BlockPictureCache.Shared;

    private double Dpi => 72 * _k * Oversample;

    private void HookPictures(bool on)
    {
        Cache.Changed -= OnPictureReady;
        if (on) Cache.Changed += OnPictureReady;
    }

    private void OnPictureReady()
    {
        if (!_paper) return;
        _rebuildTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(60), DispatcherPriority.Background, (_, _) =>
        {
            _rebuildTimer!.Stop();
            Rebuild();
        });
        _rebuildTimer.Stop();
        _rebuildTimer.Start();
    }

    // ------------------------------------------------------------------ pictures

    /// <summary>The block's picture, or null while it is drawn (the canvas is drawn again when it is ready).</summary>
    private BlockPictureCache.Entry? Picture(ReportBlock block, ReportContext context, PictureRegion region, double widthPoints, double? heightPoints = null)
    {
        if (Sample is not { } sample) return null;
        var dpi = Dpi;
        var key = BlockPictureCache.KeyOf(sample.Key, block, context.Layout, region, widthPoints, heightPoints, context.Options.ClientCopy, dpi);
        return Cache.GetOrRequest(key, () => BlockPictures.Draw(block, context, region, widthPoints, heightPoints, dpi));
    }

    /// <summary>The height of a block on paper in points: its picture's, or an estimate while it is drawn.</summary>
    private double HeightOf(ReportBlock block, ReportContext context, PictureRegion region, double widthPoints)
    {
        if (block.Type == "pageBreak") return 0;
        if (ReportRenderer.LeftOut(block, context)) return HiddenStripHeight / _k;
        var picture = Picture(block, context, region, widthPoints);
        return picture is null ? PendingHeight : picture.Image is null ? 30 : picture.HeightPoints;
    }

    private const double HiddenStripHeight = 20;

    // ------------------------------------------------------------------ drawing the paper

    private void RebuildPaper(ReportLayout layout, SampleReport sample)
    {
        _paper = true;
        var page = layout.Page ?? new PageSettings();
        var paper = ReportStyle.PaperSize(page);
        _k = SheetBaseWidth / paper.Width;
        var context = ReportPageData.Prepare(sample.Context with { Layout = layout, Options = new RenderOptions(false) }, layout);
        _drawContext = context;
        PaperSheetCount = 0;

        switch (View)
        {
            case CanvasView.Spread:
            {
                _regions.Width = double.NaN;
                var viewport = _scroller.Bounds.Width > 0 ? _scroller.Bounds.Width : Bounds.Width - 48;
                var available = Math.Max(SheetBaseWidth * SpreadScale + 12, (viewport - 24) / Math.Max(_scale, 0.1));
                _lastSpreadWidth = _scroller.Bounds.Width;
                var wrap = new WrapPanel { Orientation = Orientation.Horizontal, Width = available };
                foreach (var sheet in BuildPaperSheets(layout, context, register: true))
                    wrap.Children.Add(new LayoutTransformControl
                    {
                        LayoutTransform = new ScaleTransform(SpreadScale, SpreadScale),
                        Child = sheet,
                        Margin = new Thickness(0, 0, 12, 12),
                    });
                _regions.Children.Add(wrap);
                break;
            }
            case CanvasView.ClientAndInternal:
            {
                _regions.Width = SheetBaseWidth * 2 + 24;
                var client = context with { Options = new RenderOptions(true) };
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{SheetBaseWidth},24,{SheetBaseWidth}") };
                var left = Themed(new StackPanel { IsHitTestVisible = false }, StackPanel.SpacingProperty, "SpaceXl");
                left.Children.Add(Ink(new TextBlock { Text = "Client copy (internal blocks left out, read-only)" }, "DocumentInkMutedColor", "FontSizeSmall"));
                foreach (var sheet in BuildPaperSheets(layout, client, register: false)) left.Children.Add(sheet);
                var count = PaperSheetCount;
                var right = Themed(new StackPanel(), StackPanel.SpacingProperty, "SpaceXl");
                right.Children.Add(Ink(new TextBlock { Text = "Internal copy" }, "DocumentInkMutedColor", "FontSizeSmall"));
                foreach (var sheet in BuildPaperSheets(layout, context, register: true)) right.Children.Add(sheet);
                PaperSheetCount = Math.Max(count, PaperSheetCount);
                Grid.SetColumn(left, 0);
                Grid.SetColumn(right, 2);
                grid.Children.Add(left);
                grid.Children.Add(right);
                _regions.Children.Add(grid);
                break;
            }
            default:
                _regions.Width = SheetBaseWidth;
                foreach (var sheet in BuildPaperSheets(layout, context, register: true)) _regions.Children.Add(sheet);
                break;
        }

        if (CanEdit && View != CanvasView.ClientAndInternal) _regions.Children.Add(BuildAddPage());
        UpdateSelection();
    }

    /// <summary>The sheets of the paper for one copy. Only <paramref name="register"/> copies take part in selection and drops.</summary>
    private List<Control> BuildPaperSheets(ReportLayout layout, ReportContext context, bool register)
    {
        var page = layout.Page ?? new PageSettings();
        var paper = ReportStyle.PaperSize(page);
        var margin = ReportStyle.ClampedMargin(page);
        var width = ReportStyle.ContentSize(page).Width;
        var header = layout.Header.Where(b => b is not null).ToList();
        var footer = layout.Footer.Where(b => b is not null).ToList();
        var headerHeight = header.Sum(b => HeightOf(b, context, PictureRegion.Header, width));
        var footerHeight = footer.Sum(b => HeightOf(b, context, PictureRegion.Footer, width));
        var available = Math.Max(paper.Height - 2 * margin - headerHeight - footerHeight - 2 * ReportRenderer.BodyPadding, 72);

        var pages = Flow(layout.Body, context, width, available);
        var controls = new List<Control>();
        var number = 0;
        var bodyPage = 0;
        for (var i = 0; i < pages.Count; i++)
        {
            var flow = pages[i];
            number++;
            if (!flow.Cover) bodyPage++;
            var firstBody = !flow.Cover && bodyPage == 1;
            var lastBody = i == pages.Count - 1;
            controls.Add(BuildPaperSheet(layout, context, flow, number, firstBody, lastBody, register, header, footer, width));
        }
        PaperSheetCount = pages.Count;
        return controls;
    }

    /// <summary>
    /// Lays the body out over sheets: a new sheet after each Page Break, a cover page first on a sheet of its own, and a new sheet when
    /// the next block does not fit (a heading keeps with the block after it; a long table goes on over the next sheet).
    /// </summary>
    private List<FlowPage> Flow(IReadOnlyList<ReportBlock> body, ReportContext context, double width, double available)
    {
        var pages = new List<FlowPage>();
        var sheets = BodySheets.Split(body);
        foreach (var sheet in sheets)
        {
            var blocks = sheet.Blocks;
            var start = 0;
            if (sheet.Number == 1 && blocks.Count > 0 && blocks[0].Type == "coverPage" && !ReportRenderer.LeftOut(blocks[0], context))
            {
                var cover = new FlowPage { Cover = true, Offset = sheet.StartIndex, NextIndex = sheet.StartIndex + 1 };
                cover.Pieces.Add(new Piece(blocks[0], sheet.StartIndex, 0, 0, true));
                pages.Add(cover);
                start = 1;
            }

            var current = new FlowPage { NextIndex = sheet.StartIndex + start };
            pages.Add(current);
            void NewPage()
            {
                current = new FlowPage { Flowed = true, NextIndex = current.NextIndex };
                pages.Add(current);
            }
            void Add(Piece piece, double height)
            {
                if (piece.First && current.Offset < 0) current.Offset = piece.Index;
                current.Pieces.Add(piece);
                current.Used += (current.Pieces.Count > 1 ? ReportRenderer.BodyBlockGap : 0) + height;
                current.NextIndex = piece.Index + 1;
            }

            for (var i = start; i < blocks.Count; i++)
            {
                var block = blocks[i];
                var index = sheet.StartIndex + i;
                if (block.Type == "pageBreak")
                {
                    if (current.Offset < 0) current.Offset = index;
                    current.Pieces.Add(new Piece(block, index, 0, 0, true));
                    current.NextIndex = index + 1;
                    continue;
                }

                var height = HeightOf(block, context, PictureRegion.Body, width);
                var gap = current.Pieces.Count > 0 ? ReportRenderer.BodyBlockGap : 0;
                if (block.Type == "heading" && i + 1 < blocks.Count && blocks[i + 1].Type != "pageBreak")
                {
                    var need = height + ReportRenderer.BodyBlockGap + Math.Min(HeightOf(blocks[i + 1], context, PictureRegion.Body, width), KeepWithNext);
                    if (current.Pieces.Count > 0 && current.Used + gap + need > available) { NewPage(); gap = 0; }
                }

                if (current.Used + gap + height <= available || (current.Pieces.Count == 0 && !Splittable.Contains(block.Type)))
                {
                    Add(new Piece(block, index, 0, height, true), height);
                    continue;
                }

                if (!Splittable.Contains(block.Type) || ReportRenderer.LeftOut(block, context))
                {
                    NewPage();
                    Add(new Piece(block, index, 0, height, true), height);
                    continue;
                }

                var room = available - current.Used - gap;
                if (room < MinPiece && current.Pieces.Count > 0) { NewPage(); room = available; }
                var offset = 0.0;
                while (height - offset > room + 0.5)
                {
                    Add(new Piece(block, index, offset, room, offset == 0), room);
                    offset += room;
                    NewPage();
                    room = available;
                }
                Add(new Piece(block, index, offset, height - offset, offset == 0), height - offset);
            }
            current.EndsWithBreak = sheet.EndsWithBreak;
        }
        return pages;
    }

    private Control BuildPaperSheet(ReportLayout layout, ReportContext context, FlowPage flow, int number, bool firstBody, bool lastBody,
        bool register, List<ReportBlock> header, List<ReportBlock> footer, double width)
    {
        var page = layout.Page ?? new PageSettings();
        var paper = ReportStyle.PaperSize(page);
        var margin = flow.Cover ? 0 : ReportStyle.ClampedMargin(page);
        var sheetHeight = SheetBaseWidth * paper.Height / paper.Width;

        Control content;
        if (flow.Cover)
        {
            var cover = flow.Pieces[0];
            var card = PictureCard(cover.Block, context, PictureRegion.Cover, paper.Width, paper.Height, 0, paper.Height, register, BlockTarget.Body);
            var list = new StackPanel { Children = { card } };
            if (register)
            {
                _dropLists.Add(new DropList(BlockTarget.Body, null, 0, list, new List<(string, Control)> { (cover.Block.Id, card) }, 0, cover.Index));
                RegisterCard(cover.Block.Id, card);
            }
            content = list;
        }
        else
        {
            var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
            var head = BuildPaperRegion(header, context, PictureRegion.Header, BlockTarget.Header, width, register && firstBody, firstBody);
            var foot = BuildPaperRegion(footer, context, PictureRegion.Footer, BlockTarget.Footer, width, register && lastBody, firstBody);
            var body = BuildPaperBody(flow, context, width, register);
            Grid.SetRow(head, 0);
            Grid.SetRow(body, 1);
            Grid.SetRow(foot, 2);
            grid.Children.Add(head);
            grid.Children.Add(body);
            grid.Children.Add(foot);
            content = grid;
        }

        var layers = new Panel { Children = { new Border { Padding = new Thickness(margin * _k), Child = content } } };
        if (Redline) layers.Children.Add(RedlineGuides(margin, sheetHeight));

        var sheet = Themed(new Border
        {
            Child = layers,
            Width = SheetBaseWidth,
            Height = sheetHeight,
            ClipToBounds = true,
            BorderThickness = new Thickness(1),
            Background = Brushes.White,
        }, Border.BorderBrushProperty, "BorderColor");
        sheet.Classes.Add(SheetClass);
        sheet.Classes.Add(PaperClass);
        Themed(sheet, Border.BoxShadowProperty, "DocumentPageShadow",
            v => v is ISolidColorBrush b ? new BoxShadows(new BoxShadow { Blur = 8, OffsetY = 2, Color = b.Color }) : default(BoxShadows));

        var text = flow.Cover ? "Cover page" : "Page " + number.ToString(CultureInfo.InvariantCulture) + (flow.Flowed ? " (the body flows on)" : "");
        var label = Ink(new TextBlock { Text = text }, "AccentColor", "FontSizeCaption");
        label.Classes.Add(SheetLabelClass);
        return Themed(new StackPanel { Children = { label, sheet } }, StackPanel.SpacingProperty, "SpaceXs");
    }

    /// <summary>The header or footer of a sheet: its blocks' pictures one under the other, with no gap (as the PDF stacks them).</summary>
    private Control BuildPaperRegion(List<ReportBlock> blocks, ReportContext context, PictureRegion region, string target, double width,
        bool register, bool firstBody)
    {
        var list = new StackPanel { Background = Brushes.Transparent, MinHeight = blocks.Count == 0 && register ? 14 : 0 };
        list.Classes.Add(RegionClass);
        list.Tag = target;
        var cards = new List<(string Id, Control Card)>();
        foreach (var block in blocks)
        {
            // A "skip first page" header or footer block is not printed on the first page of the body.
            var skipped = firstBody && block.Flag("skipFirstPage");
            var card = skipped
                ? HiddenCard(block, "Left out on the first page")
                : PictureCard(block, context, region, width, null, 0, null, register, target);
            cards.Add((block.Id, card));
            list.Children.Add(card);
            if (register) RegisterCard(block.Id, card);
        }
        if (register) _dropLists.Add(new DropList(target, null, 0, list, cards, 0));
        return list;
    }

    private Control BuildPaperBody(FlowPage flow, ReportContext context, double width, bool register)
    {
        var list = new StackPanel
        {
            Spacing = ReportRenderer.BodyBlockGap * _k,
            Margin = new Thickness(0, ReportRenderer.BodyPadding * _k),
            Background = Brushes.Transparent,
        };
        list.Classes.Add(RegionClass);
        list.Tag = BlockTarget.Body;
        var cards = new List<(string Id, Control Card)>();
        foreach (var piece in flow.Pieces)
        {
            Control card;
            if (piece.Block.Type == "pageBreak") card = PageBreakCard(piece.Block);
            else if (ReportRenderer.LeftOut(piece.Block, context)) card = HiddenCard(piece.Block, "Left out with this sample data");
            else card = PictureCard(piece.Block, context, PictureRegion.Body, width, null, piece.Offset, piece.Offset > 0 || piece.Height > 0 ? piece.Height : null, register && piece.First, BlockTarget.Body);
            if (!piece.First) card.Classes.Add(ContinuedClass);
            list.Children.Add(card);
            if (piece.First)
            {
                cards.Add((piece.Block.Id, card));
                if (register) RegisterCard(piece.Block.Id, card);
            }
        }
        if (flow.Pieces.Count == 0 && register) list.Children.Add(Hint("Drop blocks here"));
        if (register)
            _dropLists.Add(new DropList(BlockTarget.Body, null, 0, list, cards, 0, flow.Offset >= 0 ? flow.Offset : flow.NextIndex, flow.EndsWithBreak));
        return list;
    }

    private void RegisterCard(string id, Control card)
    {
        if (card is not Border border || string.IsNullOrEmpty(id) || _cards.ContainsKey(id)) return;
        _cards[id] = border;
        if (!_cardIds.Contains(id)) _cardIds.Add(id);
    }

    // ------------------------------------------------------------------ cards on the paper

    /// <summary>
    /// A block on the paper: its picture (from <paramref name="offset"/> points, <paramref name="clip"/> points high for a piece of a
    /// long table), a quiet outline on hover and a strong one when selected. A columns block also gets its columns as drop lists over
    /// the picture, with its child blocks' cards.
    /// </summary>
    private Border PictureCard(ReportBlock block, ReportContext context, PictureRegion region, double width, double? fixedHeight,
        double offset, double? clip, bool register, string target, int depth = 1, bool drawPicture = true)
    {
        var picture = drawPicture || block.Type == "columns" ? Picture(block, context, region, width, fixedHeight) : null;
        var layers = new Panel();

        double heightPoints;
        if (!drawPicture)
        {
            heightPoints = clip ?? picture?.HeightPoints ?? PendingHeight;
        }
        else if (picture?.Image is { } image)
        {
            heightPoints = clip ?? picture.HeightPoints;
            var frame = new Border
            {
                ClipToBounds = true,
                Height = heightPoints * _k,
                Child = new Image
                {
                    Source = image,
                    Stretch = Stretch.Fill,
                    Width = width * _k,
                    Height = picture.HeightPoints * _k,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -offset * _k, 0, 0),
                },
            };
            layers.Children.Add(frame);
        }
        else if (picture is { Error: { } error })
        {
            heightPoints = 30;
            var box = new Border
            {
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.IndianRed,
                Padding = new Thickness(6),
                Height = heightPoints * _k,
                Child = new TextBlock { Text = "This block could not be drawn: " + error, Foreground = Brushes.IndianRed, FontSize = 11, TextWrapping = TextWrapping.Wrap },
            };
            layers.Children.Add(box);
        }
        else
        {
            heightPoints = clip ?? PendingHeight;
            var pending = Ink(new TextBlock
            {
                Text = BlockSummaries.Summarize(block, Facts),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.6,
            }, "DocumentInkMutedColor", "FontSizeSmall");
            layers.Children.Add(new Border { Height = heightPoints * _k, Child = pending });
        }

        if (block.Type == "columns" && block.Children is { Count: > 0 } && offset == 0)
        {
            layers.Children.Add(BuildPaperColumns(block, context, region, width, picture?.HeightPoints, target, depth, register));
            // A columns row cut at the page foot: its cells stop at the cut too, so they do not lie over the footer.
            if (clip is not null)
            {
                layers.ClipToBounds = true;
                layers.Height = heightPoints * _k;
            }
        }

        var chrome = Chrome(block, width, heightPoints, sized: drawPicture);
        layers.Children.Add(chrome);
        var card = new Border { Tag = block.Id, Background = Brushes.Transparent, Child = layers };
        card.Classes.Add(CardClass);
        if (fixedHeight is { } h && !drawPicture) card.Height = h * _k;
        if (register) AddChrome(block.Id, chrome);
        card.PointerEntered += (_, _) => Hover(block.Id, chrome, true);
        card.PointerExited += (_, _) => Hover(block.Id, chrome, false);
        return card;
    }

    /// <summary>
    /// The columns of a columns block over its picture: one drop list per cell, as wide as the cell is on paper, with the child blocks'
    /// cards (transparent: the picture under them shows the cells as printed) at the height each child takes.
    /// </summary>
    private Grid BuildPaperColumns(ReportBlock block, ReportContext context, PictureRegion region, double width, double? rowHeight,
        string target, int depth, bool register)
    {
        var columns = block.Children!;
        var widths = BlockPictures.CellWidths(block, width);
        var grid = new Grid { VerticalAlignment = VerticalAlignment.Stretch };
        for (var c = 0; c < columns.Count; c++)
        {
            if (c > 0) grid.ColumnDefinitions.Add(new ColumnDefinition(BlockPictures.ColumnGap * _k, GridUnitType.Pixel));
            grid.ColumnDefinitions.Add(new ColumnDefinition(widths[c] * _k, GridUnitType.Pixel));
            var items = columns[c]?.Where(b => b is not null && !ReportRenderer.LeftOut(b, context)).ToList() ?? new List<ReportBlock>();
            var all = columns[c]?.Where(b => b is not null).ToList() ?? new List<ReportBlock>();
            var list = new StackPanel { Background = Brushes.Transparent, MinHeight = 20 };
            var column = new Border { Tag = block.Id + "#" + c.ToString(CultureInfo.InvariantCulture), Background = Brushes.Transparent, Child = list };
            column.Classes.Add(ColumnClass);
            Grid.SetColumn(column, c * 2);
            grid.Children.Add(column);

            var cards = new List<(string Id, Control Card)>();
            for (var i = 0; i < all.Count; i++)
            {
                var child = all[i];
                Control card;
                if (!items.Contains(child))
                {
                    card = HiddenCard(child, "Left out with this sample data");
                }
                else
                {
                    var at = items.IndexOf(child);
                    double? sole = items.Count == 1 ? rowHeight : null;
                    var top = at > 0 && child.Type == "heading" ? ReportRenderer.CellSectionGap : 0;
                    var bottom = child.Type == "heading" && at + 1 < items.Count ? ReportRenderer.CellHeadingGap : 0;
                    var height = sole ?? HeightOf(child, context, region, widths[c]);
                    card = PictureCard(child, context, region, widths[c], height, 0, height, register, target, depth + 1, drawPicture: false);
                    card.Margin = new Thickness(0, top * _k, 0, bottom * _k);
                }
                cards.Add((child.Id, card));
                list.Children.Add(card);
                if (register) RegisterCard(child.Id, card);
            }
            if (register) _dropLists.Add(new DropList(target, block.Id, c, column, cards, depth + 1));
        }
        return grid;
    }

    private Border Chrome(ReportBlock block, double width, double height, bool sized = true)
    {
        var name = BlockCatalogue.Find(block.Type)?.Label ?? block.Type;
        var tag = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -16, 0, 0),
            Padding = new Thickness(4, 1),
            CornerRadius = new CornerRadius(3),
            IsVisible = false,
            Child = new TextBlock { Text = name, FontSize = 10, Foreground = Brushes.White },
        };
        Themed(tag, Border.BackgroundProperty, "AccentColor");
        var size = new TextBlock
        {
            Text = $"{width:0} × {height:0} pt",
            FontSize = 10,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Foreground = Brushes.IndianRed,
            IsVisible = Redline && sized,
            Margin = new Thickness(0, 0, 2, 1),
        };
        var chrome = new Border
        {
            BorderThickness = new Thickness(1),
            BorderBrush = Redline ? new SolidColorBrush(Colors.IndianRed, 0.5) : Brushes.Transparent,
            Margin = new Thickness(-2),
            IsHitTestVisible = false,
            Child = new Panel { Children = { tag, size } },
        };
        chrome.Classes.Add(ChromeClass);
        return chrome;
    }

    private void AddChrome(string id, Border chrome)
    {
        if (!_chromes.TryGetValue(id, out var list)) _chromes[id] = list = new List<Border>();
        list.Add(chrome);
    }

    private void Hover(string id, Border chrome, bool on)
    {
        if (string.Equals(Host?.SelectedBlockId, id, StringComparison.Ordinal)) return;
        StyleChrome(chrome, on ? ChromeState.Hover : ChromeState.None);
    }

    private enum ChromeState { None, Hover, Selected }

    private void StyleChrome(Border chrome, ChromeState state)
    {
        chrome.BorderThickness = new Thickness(state == ChromeState.Selected ? 2 : 1);
        if (state == ChromeState.None)
        {
            chrome.ClearValue(Border.BorderBrushProperty);
            chrome.BorderBrush = Redline ? new SolidColorBrush(Colors.IndianRed, 0.5) : Brushes.Transparent;
        }
        else
        {
            Themed(chrome, Border.BorderBrushProperty, state == ChromeState.Selected ? "AccentColor" : "DocumentInkMutedColor");
        }
        if (chrome.Child is Panel panel && panel.Children.Count > 0 && panel.Children[0] is Border tag) tag.IsVisible = state != ChromeState.None;
    }

    /// <summary>Outlines the selected block's pictures; the others lose their outline.</summary>
    private void UpdatePaperSelection()
    {
        var selected = Host?.SelectedBlockId;
        foreach (var (id, chromes) in _chromes)
            foreach (var chrome in chromes)
                StyleChrome(chrome, string.Equals(id, selected, StringComparison.Ordinal) ? ChromeState.Selected : ChromeState.None);
    }

    /// <summary>A block the sample data leaves out (its condition, "hide when empty", or the client copy): a thin strip, still selectable.</summary>
    private Border HiddenCard(ReportBlock block, string why)
    {
        var text = Ink(new TextBlock
        {
            Text = $"{why}: {BlockSummaries.Summarize(block, Facts)}",
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0),
        }, "DocumentInkMutedColor", "FontSizeCaption");
        var chrome = Chrome(block, 0, 0, sized: false);
        var line = new Rectangle
        {
            Height = HiddenStripHeight,
            StrokeThickness = 1,
            StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 3, 3 },
            Stroke = Brushes.Silver,
        };
        var card = new Border
        {
            Tag = block.Id,
            Height = HiddenStripHeight,
            Background = Brushes.Transparent,
            Opacity = 0.75,
            Child = new Panel { Children = { line, text, chrome } },
        };
        card.Classes.Add(CardClass);
        card.Classes.Add(HiddenCardClass);
        AddChrome(block.Id, chrome);
        card.PointerEntered += (_, _) => Hover(block.Id, chrome, true);
        card.PointerExited += (_, _) => Hover(block.Id, chrome, false);
        return card;
    }

    private Border PageBreakCard(ReportBlock block)
    {
        var line = new Line
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            Stretch = Stretch.Fill,
            StrokeThickness = 1,
            StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 6, 4 },
            VerticalAlignment = VerticalAlignment.Center,
        };
        Themed(line, Shape.StrokeProperty, "AccentColor");
        var text = Ink(new TextBlock { Text = "Page break", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.White, Padding = new Thickness(6, 0) },
            "AccentColor", "FontSizeCaption");
        var chrome = Chrome(block, 0, 0, sized: false);
        var card = new Border { Tag = block.Id, Height = 18, Background = Brushes.Transparent, Child = new Panel { Children = { line, text, chrome } } };
        card.Classes.Add(CardClass);
        AddChrome(block.Id, chrome);
        return card;
    }

    /// <summary>The redline of a sheet: the margins as a dashed box, labelled with their size in points.</summary>
    private Control RedlineGuides(double margin, double sheetHeight)
    {
        var red = new SolidColorBrush(Colors.IndianRed);
        var box = new Rectangle
        {
            Stroke = red,
            StrokeThickness = 1,
            StrokeDashArray = new Avalonia.Collections.AvaloniaList<double> { 4, 3 },
            Margin = new Thickness(margin * _k),
        };
        var label = new TextBlock
        {
            Text = $"Margin {margin:0.#} pt",
            FontSize = 10,
            Foreground = red,
            Margin = new Thickness(margin * _k + 2, Math.Max(margin * _k - 14, 1), 0, 0),
        };
        return new Panel { IsHitTestVisible = false, Height = sheetHeight, Children = { box, label } };
    }

    // ------------------------------------------------------------------ ghost drop

    /// <summary>
    /// While a block or palette entry is dragged over the paper, its real picture is shown faintly where it would land, at the width
    /// of the list under the pointer.
    /// </summary>
    private void ShowGhost(DropFound found, BlockDragItem item)
    {
        if (!_paper || _drawContext is not { } context || Host is not { } host || !BoundsIn(found.List.Container, out var area))
        {
            HideGhost();
            return;
        }

        var key = item.BlockId ?? item.PaletteEntry ?? "";
        if (!string.Equals(_ghostFor, key, StringComparison.Ordinal))
        {
            _ghostFor = key;
            _ghostBlock = null;
            if (item.BlockId is { } id)
                _ghostBlock = ReportContextBuilder.AllBlocks(host.Layout).FirstOrDefault(b => string.Equals(b.Id, id, StringComparison.Ordinal));
            else if (item.PaletteEntry is { } entry)
            {
                var edit = BlockPresets.Insert(host.Layout, entry, found.Target);
                if (edit.Ok && edit.BlockId is { } added)
                    _ghostBlock = ReportContextBuilder.AllBlocks(edit.Layout).FirstOrDefault(b => string.Equals(b.Id, added, StringComparison.Ordinal));
            }
        }
        if (_ghostBlock is not { } block || block.Type == "pageBreak")
        {
            HideGhost();
            return;
        }

        var scale = Math.Max(area.Width / Math.Max(found.List.Container.Bounds.Width, 1), 0.01);
        var widthPoints = Math.Round(found.List.Container.Bounds.Width / _k);
        var region = found.Target.Region switch
        {
            BlockTarget.Header => PictureRegion.Header,
            BlockTarget.Footer => PictureRegion.Footer,
            _ => PictureRegion.Body,
        };
        if (Picture(block, context, region, widthPoints) is not { Image: { } image } picture)
        {
            HideGhost();
            return;
        }

        if (_ghostFrame is null)
        {
            _ghostFrame = new Border { ClipToBounds = true, Opacity = GhostOpacity, IsHitTestVisible = false, Child = _ghost };
            _ghostFrame.Classes.Add(GhostClass);
            _overlay.Children.Add(_ghostFrame);
        }
        _ghost.Source = image;
        _ghost.Width = area.Width;
        _ghost.Height = picture.HeightPoints * _k * scale;
        _ghostFrame.Width = area.Width;
        _ghostFrame.Height = Math.Min(_ghost.Height, GhostMaxHeight);
        Canvas.SetLeft(_ghostFrame, Canvas.GetLeft(_dropLine));
        Canvas.SetTop(_ghostFrame, Canvas.GetTop(_dropLine) + _dropLine.Height + 2);
        _ghostFrame.IsVisible = true;
    }

    private void HideGhost()
    {
        if (_ghostFrame is not null) _ghostFrame.IsVisible = false;
    }

    private void EndGhost()
    {
        HideGhost();
        _ghostFor = null;
        _ghostBlock = null;
    }

    private void OnScrollerBoundsChanged()
    {
        if (_paper && View == CanvasView.Spread && Math.Abs(_scroller.Bounds.Width - _lastSpreadWidth) > 24) OnPictureReady();
    }
}
