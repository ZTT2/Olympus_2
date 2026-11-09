using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Imaging;

/// <summary>One caption and value pair of a measurement label.</summary>
public sealed record LabelLine(string Caption, string Value);

/// <summary>The orientation letters drawn at the four edges of a pane.</summary>
public sealed record EdgeLetters(string Left, string Right, string Top, string Bottom);

/// <summary>A rectangle of image text, in pane coordinates.</summary>
public readonly record struct TextRect(double X, double Y, double Width, double Height)
{
    /// <summary>The x coordinate of the right edge.</summary>
    public double Right => X + Width;

    /// <summary>The y coordinate of the bottom edge.</summary>
    public double Bottom => Y + Height;

    /// <summary>True when this rectangle and <paramref name="o"/> overlap.</summary>
    public bool Intersects(TextRect o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
}

/// <summary>How a piece of image text is emphasised.</summary>
public enum TextAccent { None, Measurement, Selection }

/// <summary>One run of text placed at a position, with its font size and emphasis.</summary>
public sealed record TextRun(string Text, double X, double Y, double FontSize, bool Semibold = false, bool Dim = false);

/// <summary>A block of image text: its box, the runs inside it and its accent.</summary>
public sealed record TextBlockPlan(TextRect Box, IReadOnlyList<TextRun> Runs, TextAccent Accent = TextAccent.None);

/// <summary>A leader line from a measurement label to its shape.</summary>
public sealed record LeaderPlan(double X1, double Y1, double X2, double Y2, TextAccent Accent);

/// <summary>The scale bar: its horizontal extent, its height and the length in millimetres it stands for.</summary>
public sealed record ScaleBarPlan(double X1, double X2, double Y, double TickHeight, double LengthMm);

/// <summary>A request to lay out the measurement label of one shape.</summary>
public sealed record LabelRequest(TextRect ShapeBounds, string? Name, IReadOnlyList<LabelLine> Lines, bool Selected);

/// <summary>Measures a string at a font size, returning its width and height.</summary>
public delegate (double Width, double Height) MeasureText(string text, double fontSize, bool semibold);

/// <summary>The text drawn over one image: corner text, orientation letters, scale and measurement values.</summary>
public sealed record ImageTextContent
{
    /// <summary>The title line of the corner text.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The study date shown in the corner text.</summary>
    public string StudyDate { get; init; } = string.Empty;

    /// <summary>The marker lines of the corner text.</summary>
    public IReadOnlyList<string> Markers { get; init; } = Array.Empty<string>();

    /// <summary>The slice counter for the current slice.</summary>
    public string SliceCounter { get; init; } = string.Empty;

    /// <summary>The widest slice counter, used to reserve room so the text does not jump.</summary>
    public string WidestSliceCounter { get; init; } = string.Empty;

    /// <summary>The slice position line of the corner text.</summary>
    public string Position { get; init; } = string.Empty;

    /// <summary>The technique lines of the corner text.</summary>
    public IReadOnlyList<string> Technique { get; init; } = Array.Empty<string>();

    /// <summary>The window and level line of the corner text.</summary>
    public string Window { get; init; } = string.Empty;

    /// <summary>The name of the window preset in use, or null for a custom window.</summary>
    public string? PresetName { get; init; }

    /// <summary>The zoom line of the corner text, or null when not shown.</summary>
    public string? Zoom { get; init; }

    /// <summary>The orientation letters at the pane edges, or null when not shown.</summary>
    public EdgeLetters? Letters { get; init; }

    /// <summary>The millimetres per pixel used for the scale bar, or null when unknown.</summary>
    public double? MmPerPixel { get; init; }

    /// <summary>True when the image text is shown at all.</summary>
    public bool ShowText { get; init; } = true;
}

/// <summary>The laid-out image text of one pane. Each member is null when that part is not drawn.</summary>
public sealed record ImageTextPlan
{
    /// <summary>The block in the top-left corner.</summary>
    public TextBlockPlan? TopLeft { get; init; }

    /// <summary>The block in the top-right corner.</summary>
    public TextBlockPlan? TopRight { get; init; }

    /// <summary>The block in the bottom-left corner.</summary>
    public TextBlockPlan? BottomLeft { get; init; }

    /// <summary>The block in the bottom-right corner.</summary>
    public TextBlockPlan? BottomRight { get; init; }

    /// <summary>The orientation letters, one block per edge.</summary>
    public IReadOnlyList<TextBlockPlan> Letters { get; init; } = Array.Empty<TextBlockPlan>();

    /// <summary>The scale bar, or null when not drawn.</summary>
    public ScaleBarPlan? ScaleBar { get; init; }

    /// <summary>The label of the scale bar, or null when not drawn.</summary>
    public TextBlockPlan? ScaleBarLabel { get; init; }

    /// <summary>One entry per label request, in the same order; null where the request has no label.</summary>
    public IReadOnlyList<TextBlockPlan?> Labels { get; init; } = Array.Empty<TextBlockPlan?>();

    /// <summary>The leader lines from measurement labels to their shapes.</summary>
    public IReadOnlyList<LeaderPlan> Leaders { get; init; } = Array.Empty<LeaderPlan>();

    /// <summary>A plan with nothing drawn.</summary>
    public static readonly ImageTextPlan Empty = new();
}
