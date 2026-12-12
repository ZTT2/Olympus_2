using Olympus_2.Models.Comparison;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Suites;

/// <summary>SUI.15 release differences: the comparison table per modality and the test-level changes.</summary>
public class ReleaseComparisonTests
{
    private static SuiteDefinition Def(string max) => new()
    {
        Tests = { new SuiteTest { Id = "kvp", Name = "kVp", Inputs = { new SuiteInput { Id = "x", Label = "X" } }, Formula = "{x}", Limits = new SuiteLimits { Max = max } } }
    };

    [Fact]
    public void Compares_suite_template_and_make_template_per_modality_and_lists_test_changes()
    {
        var a = new List<ReleaseItem>
        {
            new() { Modality = "CT", SuiteVersionId = 1 },
            new() { Modality = "MR", SuiteVersionId = 5, TemplateVersionID = 9 }
        };
        var b = new List<ReleaseItem>
        {
            new() { Modality = "CT", SuiteVersionId = 2, MakeTemplates = { new ReleaseMakeTemplate("GE", 7) } },
            new() { Modality = "MR", SuiteVersionId = 5, TemplateVersionID = 10 },
            new() { Modality = "DR", SuiteVersionId = 8 }
        };
        var defs = new Dictionary<int, SuiteDefinition> { [1] = Def("5"), [2] = Def("3"), [5] = Def("1"), [8] = Def("1") };

        var result = ReleaseComparison.Build("Spring", a, "Summer", b, id => $"v{id}", t => t is null ? "Standard" : $"T{t}", id => defs.GetValueOrDefault(id));

        var rows = CompareTable.Build(result.Items, result.Fields, differentOnly: true);
        Assert.Contains(rows, r => r.Field.Key == "suite:CT" && r.Cells[0].Text == "v1" && r.Cells[1].Text == "v2");
        Assert.Contains(rows, r => r.Field.Key == "make:CT:GE" && r.Cells[1].Text == "T7");
        Assert.Contains(rows, r => r.Field.Key == "template:MR");
        Assert.DoesNotContain(rows, r => r.Field.Key == "suite:MR");

        Assert.Equal(["CT", "DR", "MR"], result.Changes.Select(c => c.Modality));
        var ct = result.Changes.Single(c => c.Modality == "CT");
        Assert.Equal("CT: v1 → v2", ct.Heading);
        Assert.Contains(ct.Bullets, x => x.Contains("kVp", StringComparison.Ordinal));
        Assert.Contains(ReleaseComparison.ReportLayoutLine, ct.Bullets);
        Assert.Equal("DR: only in Summer", result.Changes.Single(c => c.Modality == "DR").Heading);
        Assert.Equal([ReleaseComparison.ReportLayoutLine], result.Changes.Single(c => c.Modality == "MR").Bullets);
    }
}
