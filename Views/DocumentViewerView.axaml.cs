using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class DocumentViewerView : UserControl
{
    // A whole US Letter page at the 880 wide page size, with its margins: 880 × 11 / 8.5 + 48.
    private const double FullPageHeight = 1190;
    private const double SmallestDocumentAreaHeight = 480;
    // The dialog's header, toolbar and padding, and a little of the page left showing above and below it.
    private const double HeightAroundDocumentArea = 235;

    private DocumentViewerViewModel? _viewModel;

    public DocumentViewerView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as DocumentViewerViewModel;
        if (_viewModel is not null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        ShowWordDocument();
    }

    // Tall enough for a whole page, but never so tall that the toolbar leaves a small window.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        var windowHeight = (TopLevel.GetTopLevel(this)?.ClientSize.Height ?? 0) / UiScaleService.CurrentScale;
        DocumentArea.MaxHeight = Math.Clamp(windowHeight - HeightAroundDocumentArea, SmallestDocumentAreaHeight, FullPageHeight);
    }

    // The dialog closes by removing this view: release the PDF and page images then.
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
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
    private const double PageContentWidth = 880 - 2 * 72;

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
