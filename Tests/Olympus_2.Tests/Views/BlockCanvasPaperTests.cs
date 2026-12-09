using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Xunit;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The block canvas's paper (D289): block pictures, page flow, views, redline, ghost drop and editing on the page.</summary>
public class BlockCanvasPaperTests
{
    private sealed class FakeHost : ILayoutHost
    {
        private ReportLayout _layout;
        private string? _selected;

        public FakeHost(ReportLayout layout) => _layout = layout;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ReportLayout Layout => _layout;

        public string? SelectedBlockId
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedBlockId)));
            }
        }

        public bool CanEdit => true;

        public IReadOnlyList<TestChoice> TestChoices { get; } = new List<TestChoice>();

        public IReadOnlyList<string> SectionChoices { get; } = new List<string>();

        public bool Apply(LayoutEdit edit)
        {
            if (!edit.Ok) return false;
            _layout = edit.Layout;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Layout)));
            return true;
        }
    }

    private static ReportBlock Text(string id, string text)
    {
        var block = new ReportBlock { Type = "text", Id = id };
        block.Props["text"] = text;
        return block;
    }

    private static ReportBlock Spacer(string id, double height)
    {
        var block = new ReportBlock { Type = "spacer", Id = id };
        block.Props["height"] = height;
        return block;
    }

    private static (Window Window, BlockCanvas Canvas, FakeHost Host) Show(ReportLayout layout, CanvasView view = CanvasView.Pages, bool redline = false)
    {
        BlockPictureCache.Synchronous = true;
        var host = new FakeHost(layout);
        var sample = SampleReportContext.Build(Modalities.CT, SampleScenario.Typical);
        var canvas = new BlockCanvas
        {
            Host = host,
            View = view,
            Redline = redline,
            Sample = new SampleReport(SampleReportContext.ForLayout(sample, layout), "test-" + Guid.NewGuid()),
        };
        var window = TestWindows.Show(canvas, 1600, 1000);
        window.UpdateLayout();
        return (window, canvas, host);
    }

    private static IEnumerable<Border> Cards(BlockCanvas canvas, string id) =>
        canvas.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("BlockCard") && Equals(b.Tag, id));

    [AvaloniaFact]
    public void Each_block_is_a_picture_at_its_true_width_on_a_sheet_of_paper()
    {
        var layout = new ReportLayout { Header = { Text("h1", "{site.name}") }, Body = { Text("b1", "Hello {unit.model}") } };
        var (window, canvas, _) = Show(layout);
        try
        {
            Assert.True(canvas.IsPaper);
            Assert.Equal(new[] { "h1", "b1" }, canvas.CardIds);
            var image = Cards(canvas, "b1").Single().GetVisualDescendants().OfType<Image>().Single();
            Assert.NotNull(image.Source);
            var bodyWidth = Olympus_2.Services.Reporting.Blocks.ReportStyle.ContentSize(layout.Page).Width;
            Assert.Equal(bodyWidth * canvas.PixelsPerPoint, image.Width, 1);
            Assert.Equal(1, canvas.PaperSheetCount);
        }
        finally
        {
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void The_canvas_says_which_page_is_at_the_top_and_nothing_in_Spread()
    {
        var layout = new ReportLayout { Body = { Spacer("s1", 400), Spacer("s2", 400), Text("t", "After") } };
        var (window, canvas, _) = Show(layout);
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Page 1 of 2", canvas.PageInViewText);
            canvas.View = CanvasView.Spread;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Assert.Null(canvas.PageInViewText);
        }
        finally
        {
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void A_body_taller_than_a_page_flows_on_to_the_next_sheet()
    {
        var layout = new ReportLayout { Body = { Spacer("s1", 400), Spacer("s2", 400), Text("t", "After") } };
        var (window, canvas, _) = Show(layout);
        try
        {
            Assert.Equal(2, canvas.PaperSheetCount);
            Assert.Contains(canvas.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Page 2 (the body flows on)");
            Assert.Equal(new[] { "s1", "s2", "t" }, canvas.CardIds);
        }
        finally
        {
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void A_page_break_starts_a_sheet_and_a_cover_page_has_its_own()
    {
        var layout = new ReportLayout
        {
            Body = { new ReportBlock { Type = "coverPage", Id = "cv" }, Text("a", "One"), new ReportBlock { Type = "pageBreak", Id = "pb" }, Text("b", "Two") },
        };
        var (window, canvas, _) = Show(layout);
        try
        {
            Assert.Equal(3, canvas.PaperSheetCount);
            Assert.Contains(canvas.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Cover page");
        }
        finally
        {
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void Client_and_internal_draws_both_copies_and_leaves_internal_blocks_out_of_the_client_copy()
    {
        var secret = Text("x", "Internal only");
        secret.Tags.Add("internal");
        var layout = new ReportLayout { Body = { Text("a", "Both"), secret } };
        var (window, canvas, _) = Show(layout, CanvasView.ClientAndInternal);
        try
        {
            Assert.Contains(canvas.GetVisualDescendants().OfType<TextBlock>(), t => t.Text!.StartsWith("Client copy"));
            Assert.Contains(canvas.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("HiddenBlock") && Equals(b.Tag, "x"));
            Assert.Equal(new[] { "a", "x" }, canvas.CardIds);   // only the internal copy takes part in selection
        }
        finally
        {
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void Spread_and_redline_draw_without_error()
    {
        var layout = new ReportLayout { Body = { Spacer("s1", 500), Spacer("s2", 500) } };
        var (window, canvas, _) = Show(layout, CanvasView.Spread, redline: true);
        try
        {
            Assert.Equal(2, canvas.PaperSheetCount);
            Assert.Contains(canvas.GetVisualDescendants().OfType<TextBlock>(), t => t.Text!.StartsWith("Margin "));
            Assert.Contains(canvas.GetVisualDescendants().OfType<TextBlock>(), t => t.Text!.EndsWith(" pt") && t.IsVisible && t.Text.Contains('×'));
            Assert.NotNull(window.CaptureRenderedFrame());
        }
        finally
        {
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void A_drop_on_the_paper_inserts_where_it_lands()
    {
        var layout = new ReportLayout { Body = { Text("a", "One"), Text("b", "Two") } };
        var (window, canvas, host) = Show(layout);
        try
        {
            var b = Cards(canvas, "b").Single();
            var point = b.TranslatePoint(new Point(10, 1), canvas)!.Value;
            Assert.True(canvas.Drop(new BlockDragItem("heading", null), point));
            Assert.Equal("heading", host.Layout.Body[1].Type);
        }
        finally
        {
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void Typing_a_closing_bracket_on_the_page_applies_the_token()
    {
        var layout = new ReportLayout { Body = { Text("a", "Unit ") } };
        var (window, canvas, host) = Show(layout);
        try
        {
            Assert.True(canvas.BeginInlineEdit("a"));
            Dispatcher.UIThread.RunJobs();
            var box = canvas.InlineEditBox!;
            box.Text = "Unit {unit.mo";
            box.CaretIndex = box.Text.Length;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("unit.model", canvas.TokenChoices);
            Assert.Equal("Unit ", host.Layout.Body[0].Str("text"));   // not applied while the token is open

            box.Text = "Unit {unit.model}";
            box.CaretIndex = box.Text.Length;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Unit {unit.model}", host.Layout.Body[0].Str("text"));
            Assert.Empty(canvas.TokenChoices);
        }
        finally
        {
            canvas.EndInlineEdit(commit: false);
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void Choosing_a_token_closes_it_and_applies_the_text()
    {
        var layout = new ReportLayout { Body = { new ReportBlock { Type = "heading", Id = "h" } } };
        var (window, canvas, host) = Show(layout);
        try
        {
            Assert.True(canvas.BeginInlineEdit("h"));
            var box = canvas.InlineEditBox!;
            box.Text = "{site.na";
            box.CaretIndex = box.Text.Length;
            canvas.ChooseToken("site.name");
            Assert.Equal("{site.name}", host.Layout.Body[0].Str("text"));
        }
        finally
        {
            canvas.EndInlineEdit(commit: false);
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [AvaloniaFact]
    public void Only_text_and_heading_blocks_are_edited_on_the_page()
    {
        var layout = new ReportLayout { Body = { new ReportBlock { Type = "summaryTable", Id = "s" } } };
        var (window, canvas, _) = Show(layout);
        try
        {
            Assert.False(canvas.BeginInlineEdit("s"));
        }
        finally
        {
            window.Close();
            BlockPictureCache.Synchronous = false;
        }
    }

    [Theory]
    [InlineData("Unit {unit.mo", 13, "unit.mo")]
    [InlineData("Unit {", 6, "")]
    [InlineData("Unit {unit.model} ok", 20, null)]
    [InlineData("No token", 8, null)]
    public void The_open_token_is_what_follows_an_unclosed_bracket(string text, int caret, string? expected) =>
        Assert.Equal(expected, BlockCanvas.OpenToken(text, caret));

    [Fact]
    public void Token_matches_put_names_that_start_with_the_text_first()
    {
        var matches = BlockCanvas.MatchTokens("model");
        Assert.NotEmpty(matches);
        Assert.Contains("unit.model", matches);
        Assert.Equal("session.testDate", BlockCanvas.MatchTokens("session.testD")[0]);
    }
}
