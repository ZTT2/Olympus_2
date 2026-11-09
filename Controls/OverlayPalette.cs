using Avalonia.Media;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Controls;

/// <summary>
/// Colors for everything the DICOM image canvas draws over an image. They are the same in every theme (the image is
/// theme-independent) and each one stays legible on both black and bright areas: lines get a dark under-stroke and
/// text sits on the <see cref="LabelBackground"/> box.
/// </summary>
internal static class OverlayPalette
{
    public static readonly IBrush Viewport = Brushes.Black;
    public static readonly IBrush BlackoutFill = Brushes.Black;
    public static readonly IBrush CornerText = Brushes.White;
    public static readonly IBrush HintText = new SolidColorBrush(Color.FromRgb(0xC8, 0xC8, 0xCC));
    public static readonly IBrush ErrorText = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x80));
    public static readonly IBrush LabelBackground = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0));
    public static readonly IBrush Dimmer = new SolidColorBrush(Color.FromArgb(0xA0, 0, 0, 0));

    private static readonly IBrush MeasurementBrush = new SolidColorBrush(Color.FromUInt32(OverlayColors.Measurement));
    private static readonly IBrush SelectionBrush = new SolidColorBrush(Color.FromUInt32(OverlayColors.Selection));
    private static readonly IBrush UnderStrokeBrush = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));

    /// <summary>Measurement lines (1.5 px).</summary>
    public static readonly IPen Measurement = new Pen(MeasurementBrush, 1.5);

    /// <summary>The selected annotation (2 px).</summary>
    public static readonly IPen Selection = new Pen(SelectionBrush, 2);

    /// <summary>Drawn under <see cref="Measurement"/> so it shows on bright image areas.</summary>
    public static readonly IPen MeasurementUnderStroke = new Pen(UnderStrokeBrush, 3);

    /// <summary>Drawn under <see cref="Selection"/>.</summary>
    public static readonly IPen SelectionUnderStroke = new Pen(UnderStrokeBrush, 4);

    /// <summary>Regular image text.</summary>
    public static readonly IBrush LabelText = Brushes.White;

    /// <summary>Secondary image text (white at 80 %).</summary>
    public static readonly IBrush LabelDimText = new SolidColorBrush(Colors.White, 0.8);

    /// <summary>Measurement lines drawn dashed (for example an unconfirmed or derived shape).</summary>
    public static readonly IPen MeasurementDashed = new Pen(MeasurementBrush, 1.5, new DashStyle(new double[] { 4, 3 }, 0));

    /// <summary>The selected annotation drawn dashed.</summary>
    public static readonly IPen SelectionDashed = new Pen(SelectionBrush, 2, new DashStyle(new double[] { 4, 3 }, 0));

    /// <summary>The measurement colour, for a label's left edge and leaders.</summary>
    public static readonly IBrush MeasurementAccent = MeasurementBrush;

    /// <summary>The selection colour, for a label's left edge and leaders.</summary>
    public static readonly IBrush SelectionAccent = SelectionBrush;

    /// <summary>The scale bar and its ticks.</summary>
    public static readonly IPen ScaleBar = new Pen(Brushes.White, 1.5);

    /// <summary>Drawn under <see cref="ScaleBar"/>.</summary>
    public static readonly IPen ScaleBarUnderStroke = new Pen(UnderStrokeBrush, 3.5);

    /// <summary>The under-stroke of a leader line.</summary>
    public static readonly IPen LeaderUnderStroke = new Pen(UnderStrokeBrush, 2.5);

    /// <summary>The active pane's border; differs from <see cref="Selection"/> so the two never read as the same thing.</summary>
    public static readonly IPen ActivePaneBorder = new Pen(new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80)), 2);

    /// <summary>The outline of a pane while a series from the series list is dragged over it.</summary>
    public static readonly IPen DropTargetBorder = new Pen(new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80)), 2);

    /// <summary>The wash over a pane while a series from the series list is dragged over it (accent at about 20 %).</summary>
    public static readonly IBrush DropTargetWash = new SolidColorBrush(Color.FromArgb(0x33, 0x4A, 0xDE, 0x80));

    /// <summary>Black-out editor outline of rectangles that will be blacked out.</summary>
    public static readonly IPen BlackoutOutline = new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x80)), 1.5, new DashStyle(new double[] { 4, 3 }, 0));
}
