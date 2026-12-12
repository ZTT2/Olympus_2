using System.Text.Json.Nodes;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Reporting;

/// <summary>The block palette's presets: each inserts through <see cref="BlockPresets.Insert"/> into a layout the template validator accepts, and a refusal leaves the layout as it was.</summary>
public sealed class BlockPresetsTests
{
    public static IEnumerable<object[]> Keys() => BlockPresets.All.Select(p => new object[] { p.Key });

    private static BlockTarget TargetFor(string key) =>
        new(BlockPresets.PreferredRegion(key) ?? BlockTarget.Body, null, 0, 0);

    private static ReportBlock Only(ReportLayout layout, string region) =>
        (region == BlockTarget.Header ? layout.Header : region == BlockTarget.Footer ? layout.Footer : layout.Body).Single();

    [Fact]
    public void The_presets_are_about_ten_with_unique_keys_and_the_named_ones_are_there()
    {
        var presets = BlockPresets.All;

        Assert.InRange(presets.Count, 10, 18);
        Assert.Equal(presets.Count, presets.Select(p => p.Key).Distinct().Count());
        Assert.Equal(presets.Count, presets.Select(p => p.Label).Distinct().Count());
        foreach (var label in new[]
                 {
                     "Info panel — Site", "Info panel — Unit", "Info panel — Test session", "Info panel — Physicist", "Page header text",
                     "Page number footer text", "Failed tests only summary table", "Readings with work shown", "Two-column row", "Signature block"
                 })
            Assert.Contains(label, presets.Select(p => p.Label));
        Assert.All(presets, p => Assert.NotNull(BlockCatalogue.Find(p.Type)));
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Each_preset_inserts_with_its_properties_and_the_layout_validates_clean(string key)
    {
        var preset = BlockPresets.Find(key)!;
        var empty = new ReportLayout();
        var target = TargetFor(key);

        var edit = BlockPresets.Insert(empty, BlockPresets.PresetPrefix + key, target);

        Assert.True(edit.Ok, edit.Problem);
        Assert.NotNull(edit.BlockId);
        var block = Only(edit.Layout, target.Region);
        Assert.Equal(edit.BlockId, block.Id);
        Assert.Equal(preset.Type, block.Type);
        foreach (var (name, value) in preset.Props)
            Assert.True(JsonNode.DeepEquals(value, block.Props[name]), $"{key}: property {name} was not set to the preset's value.");

        var errors = TemplateValidator.Validate(edit.Layout, "Any", null).Where(p => p.Severity == ProblemSeverity.Error).ToList();
        Assert.True(errors.Count == 0, $"{key}: {string.Join("; ", errors.Select(e => e.Code + " " + e.Message))}");
        Assert.Empty(empty.Body);   // the layout that was passed in is not changed
    }

    [Fact]
    public void Every_token_in_a_preset_is_a_known_token()
    {
        foreach (var preset in BlockPresets.All)
        {
            var texts = new List<string>();
            // A data chart's series and reference lines are formulas over input pages (RPT.14 presets), not token text.
            foreach (var value in preset.Props.Where(p => !(preset.Type == "dataChart" && p.Key is "series" or "lines")).Select(p => p.Value))
            {
                switch (value)
                {
                    case JsonValue v when v.GetValueKind() == System.Text.Json.JsonValueKind.String:
                        texts.Add(v.GetValue<string>());
                        break;
                    case JsonArray array:
                        foreach (var item in array)
                        {
                            if (item is JsonObject row) texts.AddRange(row.Select(kv => kv.Value?.ToString() ?? ""));
                            else if (item is JsonValue s && s.GetValueKind() == System.Text.Json.JsonValueKind.String) texts.Add(s.GetValue<string>());
                        }

                        break;
                }
            }

            foreach (var text in texts)
                Assert.Empty(ReportTokenNames.UnknownTokens(text));
        }
    }

    [Fact]
    public void The_header_and_footer_presets_name_their_own_region_and_the_page_footer_numbers_the_pages()
    {
        Assert.Equal(BlockTarget.Header, BlockPresets.PreferredRegion("pageHeader"));
        Assert.Equal(BlockTarget.Footer, BlockPresets.PreferredRegion("pageFooter"));
        Assert.Null(BlockPresets.PreferredRegion("infoSite"));

        var footer = BlockPresets.Find("pageFooter")!;
        Assert.Equal("text", footer.Type);
        Assert.Equal("Page {page.number} of {page.count}", footer.Props["text"]!.GetValue<string>());
    }

    [Fact]
    public void An_unknown_preset_key_is_refused_and_the_layout_is_returned_unchanged()
    {
        var layout = new ReportLayout();

        var edit = BlockPresets.Insert(layout, "preset:nope", new BlockTarget(BlockTarget.Body, null, 0, 0));

        Assert.False(edit.Ok);
        Assert.NotNull(edit.Problem);
        Assert.Null(edit.BlockId);
        Assert.Same(layout, edit.Layout);
        Assert.Null(BlockPresets.Find("nope"));
    }

    [Fact]
    public void An_unknown_block_type_is_refused()
    {
        var layout = new ReportLayout();

        var edit = BlockPresets.Insert(layout, "hologram", new BlockTarget(BlockTarget.Body, null, 0, 0));

        Assert.False(edit.Ok);
        Assert.Same(layout, edit.Layout);
        Assert.Empty(layout.Body);
    }

    [Fact]
    public void A_plain_block_type_inserts_like_the_layout_editor_does()
    {
        var layout = new ReportLayout();
        var target = new BlockTarget(BlockTarget.Body, null, 0, 0);

        var viaPresets = BlockPresets.Insert(layout, "heading", target);
        var viaEditor = LayoutEditor.Insert(layout, "heading", target);

        Assert.True(viaPresets.Ok);
        Assert.Equal(viaEditor.BlockId, viaPresets.BlockId);
        Assert.Equal(LayoutJson.Canonical(viaEditor.Layout), LayoutJson.Canonical(viaPresets.Layout));
        Assert.Equal("heading", viaPresets.Layout.Body.Single().Type);
    }

    [Fact]
    public void A_refused_placement_gives_the_problem_and_the_original_layout_for_a_preset_and_a_type()
    {
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1" });
        var header = new BlockTarget(BlockTarget.Header, null, 0, 0);

        var preset = BlockPresets.Insert(layout, BlockPresets.PresetPrefix + "failedOnly", header);   // a summary table can't go in the header
        var plain = BlockPresets.Insert(layout, "pageBreak", header);                                  // nor can a page break

        foreach (var edit in new[] { preset, plain })
        {
            Assert.False(edit.Ok);
            Assert.False(string.IsNullOrWhiteSpace(edit.Problem));
            Assert.Same(layout, edit.Layout);
            Assert.Null(edit.BlockId);
        }

        Assert.Empty(layout.Header);
        Assert.Single(layout.Body);
    }

    [Fact]
    public void A_preset_can_go_into_a_column_and_each_insert_gets_its_own_id_and_its_own_properties()
    {
        var layout = new ReportLayout();
        var columns = LayoutEditor.Insert(layout, "columns", new BlockTarget(BlockTarget.Body, null, 0, 0));
        var inColumn = new BlockTarget(BlockTarget.Body, columns.BlockId, 1, 0);

        var first = BlockPresets.Insert(columns.Layout, BlockPresets.PresetPrefix + "infoSite", inColumn);
        var second = BlockPresets.Insert(first.Layout, BlockPresets.PresetPrefix + "infoSite", inColumn);

        Assert.True(first.Ok, first.Problem);
        Assert.True(second.Ok, second.Problem);
        Assert.NotEqual(first.BlockId, second.BlockId);
        var column = second.Layout.Body.Single().Children![1];
        Assert.Equal(2, column.Count);

        column[0].Props["title"] = "Changed";
        Assert.Equal("Site", column[1].Str("title"));
        Assert.Equal("Site", BlockPresets.Find("infoSite")!.Props["title"]!.GetValue<string>());
    }
}
