using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Olympus_2.Controls;

public partial class BlockCanvas
{
    /// <summary>
    /// The reference page (RPT.11): a page of a company PDF drawn faintly over every sheet, the size of the sheet, so blocks, margins and
    /// fonts can be lined up against it. It takes no clicks. Null draws none.
    /// </summary>
    public static readonly StyledProperty<IImage?> UnderlayProperty =
        AvaloniaProperty.Register<BlockCanvas, IImage?>(nameof(Underlay));

    /// <summary>How strongly the reference page is drawn, from 0 to 1.</summary>
    public static readonly StyledProperty<double> UnderlayOpacityProperty =
        AvaloniaProperty.Register<BlockCanvas, double>(nameof(UnderlayOpacity), 0.35);

    internal const string UnderlayClass = "Underlay";

    /// <summary>The reference page drawn over every sheet; null draws none.</summary>
    public IImage? Underlay
    {
        get => GetValue(UnderlayProperty);
        set => SetValue(UnderlayProperty, value);
    }

    /// <summary>How strongly the reference page is drawn, from 0 to 1.</summary>
    public double UnderlayOpacity
    {
        get => GetValue(UnderlayOpacityProperty);
        set => SetValue(UnderlayOpacityProperty, value);
    }

    /// <summary>The reference page as a layer of a sheet (stretched to the sheet, no clicks), or null when there is none.</summary>
    private Image? UnderlayLayer()
    {
        if (Underlay is not { } picture) return null;
        var image = new Image { Source = picture, Stretch = Stretch.Fill, Opacity = UnderlayOpacity, IsHitTestVisible = false };
        image.Classes.Add(UnderlayClass);
        return image;
    }

    /// <summary>Puts the reference page over a sheet's content; the content itself when there is none.</summary>
    private Control WithUnderlay(Control content) =>
        UnderlayLayer() is { } layer ? new Panel { Children = { content, layer } } : content;
}
