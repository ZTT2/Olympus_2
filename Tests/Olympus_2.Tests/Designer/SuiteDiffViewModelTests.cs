using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.Designer;

/// <summary>The suite diff view model: rows grouped under Added, Removed, Changed and Moved, each a plain sentence.</summary>
public class SuiteDiffViewModelTests
{
    private static SuiteTest T(string id, string name) => new()
    {
        Id = id,
        Name = name,
        Formula = "1",
        Inputs = { new SuiteInput { Id = "kv80", Label = "At 80", Nominal = 80 } }
    };

    private static SuiteDefinition D(params SuiteTest[] tests)
    {
        var d = new SuiteDefinition();
        d.Tests.AddRange(tests);
        return d;
    }

    [Fact]
    public void Added_removed_and_moved_tests_are_grouped_in_plain_sentences()
    {
        var left = D(T("a", "Alpha"), T("b", "Beta"), T("c", "Gamma"));
        var right = D(T("c", "Gamma"), T("a", "Alpha"), T("d", "Delta"));
        var vm = new SuiteDiffViewModel("Version 1", left, "Draft", right);

        var added = vm.Groups.Single(g => g.Heading == "Added");
        Assert.Contains(added.Rows, r => r.Text.StartsWith("Test 'Delta' added"));
        var removed = vm.Groups.Single(g => g.Heading == "Removed");
        Assert.Contains(removed.Rows, r => r.Text.StartsWith("Test 'Beta' removed"));
        var moved = vm.Groups.Single(g => g.Heading == "Moved");
        Assert.All(moved.Rows, r => Assert.Contains("moved from position", r.Text));
    }

    [Fact]
    public void An_empty_diff_has_no_groups()
    {
        var vm = new SuiteDiffViewModel("A", D(T("a", "Alpha")), "B", D(T("a", "Alpha")));
        Assert.Empty(vm.Groups);
        Assert.True(vm.IsEmpty);
    }
}
