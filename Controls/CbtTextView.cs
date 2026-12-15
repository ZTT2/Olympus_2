using System.Collections.Generic;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Olympus_2.Models.Cbt;

namespace Olympus_2.Controls;

/// <summary>
/// Shows a CBT text block (<see cref="CbtMarkdown"/>): headings in the full foreground colour, paragraphs, bulleted and numbered
/// lists, bold, italic, code and web links. The text can be selected and copied. A link runs <see cref="LinkCommand"/> with its address.
/// Presentation only; the parsing is pure and tested in <see cref="CbtMarkdown"/>.
/// </summary>
public sealed class CbtTextView : StackPanel
{
    public static readonly StyledProperty<IReadOnlyList<CbtTextBlock>?> BlocksProperty =
        AvaloniaProperty.Register<CbtTextView, IReadOnlyList<CbtTextBlock>?>(nameof(Blocks));

    public static readonly StyledProperty<ICommand?> LinkCommandProperty =
        AvaloniaProperty.Register<CbtTextView, ICommand?>(nameof(LinkCommand));

    static CbtTextView()
    {
        BlocksProperty.Changed.AddClassHandler<CbtTextView>((view, _) => view.Rebuild());
    }

    public CbtTextView()
    {
        Bind(SpacingProperty, this.GetResourceObservable("SpaceMd"));
    }

    public IReadOnlyList<CbtTextBlock>? Blocks
    {
        get => GetValue(BlocksProperty);
        set => SetValue(BlocksProperty, value);
    }

    public ICommand? LinkCommand
    {
        get => GetValue(LinkCommandProperty);
        set => SetValue(LinkCommandProperty, value);
    }

    private void Rebuild()
    {
        Children.Clear();
        if (Blocks is not { } blocks) return;
        _termScope = new HashSet<string>();
        foreach (var block in blocks) Children.Add(Make(block));
    }

    private HashSet<string> _termScope = new();

    private Control Make(CbtTextBlock block)
    {
        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap };
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(
            block.Kind is CbtTextBlockKind.Heading1 or CbtTextBlockKind.Heading2 or CbtTextBlockKind.Heading3
                ? "ForegroundColor"
                : "ForegroundLeadColor"));
        var size = block.Kind switch
        {
            CbtTextBlockKind.Heading1 => "FontSizeTitle",
            CbtTextBlockKind.Heading2 => "FontSizeSubtitle",
            CbtTextBlockKind.Heading3 => "FontSizeBodyLarge",
            _ => "FontSizeBodyLarge"
        };
        text.Bind(TextBlock.FontSizeProperty, text.GetResourceObservable(size));
        if (block.Kind is CbtTextBlockKind.Heading1 or CbtTextBlockKind.Heading2 or CbtTextBlockKind.Heading3)
            text.FontWeight = FontWeight.SemiBold;
        foreach (var span in block.Spans) text.Inlines!.Add(Inline(span));

        if (block.Kind is not (CbtTextBlockKind.Bullet or CbtTextBlockKind.Numbered)) return text;

        // A list item: the marker in its own column, so wrapped lines line up under the text.
        var marker = new TextBlock
        {
            Text = block.Kind == CbtTextBlockKind.Bullet ? "•" : $"{block.Number}.",
            MinWidth = 24,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        marker.Bind(TextBlock.ForegroundProperty, marker.GetResourceObservable("PrimaryColor"));
        marker.Bind(TextBlock.FontSizeProperty, marker.GetResourceObservable("FontSizeBodyLarge"));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(text, 1);
        row.Children.Add(marker);
        row.Children.Add(text);
        return row;
    }

    private Inline Inline(CbtTextSpan span)
    {
        if (span.Url is { } url)
        {
            var link = new TextBlock { Text = span.Text, Cursor = new Cursor(StandardCursorType.Hand), TextDecorations = TextDecorations.Underline };
            ToolTip.SetTip(link, url);
            link.Bind(TextBlock.ForegroundProperty, link.GetResourceObservable("PrimaryColor"));
            link.Bind(TextBlock.FontSizeProperty, link.GetResourceObservable("FontSizeBodyLarge"));
            link.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton != MouseButton.Left) return;
                if (LinkCommand?.CanExecute(url) == true) LinkCommand.Execute(url);
                e.Handled = true;
            };
            return new InlineUIContainer(link) { BaselineAlignment = BaselineAlignment.TextBottom };
        }
        var run = new Run(span.Text);
        if (span.Bold) run.FontWeight = FontWeight.SemiBold;
        if (span.Italic) run.FontStyle = FontStyle.Italic;
        if (span.Code)
        {
            run.FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace");
            run.Bind(TextElement.BackgroundProperty, this.GetResourceObservable("SurfaceRaisedColor"));
        }
        if (span.Bold || span.Code) run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("ForegroundColor"));
        return run;
    }
}
