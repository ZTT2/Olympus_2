using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>Follow-ups of the Test Suites redesign: the narrow test card, the editor following the focus, and the graph from the keyboard.</summary>
public sealed class DesignerPolishTests : AdminDatabaseTests
{
    private static async Task<(TestSuitesViewModel Page, Window Window)> ShowAsync()
    {
        var suite = SuiteManager.GetSuites().First(s => s.Modality == "CT");
        if (SuiteManager.GetDraft(suite.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
        var page = new TestSuitesViewModel();
        var window = new Window { Width = 1600, Height = 900, Content = page };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        page.List.SelectedSuite = page.List.Suites.First(s => s.Id == suite.Id);
        await page.OpenSuiteCommand.ExecuteAsync(null);
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        return (page, window);
    }

    [AvaloniaFact]
    public async Task The_test_card_stacks_in_the_narrow_Preview_pane()
    {
        var (page, window) = await ShowAsync();
        page.IsPreviewPaneOpen = true;
        for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();

        var preview = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PreviewPane");
        var card = preview.GetVisualDescendants().OfType<TestEntryCard>().First();
        Assert.True(card.IsStacked);
        page.Dispose();
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_editor_scrolls_to_a_focused_field_below_the_visible_part()
    {
        var (page, window) = await ShowAsync();
        var editor = window.GetVisualDescendants().OfType<TestEditorScroll>().Single();
        var scroll = editor.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.Name == "EditorScroll");
        Assert.Equal(0, scroll.Offset.Y);
        var calculation = editor.GetVisualDescendants().OfType<TestCalculationPanel>().Single();
        var box = calculation.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);

        box.Focus();
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();

        Assert.True(scroll.Offset.Y > 0, $"offset {scroll.Offset.Y}");
        page.Dispose();
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_arrow_keys_walk_the_graph()
    {
        var (page, window) = await ShowAsync();
        page.IsGraphView = true;
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<FormulaGraphCanvas>().Single();
        canvas.Focus();
        var before = page.GraphSelectedId;

        canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down });
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.IsFocused);
        Assert.NotEqual(before, page.GraphSelectedId);
        page.Dispose();
        window.Close();
    }
}
