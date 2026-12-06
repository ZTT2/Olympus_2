using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>The report designer canvas's sample data (SampleReportContext) and block pictures (BlockPictures), D289.</summary>
public class SampleReportContextTests
{
    [Fact]
    public void Every_modality_gets_a_sample_unit_suite_and_session_of_its_own()
    {
        foreach (var modality in Modalities.All)
        {
            var context = SampleReportContext.Build(modality, SampleScenario.AllPass);
            Assert.Equal(modality, context.Unit.Modality);
            Assert.Equal(modality, context.Session.UnitType);
            Assert.NotNull(context.Suite);
            Assert.NotEmpty(context.Session.Results);
            Assert.Equal(TestSession.Complete, context.Session.Status);
            Assert.True(context.Session.IsSigned, modality);
        }
    }

    [Fact]
    public void An_MRI_sample_has_MRI_tests_and_a_CT_sample_CT_tests()
    {
        var ct = SampleReportContext.Build(Modalities.CT, SampleScenario.Typical);
        var mri = SampleReportContext.Build(Modalities.MRI, SampleScenario.Typical);
        var ctTests = ct.Session.Results.Select(r => r.TestId).ToHashSet();
        var mriTests = mri.Session.Results.Select(r => r.TestId).ToHashSet();
        Assert.NotEqual(ctTests, mriTests);
        Assert.Contains(ct.Session.Results, r => r.ResultValue is not null);
        Assert.Contains(mri.Session.Results, r => r.ResultValue is not null);
        Assert.NotEqual(ct.Unit.Model, mri.Unit.Model);
    }

    [Fact]
    public void The_scenarios_differ_as_their_names_say()
    {
        var typical = SampleReportContext.Build(Modalities.CT, SampleScenario.Typical);
        var pass = SampleReportContext.Build(Modalities.CT, SampleScenario.AllPass);
        var empty = SampleReportContext.Build(Modalities.CT, SampleScenario.NothingRecorded);
        var longText = SampleReportContext.Build(Modalities.CT, SampleScenario.LongText);

        Assert.Contains(typical.Session.Results, r => r.Status == TestStatus.Fail);
        Assert.Contains(typical.FollowUps, f => f.IsOpen);
        Assert.DoesNotContain(pass.Session.Results, r => r.Status == TestStatus.Fail);
        Assert.Equal(TestSession.Draft, empty.Session.Status);
        Assert.All(empty.Session.Results, r => Assert.Null(r.ResultValue));
        Assert.Empty(empty.FollowUps);
        Assert.True((longText.Session.Notes ?? "").Length > (pass.Session.Notes ?? "").Length + 200);
    }

    [Fact]
    public void The_same_arguments_give_the_same_readings()
    {
        var a = SampleReportContext.Build(Modalities.MammoRoom, SampleScenario.Typical);
        var b = SampleReportContext.Build(Modalities.MammoRoom, SampleScenario.Typical);
        Assert.Equal(a.Session.Results.Select(r => r.ResultValue), b.Session.Results.Select(r => r.ResultValue));
    }

    [Fact]
    public void An_unknown_scope_draws_CT()
    {
        Assert.Equal(Modalities.CT, SampleReportContext.ModalityOf("Any"));
        Assert.Equal(Modalities.CT, SampleReportContext.ModalityOf(null));
        Assert.Equal(Modalities.MRI, SampleReportContext.ModalityOf(Modalities.MRI));
    }

    [Fact]
    public void For_layout_prepares_the_chart_history_and_input_pages_of_the_blocks()
    {
        var chart = new ReportBlock { Type = "chart", Id = "c1" };
        chart.Props["kind"] = "passRate";
        var layout = new ReportLayout { Body = { chart, new ReportBlock { Type = "readings", Id = "r1" } } };
        var context = SampleReportContext.ForLayout(SampleReportContext.Build(Modalities.CT, SampleScenario.Typical), layout);
        Assert.NotEmpty(context.History["c1"]);
        Assert.True(context.Bitmaps.ContainsKey("chart:c1"));
        Assert.Same(layout, context.Layout);
    }

    [Fact]
    public void The_data_key_changes_only_with_the_blocks_it_prepares_for()
    {
        var layout = new ReportLayout { Body = { new ReportBlock { Type = "text", Id = "t1" } } };
        var key = SampleReportContext.DataKey(layout);
        layout.Body[0].Props["text"] = "Changed";
        Assert.Equal(key, SampleReportContext.DataKey(layout));
        layout.Body.Add(new ReportBlock { Type = "chart", Id = "c1" });
        Assert.NotEqual(key, SampleReportContext.DataKey(layout));
    }

    [Fact]
    public void A_block_picture_is_drawn_by_the_real_renderer_at_the_block_width()
    {
        var heading = new ReportBlock { Type = "heading", Id = "h1" };
        heading.Props["text"] = "Results for {unit.model}";
        var layout = new ReportLayout { Body = { heading } };
        var context = SampleReportContext.Build(Modalities.CT, SampleScenario.Typical) with { Layout = layout };
        var width = BlockPictures.RegionWidth(layout.Page, cover: false);

        var picture = BlockPictures.Draw(heading, context, ReportRenderer.PictureRegion.Body, width, null, 144);

        Assert.Equal(width, picture.WidthPoints, 1);
        Assert.InRange(picture.HeightPoints, 8, 80);
        Assert.InRange(BlockPictures.PngWidth(picture.Png), (int)(width * 2) - 2, (int)(width * 2) + 2);
    }

    [Fact]
    public void A_fixed_height_picture_keeps_its_height()
    {
        var layout = new ReportLayout();
        var block = new ReportBlock { Type = "text", Id = "t1" };
        block.Props["text"] = "x";
        var context = SampleReportContext.Build(Modalities.CT, SampleScenario.AllPass) with { Layout = layout };
        var picture = BlockPictures.Draw(block, context, ReportRenderer.PictureRegion.Body, 200, 90, 72);
        Assert.Equal(90, picture.HeightPoints);
        Assert.Equal(90, BlockPictures.PngHeight(picture.Png));
    }

    [Fact]
    public void Cell_widths_share_the_row_less_the_gaps_by_the_relative_widths()
    {
        var columns = new ReportBlock { Type = "columns", Id = "c", Children = new() { new(), new() } };
        columns.Props["widths"] = new System.Text.Json.Nodes.JsonArray(1, 3);
        var widths = BlockPictures.CellWidths(columns, 412);
        Assert.Equal(100, widths[0], 3);
        Assert.Equal(300, widths[1], 3);
    }
}
