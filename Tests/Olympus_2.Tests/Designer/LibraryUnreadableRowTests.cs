using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views.Designer;

namespace Olympus_2.Tests.Designer;

/// <summary>
/// A08-17: one test library row whose stored test can't be read no longer breaks the Test Library tab. The list gives the
/// readable entries and a placeholder for the unreadable row, which the tab shows greyed with "can't be read" and lets the
/// user only delete.
/// </summary>
public sealed class LibraryUnreadableRowTests : AdminDatabaseTests
{
    private static SuiteTest Test(string id) => new() { Id = id, Name = id, Section = "General", Formula = "{x.average}" };

    private static (int Good, int Bad) SaveGoodAndBad()
    {
        var good = TestLibrary.Save("Alpha uniformity", "CT", Test("uni"));
        var bad = TestLibrary.Save("Bravo noise", null, Test("noise"));
        using (var c = Db.Open()) Db.Execute(c, "UPDATE TestLibrary SET Definition = '[1,2' WHERE ID = $id", ("$id", bad));
        return (good, bad);
    }

    [Fact]
    public void List_gives_the_readable_entries_and_a_placeholder_for_the_unreadable_row()
    {
        var (good, bad) = SaveGoodAndBad();

        var all = TestLibrary.List();

        Assert.Equal(new[] { good, bad }, all.Select(e => e.Id));
        Assert.Equal(new[] { "Alpha uniformity", "Bravo noise" }, all.Select(e => e.Name));
        Assert.Equal("uni", all[0].Test.Id);
        Assert.Equal("{x.average}", all[0].Test.Formula);
        Assert.Equal(new[] { good, bad }, TestLibrary.List("CT").Select(e => e.Id));   // the unreadable row has no modality, so it fits CT

        Assert.False(all[0].IsUnreadable);
        Assert.Null(all[0].UnreadableMessage);
        Assert.True(all[1].IsUnreadable);
        Assert.Equal(TestLibrary.UnreadableMessage, all[1].UnreadableMessage);
        Assert.Equal(string.Empty, all[1].Test.Id);
        Assert.Empty(all[1].Pages);
        Assert.ThrowsAny<Exception>(() => TestLibrary.Get(bad));   // Get (copy into a suite) stays strict
    }

    [AvaloniaFact]
    public void The_tab_lists_both_rows_instead_of_failing()
    {
        SaveGoodAndBad();

        var vm = new LibraryViewModel();

        Assert.Equal(new[] { "Alpha uniformity", "Bravo noise" }, vm.Entries.Select(e => e.Name));
        Assert.False(vm.IsLibraryEmpty);
        Assert.Equal(string.Empty, vm.Notice);
    }

    [AvaloniaFact]
    public void An_unreadable_entry_can_only_be_deleted()
    {
        var (good, bad) = SaveGoodAndBad();
        var draft = SuiteManager.CreateDraft(SuiteManager.GetSuiteByModality("CT")!.Id, null);
        var draftVm = new SuiteDraftViewModel(draft.Id, SuiteDefinition.FromJson(draft.Definition));
        var vm = new LibraryViewModel { CurrentDraft = () => draftVm };

        vm.Selected = vm.Entries.Single(e => e.Id == good);
        Assert.True(vm.CanEditSelected);
        Assert.True(vm.CanAddToSuite);
        Assert.NotNull(vm.Editor);

        vm.Selected = vm.Entries.Single(e => e.Id == bad);
        Assert.True(vm.IsSelectedUnreadable);
        Assert.False(vm.CanEditSelected);
        Assert.Null(vm.Editor);
        Assert.False(vm.CanAddToSuite);
        Assert.False(vm.AddToSuiteCommand.CanExecute(null));
        Assert.False(vm.RenameSelectedCommand.CanExecute(null));
        Assert.True(vm.DeleteSelectedCommand.CanExecute(null));
        var tests = draftVm.Definition.Tests.Count;
        Assert.Null(vm.AddToSuite(vm.Selected!, draftVm));
        Assert.Equal(tests, draftVm.Definition.Tests.Count);
        Assert.Contains("can't be read", vm.Notice);

        vm.DeleteSelectedCommand.Execute(null);
        vm.ConfirmCommand.Execute(null);

        Assert.Equal(new[] { good }, vm.Entries.Select(e => e.Id));
        Assert.Equal(new[] { good }, TestLibrary.List().Select(e => e.Id));
    }

    [AvaloniaFact]
    public void The_pane_shows_the_unreadable_row_greyed_with_cant_be_read_and_no_Edit_Test()
    {
        var (_, bad) = SaveGoodAndBad();
        var vm = new LibraryViewModel();
        var pane = new LibraryPane { DataContext = vm };
        var window = TestWindows.Show(pane, 1456, 819);

        var texts = pane.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Alpha uniformity", texts);
        Assert.Contains("Bravo noise", texts);
        Assert.Contains("Can't be read", texts);

        vm.Selected = vm.Entries.Single(e => e.Id == bad);
        Dispatcher.UIThread.RunJobs();

        Assert.True(pane.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "UnreadableNote").IsEffectivelyVisible);
        var buttons = pane.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
        Assert.False(buttons.Single(b => b.Content as string == "Edit Test").IsEffectivelyEnabled);
        Assert.False(buttons.Single(b => b.Content as string == "Rename").IsEffectivelyEnabled);
        Assert.False(buttons.Single(b => b.Content as string == "Add To Suite…").IsEffectivelyEnabled);
        Assert.True(buttons.Single(b => b.Content as string == "Delete").IsEffectivelyEnabled);
        window.Close();
    }
}
