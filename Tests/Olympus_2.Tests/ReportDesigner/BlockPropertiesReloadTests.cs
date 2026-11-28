using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Reporting;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ReportDesigner;

/// <summary>
/// A21-01 (WP-22c): the properties pane reloads its form once per applied edit (not once per draft notification), and typing in a pane
/// field keeps the text and the caret. Uses the real <see cref="TemplateDraftViewModel"/> as the host, so the notifications are the real ones.
/// </summary>
public sealed class BlockPropertiesReloadTests : AdminDatabaseTests
{
    private static TemplateDraftViewModel OpenDraft()
    {
        TemplateDraftViewModel.TimerFactory = () => new FakeTimer();
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = "Hello" } });
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b2", Props = new JsonObject { ["text"] = "World" } });
        var template = ReportTemplateManager.CreateTemplate("Reload " + Guid.NewGuid().ToString("N")[..6], "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        var vm = new TemplateDraftViewModel(draft.Id);
        vm.SelectedBlockId = "b1";
        return vm;
    }

    public override void Dispose()
    {
        TemplateDraftViewModel.TimerFactory = null;
        base.Dispose();
    }

    private static PropertyFieldViewModel TextField(BlockPropertiesViewModel pane) => pane.Fields.Single(f => f.Name == "text");

    [Fact]
    public void One_property_edit_reloads_the_pane_exactly_once()
    {
        var draft = OpenDraft();
        using var pane = new BlockPropertiesViewModel(draft);
        var before = pane.ReloadCount;

        TextField(pane).Text = "Changed";

        Assert.Equal(before + 1, pane.ReloadCount);
        Assert.Equal("Changed", draft.Layout.Body[0].Str("text"));
        Assert.Equal("Changed", TextField(pane).Text);
    }

    [Fact]
    public void An_edit_of_the_condition_and_of_the_Internal_tick_reload_once_each()
    {
        var draft = OpenDraft();
        using var pane = new BlockPropertiesViewModel(draft);

        var before = pane.ReloadCount;
        pane.Internal = true;
        Assert.Equal(before + 1, pane.ReloadCount);

        before = pane.ReloadCount;
        pane.When = "{session.overall} = \"Fail\"";
        Assert.Equal(before + 1, pane.ReloadCount);
        Assert.Equal("{session.overall} = \"Fail\"", draft.Layout.Body[0].When);
    }

    [Fact]
    public void A_refused_edit_still_puts_the_stored_value_back()
    {
        var draft = OpenDraft();
        using var pane = new BlockPropertiesViewModel(draft);
        var size = pane.Fields.Single(f => f.Name == "size");

        size.Number = 99;

        Assert.True(pane.HasMessage);
        Assert.Equal(size.Number, draft.Layout.Body[0].Num("size"));
    }

    [Fact]
    public void Undo_Redo_and_a_selection_change_still_reload_the_form()
    {
        var draft = OpenDraft();
        using var pane = new BlockPropertiesViewModel(draft);
        TextField(pane).Text = "Changed";

        var before = pane.ReloadCount;
        draft.UndoCommand.Execute(null);
        Assert.True(pane.ReloadCount > before);
        Assert.Equal("Hello", TextField(pane).Text);

        before = pane.ReloadCount;
        draft.RedoCommand.Execute(null);
        Assert.True(pane.ReloadCount > before);
        Assert.Equal("Changed", TextField(pane).Text);

        before = pane.ReloadCount;
        draft.SelectedBlockId = "b2";
        Assert.True(pane.ReloadCount > before);
        Assert.Equal("World", TextField(pane).Text);
    }

    [AvaloniaFact]
    public void Typing_into_a_pane_field_keeps_the_text_and_the_caret()
    {
        var draft = OpenDraft();
        using var vm = new BlockPropertiesViewModel(draft);
        var pane = new BlockPropertiesPane { DataContext = vm };
        var window = TestWindows.Show(pane, 520, 1800);
        try
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var box = pane.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && t.Text == "Hello");
            box.Focus();
            box.CaretIndex = box.Text!.Length;
            var before = vm.ReloadCount;

            foreach (var ch in " dear")
            {
                window.KeyTextInput(ch.ToString());
                Dispatcher.UIThread.RunJobs();
            }

            Assert.Equal("Hello dear", box.Text);
            Assert.Equal("Hello dear".Length, box.CaretIndex);
            Assert.Equal(before, vm.ReloadCount);   // nothing is committed (or reloaded) while the user types

            // Leaving the field commits once; the box keeps its text and caret.
            pane.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "WhenBox").Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Hello dear", draft.Layout.Body[0].Str("text"));
            Assert.Equal(before + 1, vm.ReloadCount);
            Assert.Equal("Hello dear", box.Text);
            Assert.Equal("Hello dear".Length, box.CaretIndex);
        }
        finally
        {
            window.Close();
        }
    }
}
