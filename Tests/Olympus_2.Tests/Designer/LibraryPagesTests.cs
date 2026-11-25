using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Designer;

/// <summary>The Test Library tab with input pages: Save To Library carries pages, Add To Suite makes page ids unique, a flush keeps pages (E§4.3).</summary>
public sealed class LibraryPagesTests : AdminDatabaseTests
{
    private static SuiteTest PageTest(string id = "pgt") => new()
    {
        Id = id,
        Name = "Page test",
        Section = "Uniformity",
        Formula = "1",
        Decimals = 1
    };

    private SuiteDraftViewModel NewDraft()
    {
        var draft = SuiteManager.CreateDraft(SuiteManager.GetSuiteByModality("CT")!.Id, null);
        return new SuiteDraftViewModel(draft.Id, SuiteDefinition.FromJson(draft.Definition));
    }

    [AvaloniaFact]
    public void Save_to_library_carries_the_owned_pages_and_a_copy_of_nothing_unread()
    {
        var vm = new LibraryViewModel();
        var test = PageTest();
        var definition = new SuiteDefinition();
        definition.Pages.Add(new SuitePage { Id = "pg1", Name = "Mine", Test = "pgt" });
        definition.Pages.Add(new SuitePage { Id = "other", Name = "Other test's", Test = "zzz" });

        var entry = vm.SaveToLibrary(test, null, definition);

        Assert.NotNull(entry);
        var stored = TestLibrary.Get(entry.Id)!;
        Assert.Equal(new[] { "pg1" }, stored.Pages.Select(p => p.Id));
        Assert.NotSame(definition.Pages[0], stored.Pages[0]);
    }

    [AvaloniaFact]
    public void Add_to_suite_with_a_page_id_clash_makes_unique_ids_and_names_the_pages()
    {
        var vm = new LibraryViewModel();
        var definition = new SuiteDefinition();
        definition.Pages.Add(new SuitePage { Id = "pg1", Name = "Mine", Test = "pgt" });
        var entry = vm.SaveToLibrary(PageTest(), null, definition)!;
        var draft = NewDraft();
        draft.Definition.Pages.Add(new SuitePage { Id = "pg1", Name = "Existing", Test = "other" });

        var added = vm.AddToSuite(entry, draft);

        Assert.NotNull(added);
        var copied = draft.Definition.Pages.Single(p => p.Test == added.Id);
        Assert.Equal("pg1_2", copied.Id);
        Assert.Equal(2, draft.Definition.Pages.Count);
        Assert.Contains("pg1_2", vm.Notice);
        Assert.Equal("pg1", TestLibrary.Get(entry.Id)!.Pages[0].Id);
    }

    [AvaloniaFact]
    public void Edit_and_flush_keeps_the_stored_pages()
    {
        var timer = new FakeTimer();
        var vm = new LibraryViewModel(timer);
        var definition = new SuiteDefinition();
        definition.Pages.Add(new SuitePage { Id = "pg1", Name = "Mine", Test = "pgt" });
        var entry = vm.SaveToLibrary(PageTest(), null, definition)!;

        vm.Editor!.Formula = "2";
        Assert.True(vm.HasUnsavedChanges);
        timer.Fire();

        Assert.False(vm.HasUnsavedChanges);
        var stored = TestLibrary.Get(entry.Id)!;
        Assert.Equal("2", stored.Test.Formula);
        Assert.Equal(new[] { "pg1" }, stored.Pages.Select(p => p.Id));
    }
}
