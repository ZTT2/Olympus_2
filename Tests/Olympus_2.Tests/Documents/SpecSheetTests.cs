using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Documents;
using Olympus_2.Services;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Documents;

/// <summary>Fill from Document (RES.06), find in a document (RES.09) and Compare Models (RES.02).</summary>
public class SpecSheetTests
{
    private static readonly ReferenceField[] Fields =
    [
        new("maxKvp", "Max tube potential", "Generator", ReferenceFieldKind.Number, Unit: "kV"),
        new("focalSpotSmall", "Small focal spot (nominal)", "X-ray tube", ReferenceFieldKind.Number, Unit: "mm"),
        new("detectorType", "Detector type", "Detector", ReferenceFieldKind.Choice, Choices: ["DR flat panel", "CR", "Screen-film"]),
        new("notes", "Generator model", "Generator")
    ];

    [Fact]
    public void The_rules_read_label_value_lines_with_their_page()
    {
        var pages = new[]
        {
            "Ysio Max\nGenerator model: Polydoros F80\n",
            "Technical data\nTube voltage 40 – 150 kV\nSmall focal spot 0,6 mm\nDetector type: wireless DR flat panel, 43 x 43 cm"
        };
        var proposals = SpecSheetExtractor.Extract(pages, Fields);
        Assert.Equal(("40 - 150", 2), proposals.Single(p => p.Key == "maxKvp") is var k ? (k.Value, k.Page!.Value) : default);
        Assert.Equal("0.6", proposals.Single(p => p.Key == "focalSpotSmall").Value);
        Assert.Equal("DR flat panel", proposals.Single(p => p.Key == "detectorType").Value);
        Assert.Equal(("Polydoros F80", 1), proposals.Single(p => p.Key == "notes") is var n ? (n.Value, n.Page!.Value) : default);

        var skipped = SpecSheetExtractor.Extract(pages, Fields, new Dictionary<string, string?> { ["maxKvp"] = "150" });
        Assert.DoesNotContain(skipped, p => p.Key == "maxKvp");
    }

    [Fact]
    public void The_Claude_request_holds_only_the_fields_and_the_sheet_text_and_the_answer_is_read()
    {
        var body = JsonNode.Parse(ClaudeSpecReader.RequestBody(ClaudeSpecReader.DefaultModel, ["Tube voltage 150 kV"], Fields))!;
        Assert.Equal("claude-opus-5-5", body["model"]!.GetValue<string>());
        var prompt = body["messages"]![0]!["content"]!.GetValue<string>();
        Assert.Contains("maxKvp", prompt);
        Assert.Contains("Tube voltage 150 kV", prompt);

        const string answer = """
            {"content":[{"type":"text","text":"[{\"key\":\"maxKvp\",\"value\":\"150\",\"page\":1,\"evidence\":\"Tube voltage 150 kV\"},{\"key\":\"unknown\",\"value\":\"x\"}]"}]}
            """;
        var proposal = Assert.Single(ClaudeSpecReader.ParseAnswer(answer, Fields));
        Assert.Equal(("maxKvp", "150", 1, SpecProposal.ClaudeReader), (proposal.Key, proposal.Value, proposal.Page!.Value, proposal.Reader));
    }

    [Fact]
    public void The_key_lives_in_the_device_secret_store_and_a_blank_key_keeps_it()
    {
        var store = new InMemorySecrets();
        var previous = ClaudeSpecReader.Store;
        ClaudeSpecReader.Store = () => ("install-1", store);
        try
        {
            Assert.False(ClaudeSpecReader.HasKey);
            ClaudeSpecReader.Save("sk-test", null);
            Assert.True(ClaudeSpecReader.HasKey);
            Assert.Equal(ClaudeSpecReader.DefaultModel, ClaudeSpecReader.Model);
            ClaudeSpecReader.Save("", "claude-other");
            Assert.True(ClaudeSpecReader.HasKey);
            Assert.Equal("claude-other", ClaudeSpecReader.Model);
            ClaudeSpecReader.RemoveKey();
            Assert.False(ClaudeSpecReader.HasKey);
        }
        finally { ClaudeSpecReader.Store = previous; }
    }

    [Fact]
    public void Find_lists_each_place_with_its_page_across_line_breaks()
    {
        var hits = DocumentFind.Find(["Slice thickness is measured", "The slice\nthickness test and slice thickness again"], "slice thickness");
        Assert.Equal(new[] { 1, 2, 2 }, hits.Select(h => h.Page));
        Assert.Empty(DocumentFind.Find(["text"], "  "));
    }

    [Fact]
    public void Compare_Models_starts_with_the_product_line_and_lists_fields_with_a_value()
    {
        ReferenceModel Model(string make, string model, string? kvp) =>
            new() { Modality = ModalityGroup.XRay, Make = make, Model = model, Values = { ["maxKvp"] = kvp } };
        var a = Model("Siemens", "Ysio Max", "150");
        var b = Model("Siemens", "Ysio X.pree", "150");
        var c = Model("GE", "Definium 656", null);
        Assert.Equal(new[] { a, b }, CompareModelsViewModel.StartingSet(a, [a, b, c]));

        var (items, fields) = CompareModelsViewModel.Build([a, c]);
        Assert.Equal(2, items.Count);
        Assert.Contains(fields, f => f.Key == "maxKvp");
    }
}
