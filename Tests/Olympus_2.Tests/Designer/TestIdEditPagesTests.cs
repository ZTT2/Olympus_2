using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Linq;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
namespace Olympus_2.Tests.Designer;

/// <summary>
/// The id box of an unpublished test (A23-03): the test's own input pages, and its pages in override layers, follow every
/// keystroke; another test's page never does, and an id another test already uses (or used) is refused with a message.
/// </summary>
public class TestIdEditPagesTests
{
    private static SuiteDefinition Definition() => new()
    {
        Tests = { new() { Id = "kvp", Name = "kVp", PreviousIds = new() { "kvpOld" } }, new() { Id = "kvpTube", Name = "kVp tube" } },
        Pages = { new() { Id = "kvpPage", Name = "kVp", Test = "kvp" }, new() { Id = "tubePage", Name = "Tube", Test = "kvpTube" } },
        Overrides =
        {
            new()
            {
                Make = "Acme",
                Ops =
                {
                    new() { Op = OverrideOp.AddPage, Page = new() { Id = "acmeKvp", Test = "kvp" } },
                    new() { Op = OverrideOp.AddPage, Page = new() { Id = "acmeTube", Test = "kvpTube" } }
                }
            }
        }
    };

    private static SuitePage Page(SuiteDefinition d, string id) =>
        d.Pages.Concat(d.Overrides.SelectMany(l => l.Ops).Select(o => o.Page!)).Single(p => p.Id == id);

    private static void Type(TestEditorViewModel vm, params string[] keystrokes)
    {
        foreach (var k in keystrokes) vm.Id = k;
    }

    [AvaloniaFact]
    public void Editing_kvpTube_down_to_kv_moves_its_own_page_and_leaves_the_page_of_kvp_alone()
    {
        var d = Definition();
        using var vm = new TestEditorViewModel(d.Tests[1], () => { }, context: new() { Definition = d });

        Type(vm, "kvpTub", "kvpTu", "kvpT", "kvp", "kv");

        Assert.Equal("kv", d.Tests[1].Id);
        Assert.Equal("kv", Page(d, "tubePage").Test);
        Assert.Equal("kvp", Page(d, "kvpPage").Test);
        Assert.Equal("tubePage", vm.OwnedPage?.Page.Id);
    }

    [AvaloniaFact]
    public void Override_layer_pages_follow_the_id_and_the_other_tests_layer_page_does_not()
    {
        var d = Definition();
        using var vm = new TestEditorViewModel(d.Tests[1], () => { }, context: new() { Definition = d });

        Type(vm, "kvpTub", "kvpTu", "kvpT", "kvp", "kv", "kvTube");

        Assert.Equal("kvTube", Page(d, "acmeTube").Test);
        Assert.Equal("kvp", Page(d, "acmeKvp").Test);
    }

    [AvaloniaFact]
    public void An_id_another_test_uses_is_refused_with_a_message_and_changes_nothing()
    {
        var d = Definition();
        var changes = 0;
        using var vm = new TestEditorViewModel(d.Tests[1], () => changes++, context: new() { Definition = d });

        vm.Id = "kvp";

        Assert.Equal("kvpTube", d.Tests[1].Id);
        Assert.Equal("kvpTube", Page(d, "tubePage").Test);
        Assert.Equal(0, changes);
        Assert.Equal("kvp", vm.Id);
        Assert.Equal("The id 'kvp' is already used by another test.", vm.IdError);

        vm.Id = "kvpOld";
        Assert.Equal("kvpTube", d.Tests[1].Id);
        Assert.Equal("The id 'kvpOld' is a previous id of 'kvp'.", vm.IdError);

        vm.Id = "kvpo";
        Assert.Equal("kvpo", d.Tests[1].Id);
        Assert.Equal("kvpo", Page(d, "tubePage").Test);
        Assert.Equal(string.Empty, vm.IdError);
    }

    [AvaloniaFact]
    public void Undo_of_an_id_edit_gives_the_page_back_to_the_old_id()
    {
        using var db = TestDatabase.Create();
        var draft = new SuiteDraftViewModel(0, Definition()) { CountResults = _ => (0, 0) };
        draft.SelectedTest = draft.Definition.Tests[1];

        Type(draft.Editor!, "kvpTub", "kvpTu", "kvpT", "kvp", "kv");
        Assert.Equal("kv", Page(draft.Definition, "tubePage").Test);

        draft.UndoCommand.Execute(null);

        Assert.NotNull(draft.Definition.Find("kvpTube"));
        Assert.Equal("kvpTube", Page(draft.Definition, "tubePage").Test);
        Assert.Equal("kvpTube", Page(draft.Definition, "acmeTube").Test);
        Assert.Equal("kvp", Page(draft.Definition, "kvpPage").Test);
    }

    [AvaloniaFact]
    public void A_page_added_while_the_id_is_being_edited_follows_the_later_keystrokes()
    {
        var d = Definition();
        d.Pages.RemoveAll(p => p.Test == "kvpTube");
        using var vm = new TestEditorViewModel(d.Tests[1], () => { }, context: new() { Definition = d });

        vm.Id = "kvpTub";
        vm.AddInputPageCommand.Execute(null);
        vm.Id = "kvpTu";

        Assert.Equal("kvpTu", Assert.Single(d.Pages, p => p.Id != "kvpPage").Test);
        Assert.NotNull(vm.OwnedPage);
    }

    [AvaloniaFact]
    public void The_identity_panel_shows_why_a_typed_id_was_refused_and_keeps_the_typed_text()
    {
        var d = Definition();
        using var vm = new TestEditorViewModel(d.Tests[1], () => { }, context: new() { Definition = d });
        var panel = new TestIdentityPanel { DataContext = vm };
        var window = new Window { Width = 1400, Height = 1200, Content = panel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var idBox = panel.GetVisualDescendants().OfType<TextBox>().First();
        var error = panel.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Name == "IdErrorText");
        Assert.False(error.IsEffectivelyVisible);

        idBox.Text = "kvp";
        Dispatcher.UIThread.RunJobs();

        Assert.True(error.IsEffectivelyVisible);
        Assert.Equal("The id 'kvp' is already used by another test.", error.Text);
        Assert.Equal("kvp", idBox.Text);
        Assert.Equal("kvpTube", d.Tests[1].Id);

        idBox.Text = "kv";
        Dispatcher.UIThread.RunJobs();

        Assert.False(error.IsEffectivelyVisible);
        Assert.Equal("kv", d.Tests[1].Id);
        Assert.Equal("kv", Page(d, "tubePage").Test);
        window.Close();
    }
}
