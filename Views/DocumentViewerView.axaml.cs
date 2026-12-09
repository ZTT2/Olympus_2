using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DocumentViewerView : UserControl
{
    private const double SmallestDocumentAreaHeight = 480;
    // What the dialog keeps clear of the window: its own header, footer and padding plus a margin above and below, and a margin at each side.
    private const double DialogChromeHeight = 330;
    private const double WindowSideMargins = 96;
    private const double SmallestDialogWidth = 720;
    // A PDF and a Word page are 880 wide at 100 % (the Width of their pages in DocumentViewerView.axaml: change both together); a PDF opens at the largest zoom that fits the document area.
    internal const double PageWidth = 880;
    internal const double WordPagePadding = 72;   // the Word page's side padding, Padding="72,64" in the XAML
    private const double PageSideMargins = 64;
    private const double LargestOpeningZoom = 150;
    // One flick of the wheel sends many events: without a pause it would run through several pages.
    private const long PageTurnPauseMilliseconds = 300;

    private DocumentViewerViewModel? _viewModel;
    private ScrollViewer? _dialogScroll;
    private Control? _room;
    private bool _openingZoomSet;
    private long _nextPageTurnAt;

    public DocumentViewerView()
    {
        InitializeComponent();
        // Tunnel: the scroll viewer would otherwise take the wheel event first, and it is the position before the
        // event that says whether the reader was already at the edge of the page. Handled events too: the dialog host
        // can claim wheel events before they get here.
        DocumentScroll.AddHandler(PointerWheelChangedEvent, OnDocumentWheel, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Holding the middle mouse button and dragging moves a zoomed page about.
        Controls.MiddleDragPan.Attach(DocumentScroll);
        DocumentScroll.SizeChanged += OnDocumentAreaSizeChanged;
        // The page strip makes a page's picture only when the strip shows its entry (RES-07); the list virtualises its entries.
        PageStrip.ContainerPrepared += (_, e) => _viewModel?.RequestThumbnail(e.Index);
    }

    private async void OnDocumentWheel(object? sender, PointerWheelEventArgs e)
    {
        if (_viewModel is not { } viewer) return;
        if (ZoomByWheel(e.Delta.Y, e.KeyModifiers))
        {
            e.Handled = true;
            return;
        }
        var step = viewer.PageStepForWheel(e.Delta.Y, DocumentScroll.Offset.Y, DocumentScroll.Extent.Height, DocumentScroll.Viewport.Height);
        if (step == 0) return;
        e.Handled = true;
        var now = Environment.TickCount64;
        if (now < _nextPageTurnAt) return;
        _nextPageTurnAt = now + PageTurnPauseMilliseconds;

        await viewer.GoToPage(viewer.PageNumber + step);
        // Going forward starts at the top of the next page, going back at the bottom of the previous one.
        var y = step > 0 ? 0 : Math.Max(0, DocumentScroll.Extent.Height - DocumentScroll.Viewport.Height);
        DocumentScroll.Offset = new Vector(DocumentScroll.Offset.X, y);
    }

    // The dialog frame scrolls anything taller than the window allows, which would carry the tools away with it.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _dialogScroll = DocumentArea.FindAncestorOfType<ScrollViewer>();
        // The room the dialog has: the dialog host, measured in the same scaled units as this view (the window's own size is
        // not: the whole app is laid out on a reference canvas and scaled). Without a host (a test, a plain window) the window.
        _room = (Control?)this.FindAncestorOfType<ShadUI.DialogHost>() ?? TopLevel.GetTopLevel(this);
        if (_room is not null) _room.SizeChanged += OnWindowSizeChanged;
        FitToWindow();
        LayoutUpdated += ShrinkDocumentAreaToFitDialog;
        LayoutUpdated += SetOpeningZoom;
    }

    private void OnWindowSizeChanged(object? sender, SizeChangedEventArgs e) => FitToWindow();

    /// <summary>Gives the document area the height the window allows and keeps the dialog inside the window's width.</summary>
    private void FitToWindow()
    {
        if (_room is null) return;
        var window = _room.Bounds.Size;
        if (window.Width <= 0 || window.Height <= 0) return;
        Frame.MaxWidth = Math.Max(SmallestDialogWidth, window.Width - WindowSideMargins);
        var height = Math.Max(SmallestDocumentAreaHeight, window.Height - DialogChromeHeight);
        DocumentArea.Height = height;
        DocumentArea.MaxHeight = height;
    }

    /// <summary>The toolbar's Fit Width (RES-07) fills the document area: the viewer is told its width whenever it changes.</summary>
    private void OnDocumentAreaSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (_viewModel is not null) _viewModel.ViewportWidth = e.NewSize.Width;
    }

    /// <summary>Once, when a PDF first shows: the largest zoom step up to 150 % at which the page still fits the width of the document area.</summary>
    private void SetOpeningZoom(object? sender, EventArgs e)
    {
        if (_openingZoomSet || _viewModel is not { IsPdf: true, ShowContent: true } viewer || DocumentScroll.Bounds.Width <= 0) return;
        _openingZoomSet = true;
        if (viewer.Zoom != 100) return;   // already chosen, by the reader or by whoever opened the viewer
        var fits = (DocumentScroll.Bounds.Width - PageSideMargins) / PageWidth * 100;
        viewer.Zoom = Math.Clamp(Math.Floor(fits / 25) * 25, 100, LargestOpeningZoom);
    }

    /// <summary>
    /// Zooms one step for a mouse wheel movement made with Ctrl (or Cmd) held: in when the wheel turns away from the user, out
    /// when it turns towards them. False (and no change) without the key, so the wheel scrolls and turns pages as usual.
    /// </summary>
    internal bool ZoomByWheel(double wheelDelta, KeyModifiers modifiers)
    {
        if ((modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 || wheelDelta == 0 || _viewModel is not { } viewer) return false;
        (wheelDelta > 0 ? viewer.ZoomInCommand : viewer.ZoomOutCommand).Execute(null);
        return true;
    }

    private void ShrinkDocumentAreaToFitDialog(object? sender, EventArgs e)
    {
        if (_dialogScroll is null) return;
        var overflow = _dialogScroll.Extent.Height - _dialogScroll.Viewport.Height;
        if (overflow <= 0.5 || DocumentArea.MaxHeight <= SmallestDocumentAreaHeight) return;
        DocumentArea.MaxHeight = Math.Max(SmallestDocumentAreaHeight, DocumentArea.MaxHeight - overflow);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as DocumentViewerViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.ViewportWidth = DocumentScroll?.Bounds.Width ?? 0;
        }
        ShowWordDocument();
    }

    // The dialog closes by removing this view: release the PDF and page images then.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LayoutUpdated -= ShrinkDocumentAreaToFitDialog;
        LayoutUpdated -= SetOpeningZoom;
        if (_room is not null) _room.SizeChanged -= OnWindowSizeChanged;
        _room = null;
        _viewModel?.Dispose();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentViewerViewModel.WordDocument)) ShowWordDocument();
    }

    private void ShowWordDocument() =>
        WordHost.Content = _viewModel?.WordDocument is { } document ? WordRenderer.Render(document) : null;
}

/// <summary>Turns a parsed Word document into controls on a white page.</summary>
internal static class WordRenderer
{
    private static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#1A1A1A"));
    private static readonly IBrush Rule = new SolidColorBrush(Color.Parse("#C8C8CC"));
    private const double BodySize = 14.5;     // 11 pt
    private const double PageContentWidth = DocumentViewerView.PageWidth - 2 * DocumentViewerView.WordPagePadding;

    public static Control Render(DocxDocument document)
    {
        var page = new StackPanel { Spacing = 6 };
        foreach (var block in document.Blocks) page.Children.Add(Block(block));
        return page;
    }

    private static Control Block(DocBlock block) => block switch
    {
        DocParagraph p => Paragraph(p),
        DocImage i => Picture(i),
        DocTable t => Table(t),
        _ => new Panel()
    };

    private static Control Paragraph(DocParagraph paragraph)
    {
        if (paragraph.Runs.Count == 0 || string.IsNullOrWhiteSpace(paragraph.Text))
            return new Panel { Height = 8 };

        var (size, weight) = paragraph switch
        {
            { IsTitle: true } => (28.0, FontWeight.SemiBold),
            { HeadingLevel: 1 } => (22.0, FontWeight.SemiBold),
            { HeadingLevel: 2 } => (18.0, FontWeight.SemiBold),
            { HeadingLevel: 3 } => (16.0, FontWeight.SemiBold),
            { HeadingLevel: > 3 } => (BodySize, FontWeight.SemiBold),
            _ => (BodySize, FontWeight.Normal)
        };

        var text = new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = Ink,
            FontSize = size,
            FontWeight = weight,
            LineHeight = size * 1.4,
            TextAlignment = paragraph.Alignment switch
            {
                DocAlignment.Center => TextAlignment.Center,
                DocAlignment.Right => TextAlignment.Right,
                DocAlignment.Justify => TextAlignment.Justify,
                _ => TextAlignment.Left
            },
            Margin = paragraph.HeadingLevel > 0 || paragraph.IsTitle ? new Thickness(0, 10, 0, 2) : default
        };

        var isHeading = paragraph.HeadingLevel > 0 || paragraph.IsTitle;
        var inlines = text.Inlines ??= new InlineCollection();
        foreach (var r in paragraph.Runs)
        {
            var run = new Run(r.Text);
            if (r.Bold) run.FontWeight = FontWeight.Bold;
            if (r.Italic) run.FontStyle = FontStyle.Italic;
            if (r.SizePt is { } pt && !isHeading) run.FontSize = pt * 96 / 72;
            if (r.Color is { } color && Color.TryParse(color, out var c)) run.Foreground = new SolidColorBrush(c);
            if (r.Superscript) run.BaselineAlignment = BaselineAlignment.Superscript;
            if (r.Subscript) run.BaselineAlignment = BaselineAlignment.Subscript;
            if (r.Underline || r.Strike)
            {
                var decorations = new TextDecorationCollection();
                if (r.Underline) decorations.AddRange(TextDecorations.Underline);
                if (r.Strike) decorations.AddRange(TextDecorations.Strikethrough);
                run.TextDecorations = decorations;
            }

            inlines.Add(run);
        }

        if (paragraph.ListMarker is null) return text;

        // List item: marker in its own column, indented by level.
        var item = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("28,*"),
            Margin = new Thickness(24 * paragraph.ListLevel, 0, 0, 0)
        };
        var marker = new TextBlock { Text = paragraph.ListMarker, Foreground = Ink, FontSize = BodySize, LineHeight = BodySize * 1.4 };
        Grid.SetColumn(text, 1);
        item.Children.Add(marker);
        item.Children.Add(text);
        return item;
    }

    private static Control Picture(DocImage image)
    {
        try
        {
            using var stream = new MemoryStream(image.Data);
            return new Image
            {
                Source = new Bitmap(stream),
                MaxWidth = PageContentWidth,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 4)
            };
        }
        catch (Exception e)
        {
            Services.LogService.Warn("Skipping a picture in a Word document", e);
            return new TextBlock { Text = "[picture]", Foreground = Rule, FontSize = BodySize };
        }
    }

    private static Control Table(DocTable table)
    {
        var columns = table.Rows.Count == 0 ? 0 : table.Rows.Max(r => r.Count);
        var grid = new Grid { Margin = new Thickness(0, 6) };
        for (var c = 0; c < columns; c++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (var r = 0; r < table.Rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var c = 0; c < table.Rows[r].Count; c++)
            {
                var content = new StackPanel { Spacing = 4 };
                foreach (var block in table.Rows[r][c]) content.Children.Add(Block(block));
                var cell = new Border
                {
                    BorderBrush = Rule,
                    BorderThickness = new Thickness(c == 0 ? 1 : 0, r == 0 ? 1 : 0, 1, 1),
                    Padding = new Thickness(8, 6),
                    Child = content
                };
                // A row with fewer cells than the widest row: let its last cell fill the rest.
                if (c == table.Rows[r].Count - 1 && c < columns - 1) Grid.SetColumnSpan(cell, columns - c);
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        return grid;
    }
}
