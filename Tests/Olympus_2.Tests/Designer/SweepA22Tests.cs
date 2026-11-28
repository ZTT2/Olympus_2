using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using DialogManager = ShadUI.DialogManager;

namespace Olympus_2.Tests.Designer;

/// <summary>WP-50 slice A22 (ViewModels/Designer): the P3 findings that were reproduced by a test.</summary>
public sealed class SweepA22Tests : AdminDatabaseTests
{
    private static SuiteTest LibraryTest() => new()
    {
        Id = "sweepcc",
        Name = "Sweep coefficient",
        Section = "Uniformity",
        Formula = "{x.cov} times 100",
        Decimals = 1,
        Inputs = { new SuiteInput { Id = "x", Label = "Reading", Readings = "n" } },
        Limits = new SuiteLimits { Max = "2" }
    };

    /// <summary>A22-02: leaving the Test Library tab stops the open entry's editor (its timers and picture reads).</summary>
    [AvaloniaFact]
    public void Disposing_the_library_disposes_the_open_editor()
    {
        var vm = new LibraryViewModel();
        Assert.NotNull(vm.SaveToLibrary(LibraryTest(), null));
        var editor = vm.Editor;
        Assert.NotNull(editor);
        Assert.False(editor.IsDisposed);

        vm.Dispose();

        Assert.True(editor.IsDisposed);
    }

    /// <summary>A22-21: closing the scope lets go of the layer editor.</summary>
    [Fact]
    public void Disposing_the_scope_disposes_the_layer_editor()
    {
        var d = new SuiteDefinition();
        d.Tests.Add(new SuiteTest { Id = "a", Name = "Alpha", Formula = "1" });
        var vm = new ScopeViewModel(d, () => { }) { NewMake = "Siemens" };
        vm.AddLayerCommand.Execute(null);
        vm.SelectedTest = vm.Tests[0];
        var editor = vm.Editor;
        Assert.NotNull(editor);
        Assert.False(editor.IsDisposed);

        vm.Dispose();

        Assert.True(editor.IsDisposed);
        Assert.Null(vm.Editor);
    }

    /// <summary>A22-22: a model layer needs a model; "All models" would silently make a make layer.</summary>
    [Fact]
    public void Add_layer_for_a_model_needs_a_model()
    {
        var d = new SuiteDefinition();
        var vm = new ScopeViewModel(d, () => { }) { NewMake = "GE" };
        vm.AppliesTo = ScopeViewModel.AppliesToModel;
        Assert.False(vm.AddLayerCommand.CanExecute(null));

        vm.NewModel = "Optima";
        Assert.True(vm.AddLayerCommand.CanExecute(null));
        vm.AddLayerCommand.Execute(null);

        Assert.Equal("Optima", Assert.Single(d.Overrides).Model);
    }

    // ----- A22-12 through the real call sites: the draft's published versions reach the page editors -----

    private static SuitePage ChoicePageNamed(string id, string? owner) => new()
    {
        Id = id,
        Name = id,
        Test = owner,
        Tables =
        {
            new PageTable
            {
                Id = "t",
                Label = "Table",
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "A", "B" } },
                Columns =
                {
                    new PageColumn { Id = "x", Label = "X", Kind = PageColumn.Reading },
                    new PageColumn { Id = "filter", Label = "Filter", Kind = PageColumn.Choice, Items = new List<string> { "None", "Al" } }
                }
            }
        }
    };

    private static SuiteTest PublishableTest(string id, string formula)
    {
        var test = new SuiteTest { Id = id, Name = id, Formula = formula, Limits = new SuiteLimits { Max = "5" } };
        test.Walkthrough.Steps.Add(new Olympus_2.Models.Testing.WalkthroughStep { Text = "Do it" });
        return test;
    }

    /// <summary>Publishes a version that has a shared page "sharedPg" and a page "ownedPg" owned by a test; returns the suite id.</summary>
    private int PublishWithPages()
    {
        var suite = SuiteManager.GetSuiteByModality("CT")!;
        var draft = SuiteManager.CreateDraft(suite.Id, SuiteManager.GetLatestPublished(suite.Id)!.Id);
        var definition = SuiteDefinition.FromJson(draft.Definition);
        definition.Tests.Add(PublishableTest("ownerT", "mean({data.ownedPg.t.x})"));
        definition.Tests.Add(PublishableTest("readerT", "mean({data.sharedPg.t.x})"));
        definition.Tests.Add(PublishableTest("reader2T", "max({data.sharedPg.t.x})"));
        definition.Pages.Add(ChoicePageNamed("sharedPg", null));
        definition.Pages.Add(ChoicePageNamed("ownedPg", "ownerT"));
        SuiteManager.SaveDraft(draft.Id, definition);
        // The first try names the warnings the publish dialog would ask to acknowledge; the second acknowledges them.
        var first = SuiteManager.Publish(draft.Id, "Pages", new List<string>());
        var codes = first.Problems.Where(p => p.Severity == ProblemSeverity.Warning).Select(p => p.Code).Distinct().ToList();
        var result = first.Published ? first : SuiteManager.Publish(draft.Id, "Pages", codes);
        Assert.True(result.Published, string.Join("; ", result.Problems.Select(p => p.Message)));
        return suite.Id;
    }

    private static TestSuitesViewModel OpenDraftOf(int suiteId, int versionId)
    {
        var page = new TestSuitesViewModel();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suiteId);
        page.List.SelectedVersion = page.List.Versions.First(v => v.Version.Id == versionId);
        Assert.NotNull(page.Draft);
        return page;
    }

    private static int NewDraftOf(int suiteId, Action<SuiteDefinition>? change = null)
    {
        var draft = SuiteManager.CreateDraft(suiteId, SuiteManager.GetLatestPublished(suiteId)!.Id);
        if (change is not null)
        {
            var definition = SuiteDefinition.FromJson(draft.Definition);
            change(definition);
            SuiteManager.SaveDraft(draft.Id, definition);
        }
        return draft.Id;
    }

    /// <summary>A22-12: the Input Pages card's page editor knows the published versions (W512 and the id lock), and a page only in the draft has neither.</summary>
    [AvaloniaFact]
    public void The_input_pages_card_gives_its_page_editor_the_published_versions()
    {
        var suiteId = PublishWithPages();
        var versionId = NewDraftOf(suiteId, d => d.Pages.Add(ChoicePageNamed("draftPg", null)));
        var page = OpenDraftOf(suiteId, versionId);
        try
        {
            var card = page.InputPages!;
            card.SelectedPage = card.Pages.First(p => p.Page.Id == "sharedPg");
            card.OpenCommand.Execute(null);
            var editor = card.Editor!;
            Assert.True(editor.IsLocked(null, null));
            var column = editor.Tables[0].Columns[1];
            Assert.Empty(column.Problems);
            Assert.True(column.RemoveItem(1));
            Assert.Contains(column.Problems, p => p.StartsWith("W512"));

            card.SelectedPage = card.Pages.First(p => p.Page.Id == "draftPg");
            card.OpenCommand.Execute(null);
            var fresh = card.Editor!;
            Assert.False(fresh.IsLocked(null, null));
            Assert.True(fresh.Tables[0].Columns[1].RemoveItem(1));
            Assert.Empty(fresh.Tables[0].Columns[1].Problems);
        }
        finally { page.Dispose(); }
    }

    /// <summary>A22-12: the owned page's editor in the test editor knows the published versions too.</summary>
    [AvaloniaFact]
    public void The_test_editor_gives_the_owned_page_editor_the_published_versions()
    {
        var suiteId = PublishWithPages();
        var versionId = NewDraftOf(suiteId);
        var page = OpenDraftOf(suiteId, versionId);
        try
        {
            page.Draft!.SelectedTest = page.Draft.Definition.Tests.First(t => t.Id == "ownerT");
            var editor = page.Draft.Editor!.OwnedPage!;
            Assert.True(editor.IsLocked(null, null));
            var column = editor.Tables[0].Columns[1];
            Assert.True(column.RemoveItem(1));
            Assert.Contains(column.Problems, p => p.StartsWith("W512"));
        }
        finally { page.Dispose(); }
    }

    /// <summary>A22-12: a draft of a suite with no published pages, and a page added in a layer, have no lock and no W512.</summary>
    [AvaloniaFact]
    public void A_page_that_no_published_version_has_has_no_lock_and_no_W512()
    {
        var suiteId = SuiteManager.GetSuiteByModality("CT")!.Id;
        var versionId = NewDraftOf(suiteId, d =>
        {
            d.Tests.Add(PublishableTest("ownerT", "mean({data.ownedPg.t.x})"));
            d.Pages.Add(ChoicePageNamed("ownedPg", "ownerT"));
        });
        var page = OpenDraftOf(suiteId, versionId);
        try
        {
            page.Draft!.SelectedTest = page.Draft.Definition.Tests.First(t => t.Id == "ownerT");
            var editor = page.Draft.Editor!.OwnedPage!;
            Assert.False(editor.IsLocked(null, null));
            Assert.True(editor.Tables[0].Columns[1].RemoveItem(1));
            Assert.Empty(editor.Tables[0].Columns[1].Problems);
        }
        finally { page.Dispose(); }
    }

    /// <summary>A22-22: the Add layer form says why Add is off for a Model layer without a model.</summary>
    [Fact]
    public void The_scope_form_hints_that_a_model_must_be_picked()
    {
        var vm = new ScopeViewModel(new SuiteDefinition(), () => { }) { NewMake = "GE" };
        Assert.Equal(string.Empty, vm.ModelHint);
        vm.AppliesTo = ScopeViewModel.AppliesToModel;
        Assert.NotEqual(string.Empty, vm.ModelHint);
        vm.NewModel = "Optima";
        Assert.Equal(string.Empty, vm.ModelHint);
    }

    private static SuitePage ChoicePage() => new()
    {
        Id = "p",
        Name = "Page",
        Tables =
        {
            new PageTable
            {
                Id = "t",
                Label = "Table",
                Rows = new PageRows { Mode = PageRows.Fixed, Labels = new List<string> { "A", "B" } },
                Columns =
                {
                    new PageColumn { Id = "x", Label = "X", Kind = PageColumn.Reading },
                    new PageColumn { Id = "filter", Label = "Filter", Kind = PageColumn.Choice, Items = new List<string> { "None", "Al" } }
                }
            }
        }
    };

    /// <summary>A22-12: the column editor of a published page compares with the published column, not with itself.</summary>
    [Fact]
    public void A_published_choice_item_that_is_removed_gives_a_W512_line_in_the_page_editor()
    {
        var page = ChoicePage();
        var published = new SuiteDefinition { Pages = { ChoicePage() } };
        var form = new PageEditorViewModel(page, null, new PageEditorContext { Definition = new SuiteDefinition { Pages = { page } }, Published = new[] { published } });
        var column = form.Tables[0].Columns[1];
        Assert.Empty(column.Problems);

        Assert.True(column.RemoveItem(1));

        Assert.Contains(column.Problems, p => p.StartsWith("W512") && p.Contains("\"Al\""));
        Assert.Equal(new[] { "None", "Al" }, published.Pages[0].Tables[0].Columns[1].Items);
    }

    /// <summary>A22-13: showing the columns again does not write the id into a column that has no label.</summary>
    [Fact]
    public void Renaming_a_page_does_not_write_the_id_into_an_unlabelled_column()
    {
        var page = ChoicePage();
        page.Tables[0].Columns[0].Label = null;
        var edits = 0;
        var form = new PageEditorViewModel(page, () => edits++);
        Assert.Null(form.Rename(null, null, "Renamed"));

        Assert.Null(page.Tables[0].Columns[0].Label);
    }

    /// <summary>A22-07: Duplicate and Save To Library offer the same shared pages: only pages no test owns.</summary>
    [AvaloniaFact]
    public void Duplicate_does_not_copy_a_page_that_another_test_owns()
    {
        var d = new SuiteDefinition
        {
            Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "max({data.p.x})" }, new SuiteTest { Id = "b", Name = "B" } },
            Pages = { new SuitePage { Id = "p", Name = "Readings", Test = "b", Cells = { new PageCell { Id = "x" } } } }
        };
        var vm = new OutlineViewModel(d, () => { }) { SelectedTest = d.Tests[0] };

        var copy = vm.DuplicateSelected();

        Assert.NotNull(copy);
        Assert.Single(d.Pages);
        Assert.Equal(new[] { "p" }, PageGuard.SharedPages(new SuiteDefinition { Pages = { new SuitePage { Id = "p" } } }).Select(p => p.Id));
    }

    /// <summary>A22-05 (pinned, green before and after): a hand-typed test id is cleaned into a valid one by Create.</summary>
    [AvaloniaFact]
    public void Suggest_from_pattern_makes_a_valid_id_of_a_hand_typed_one()
    {
        var created = new List<SuiteTest>();
        var vm = new NewTestPatternViewModel(new DialogManager(), new[] { "General" }, Array.Empty<string>(), t => created.Add(t));
        vm.Name = "Check";
        vm.TestId = "My test";
        vm.InputId = "x";
        vm.CreateCommand.Execute(null);

        var id = Assert.Single(created).Id;
        Assert.Matches("^[a-z][A-Za-z0-9]*$", id);
    }
}
