using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Designer;

/// <summary>A22-26: the equipment and general-notes boxes keep what is typed (spaces, new lines) while the definition gets the normalised lines.</summary>
public sealed class SuiteNotesBoxTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly Window _window;
    private readonly TestSuitesViewModel _page;
    private readonly SuiteDraftPane _pane;

    public SuiteNotesBoxTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var ct = SuiteManager.GetSuites().First(s => s.Modality == "CT");
        if (SuiteManager.GetDraft(ct.Id) is { } old) SuiteManager.DeleteDraft(old.Id);
        SuiteManager.CreateDraft(ct.Id, SuiteManager.GetLatestPublished(ct.Id)?.Id);
        _page = new TestSuitesViewModel();
        _window = new Window { Width = 1456, Height = 819, Content = _page };
        _window.DataTemplates.Add(new ViewLocator());
        _window.Show();
        _page.List.SelectedSuite = _page.List.Suites.First(s => s.Id == ct.Id);
        _page.List.SelectedVersion = _page.List.Versions.First(v => v.State == SuiteStates.Draft);
        Dispatcher.UIThread.RunJobs();
        _page.OpenSuiteCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        _page.ShowScreenCommand.ExecuteAsync(SuiteScreen.Outline).GetAwaiter().GetResult();
        _page.Draft!.SelectedTest = null;
        Dispatcher.UIThread.RunJobs();
        _pane = _window.GetVisualDescendants().OfType<SuiteDraftPane>().First();
    }

    public void Dispose()
    {
        _window.Close();
        GlobalConfig.currentUser = null;
        SuiteDraftViewModel.TimerFactory = null;
        _db.Dispose();
    }

    private TextBox Equipment => _pane.FindControl<TextBox>("EquipmentBox")!;

    private void Type(TextBox box, string text)
    {
        box.Focus();
        _window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    private void Enter()
    {
        _window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Typing_a_trailing_space_and_Enter_keeps_them_in_the_equipment_box()
    {
        var box = Equipment;
        box.Text = string.Empty;
        Type(box, "Pump ");
        Assert.Equal("Pump ", box.Text);

        Enter();
        Type(box, "Gauge");

        Assert.Equal("Pump " + Environment.NewLine + "Gauge", box.Text);
        Assert.Equal(new[] { "Pump", "Gauge" }, _page.Draft!.Definition.Equipment);
    }

    [AvaloniaFact]
    public void Undo_puts_the_normalised_text_back_in_the_box()
    {
        var draft = _page.Draft!;
        var box = Equipment;
        var before = draft.EquipmentText;
        Type(box, "Pump ");
        Assert.NotEqual(before, draft.Definition.Equipment.Count == 0 ? string.Empty : string.Join(Environment.NewLine, draft.Definition.Equipment));

        draft.UndoCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before, box.Text ?? string.Empty);
        Assert.Equal(before, draft.EquipmentText);
    }

    [AvaloniaFact]
    public void Discard_puts_the_saved_text_back_in_the_box()
    {
        var draft = _page.Draft!;
        draft.MarkEditBaseline();
        var before = draft.EquipmentText;
        Type(Equipment, "Pump ");

        Assert.True(draft.DiscardToBaseline());
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before, draft.EquipmentText);
        Assert.Equal(before, Equipment.Text ?? string.Empty);
    }
}
