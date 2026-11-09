using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Imaging;
using Xunit;

namespace Olympus_2.Tests.Imaging;

public class ImageTextLayoutTests
{
    static readonly MeasureText M = (t, size, _) => (t.Length * size * 0.5, size * 1.25);

    static ImageTextContent Content() => new()
    {
        Title = "CT · Head 5 mm",
        StudyDate = "2026-11-03",
        SliceCounter = "12 / 40",
        WidestSliceCounter = "40 / 40",
        Position = "z = -42.5 mm",
        Technique = new[] { "120 kV", "250 mA", "Hr40", "Slice 5 mm" },
        Window = "W 400  L 40",
        PresetName = "Soft tissue",
        Zoom = "Zoom 120 %",
        Letters = new EdgeLetters("R", "L", "A", "P"),
        MmPerPixel = 0.5,
    };

    static ImageTextPlan Plan(ImageTextContent c, double w, double h, IReadOnlyList<LabelRequest>? labels = null) =>
        ImageTextLayout.Arrange(c, labels ?? Array.Empty<LabelRequest>(), w, h, 1.0, 1.0, M);

    static LabelRequest Req(TextRect bounds, string? name = null, IReadOnlyList<LabelLine>? lines = null, bool selected = false) =>
        new(bounds, name, lines ?? new[] { new LabelLine("", "42.5 mm") }, selected);

    static List<TextRect> Boxes(ImageTextPlan p)
    {
        var l = new List<TextRect>();
        foreach (var b in new[] { p.TopLeft, p.TopRight, p.BottomLeft, p.BottomRight, p.ScaleBarLabel })
            if (b != null) l.Add(b.Box);
        foreach (var b in p.Letters) l.Add(b.Box);
        return l;
    }

    static void AssertNoOverlap(ImageTextPlan p)
    {
        var boxes = Boxes(p);
        for (int i = 0; i < boxes.Count; i++)
            for (int j = i + 1; j < boxes.Count; j++)
                Assert.False(boxes[i].Intersects(boxes[j]), $"{boxes[i]} overlaps {boxes[j]}");
    }

    [Fact]
    public void All_four_corners_and_no_overlaps_in_a_large_pane()
    {
        var p = Plan(Content(), 900, 700);
        Assert.NotNull(p.TopLeft);
        Assert.NotNull(p.TopRight);
        Assert.NotNull(p.BottomLeft);
        Assert.NotNull(p.BottomRight);
        AssertNoOverlap(p);
        foreach (var b in Boxes(p))
        {
            Assert.True(b.X >= 0 && b.Y >= 0 && b.Right <= 900 && b.Bottom <= 700, $"{b} outside the pane");
        }
    }

    [Theory]
    [InlineData(1560.0, 900.0)]
    [InlineData(770.0, 900.0)]
    [InlineData(770.0, 440.0)]
    [InlineData(330.0, 300.0)]
    [InlineData(288.0, 500.0)]
    public void No_overlaps_at_common_pane_sizes(double w, double h)
    {
        AssertNoOverlap(Plan(Content(), w, h));
    }

    [Fact]
    public void Narrow_pane_drops_technique_before_the_preset_name()
    {
        for (double w = 900; w >= 210; w -= 10)
        {
            var p = Plan(Content(), w, 500);
            bool hasPreset = p.BottomRight != null && p.BottomRight.Runs.Any(r => r.Text.Contains("Soft tissue"));
            if (!hasPreset) Assert.Null(p.BottomLeft);
            if (w == 900)
            {
                Assert.NotNull(p.BottomLeft);
                Assert.True(hasPreset);
            }
        }
    }

    [Fact]
    public void Tiny_pane_keeps_only_title_and_counter()
    {
        var p = Plan(Content(), 180, 120);
        Assert.Null(p.BottomLeft);
        Assert.Null(p.BottomRight);
        Assert.Null(p.ScaleBar);
        Assert.Single(p.TopLeft!.Runs);
        Assert.Single(p.TopRight!.Runs);
    }

    [Fact]
    public void Counter_block_keeps_its_width()
    {
        var a = Plan(Content() with { SliceCounter = "1 / 40", Position = "" }, 900, 700);
        var b = Plan(Content() with { SliceCounter = "40 / 40", Position = "" }, 900, 700);
        Assert.Equal(a.TopRight!.Box.Width, b.TopRight!.Box.Width);
    }

    [Fact]
    public void Text_hidden_or_empty_pane_gives_the_empty_plan()
    {
        Assert.Same(ImageTextPlan.Empty, Plan(Content() with { ShowText = false }, 900, 700));
        Assert.Same(ImageTextPlan.Empty, Plan(Content(), 0, 700));
        Assert.Same(ImageTextPlan.Empty, Plan(Content(), 900, 0));
    }

    [Fact]
    public void No_geometry_gives_no_letters_and_no_scale_bar()
    {
        var p = Plan(Content() with { Letters = null, MmPerPixel = null, Position = "" }, 900, 700);
        Assert.Empty(p.Letters);
        Assert.Null(p.ScaleBar);
        Assert.Single(p.TopRight!.Runs);
    }

    [Fact]
    public void A_very_long_title_is_trimmed_and_stays_inside_the_pane()
    {
        var p = Plan(Content() with { Title = new string('T', 200) }, 600, 400);
        Assert.True(p.TopLeft!.Box.Right <= 600);
        Assert.EndsWith("…", p.TopLeft.Runs[0].Text);
    }

    [Theory]
    [InlineData(800.0, 2.0, 1.0, 100.0)]
    [InlineData(800.0, 0.5, 1.0, 200.0)]
    [InlineData(800.0, 10.0, 1.0, 20.0)]
    [InlineData(100.0, 2.0, 1.0, null)]
    [InlineData(1600.0, 4.0, 2.0, 100.0)]
    public void Scale_bar_length(double paneWidth, double pixelsPerMm, double unit, double? expected)
    {
        Assert.Equal(expected, ImageTextLayout.ScaleBarLengthMm(paneWidth, pixelsPerMm, unit));
    }

    [Fact]
    public void Label_goes_right_of_its_shape_without_a_leader()
    {
        var p = Plan(Content(), 900, 700, new[] { Req(new TextRect(300, 300, 60, 40)) });
        Assert.Equal(368, p.Labels[0]!.Box.X);
        Assert.Equal(300, p.Labels[0]!.Box.Y);
        Assert.Empty(p.Leaders);
    }

    [Fact]
    public void Label_moves_below_when_the_right_is_off_the_pane()
    {
        // No orientation letters: the right-hand letter would sit where "below" is, and a label avoids letters.
        var p = Plan(Content() with { Letters = null }, 900, 700, new[] { Req(new TextRect(840, 300, 50, 40)) });
        Assert.Equal(348, p.Labels[0]!.Box.Y);
        Assert.Single(p.Leaders);
    }

    [Theory]
    [InlineData(135, 230)]   // four panes in a 720 px viewer window
    [InlineData(199, 400)]
    [InlineData(230, 400)]   // not tiny, but the position line leaves the title less than its minimum
    public void In_a_small_pane_the_title_stops_before_the_slice_counter(double width, double height)
    {
        var p = Plan(Content(), width, height, new[] { Req(new TextRect(40, 80, 30, 30)) });
        Assert.NotNull(p.TopRight);
        if (p.TopLeft is { } title) Assert.True(title.Box.Right + 12 <= p.TopRight!.Box.X + 0.5, $"title ends {title.Box.Right}, counter starts {p.TopRight.Box.X}");
    }

    [Fact]
    public void A_tiny_pane_has_no_measurement_labels()
    {
        var p = Plan(Content(), 135, 230, new[] { Req(new TextRect(40, 80, 30, 30)) });
        Assert.Null(Assert.Single(p.Labels));
        Assert.Empty(p.Leaders);
    }

    [Fact]
    public void Second_label_avoids_the_first()
    {
        var shape = new TextRect(300, 300, 60, 40);
        var p = Plan(Content(), 900, 700, new[] { Req(shape), Req(shape) });
        Assert.False(p.Labels[0]!.Box.Intersects(p.Labels[1]!.Box));
    }

    [Fact]
    public void Label_avoids_the_corner_text()
    {
        var p = Plan(Content(), 900, 700, new[] { Req(new TextRect(2, 2, 4, 4)) });
        Assert.False(p.Labels[0]!.Box.Intersects(p.TopLeft!.Box));
    }

    [Fact]
    public void Selection_does_not_move_labels()
    {
        var s1 = new TextRect(300, 300, 60, 40);
        var s2 = new TextRect(500, 300, 60, 40);
        var none = Plan(Content(), 900, 700, new[] { Req(s1), Req(s2) });
        var first = Plan(Content(), 900, 700, new[] { Req(s1, selected: true), Req(s2) });
        var second = Plan(Content(), 900, 700, new[] { Req(s1), Req(s2, selected: true) });
        Assert.Equal(none.Labels[0]!.Box, first.Labels[0]!.Box);
        Assert.Equal(none.Labels[1]!.Box, first.Labels[1]!.Box);
        Assert.Equal(none.Labels[0]!.Box, second.Labels[0]!.Box);
        Assert.Equal(none.Labels[1]!.Box, second.Labels[1]!.Box);
        Assert.Equal(TextAccent.Selection, first.Labels[0]!.Accent);
        Assert.Equal(TextAccent.Selection, second.Labels[1]!.Accent);
    }

    [Fact]
    public void Compact_pane_shortens_the_label()
    {
        var lines = new[] { new LabelLine("Mean", "10 HU"), new LabelLine("SD", "2 HU"), new LabelLine("Area", "5 mm²") };
        var p = Plan(Content(), 300, 300, new[] { Req(new TextRect(100, 100, 40, 40), "Region 1", lines) });
        Assert.Equal(2, p.Labels[0]!.Runs.Select(r => r.Y).Distinct().Count());
    }

    [Fact]
    public void A_shape_outside_the_pane_has_no_label()
    {
        var p = Plan(Content(), 900, 700, new[] { Req(new TextRect(-200, -200, 50, 50)) });
        Assert.Null(p.Labels[0]);
    }

    [Fact]
    public void A_label_wider_than_the_pane_is_trimmed()
    {
        var note = new[] { new LabelLine("", new string('n', 200)) };
        var p = Plan(Content(), 300, 300, new[] { Req(new TextRect(100, 100, 40, 40), null, note) });
        Assert.True(p.Labels[0]!.Box.Width <= 292);
    }
}
