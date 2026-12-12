using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Suites;

/// <summary>SUI.08 Find And Replace across suite drafts.</summary>
public class SuiteFindReplaceTests
{
    private static SuiteDefinition Definition() => new()
    {
        Constants = { new SuiteConstant { Id = "kv_tol", Label = "kVp tolerance", Unit = "%" } },
        Tests =
        {
            new SuiteTest
            {
                Id = "kvp", Name = "kVp accuracy", Formula = "abs({kv}-{nominal})/{nominal}*100", ResultUnit = "%",
                Inputs = { new SuiteInput { Id = "kv", Label = "Measured kVp", Unit = "kV" } },
                Limits = new SuiteLimits { Max = "{kv_tol}" },
                Walkthrough = new() { Steps = { new() { Text = "Set 80 kVp" } } }
            }
        }
    };

    [Fact]
    public void Find_lists_each_field_with_the_text_and_honours_case_and_whole_words()
    {
        var d = Definition();
        var hits = SuiteFindReplace.Find(d, new SuiteFindQuery("kvp"));
        Assert.Contains(hits, h => h.Where.EndsWith("· Name", StringComparison.Ordinal));
        Assert.Contains(hits, h => h.Where.Contains("Input 'kv' label", StringComparison.Ordinal));
        Assert.Contains(hits, h => h.Where.EndsWith("Step 1", StringComparison.Ordinal));
        Assert.Contains(hits, h => h.Where.StartsWith("Constant", StringComparison.Ordinal));

        Assert.DoesNotContain(SuiteFindReplace.Find(d, new SuiteFindQuery("kvp", MatchCase: true)), h => h.Where.EndsWith("· Name", StringComparison.Ordinal));
        Assert.Empty(SuiteFindReplace.Find(d, new SuiteFindQuery("kv_to", WholeWord: true)));
        Assert.Empty(SuiteFindReplace.Find(d, new SuiteFindQuery("")));
    }

    [Fact]
    public void Replace_changes_only_the_chosen_fields()
    {
        var d = Definition();
        var query = new SuiteFindQuery("kv_tol", WholeWord: true);
        var hits = SuiteFindReplace.Find(d, query);
        var limit = hits.Single(h => h.Where.Contains("maximum", StringComparison.Ordinal));

        Assert.Equal(1, SuiteFindReplace.Replace([limit], query, "kvp_tol"));
        Assert.Equal("{kvp_tol}", d.Tests[0].Limits!.Max);
        Assert.Equal("kv_tol", d.Constants[0].Id);
    }

    [Fact]
    public void The_dialog_changes_the_open_draft_in_memory_and_saves_the_others()
    {
        var open = new FindReplaceDraft("CT", 1, Definition(), true);
        var other = new FindReplaceDraft("DR", 2, Definition(), false);
        var openChanged = 0;
        var saved = new List<int>();
        var vm = new FindReplaceViewModel(null, [open, other], _ => openChanged++, d => { saved.Add(d.VersionId); return null; })
        {
            FindText = "Measured", ReplaceText = "Read"
        };

        Assert.Equal(2, vm.Rows.Count);
        vm.ReplaceSelected();

        Assert.Equal(1, openChanged);
        Assert.Equal([2], saved);
        Assert.Equal("Read kVp", open.Definition.Tests[0].Inputs[0].Label);
        Assert.Empty(vm.Rows);
        Assert.StartsWith("Replaced 2 matches in 2 drafts", vm.Message, StringComparison.Ordinal);
    }
}
