using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>RES-03: the Resources editors open in a side sheet at the right of the page, not a dialog.</summary>
public class ResourceSheetTests
{
    [AvaloniaFact]
    public void Add_opens_the_model_editor_in_the_wide_sheet_and_an_edit_marks_it_unsaved()
    {
        using var db = TestDatabase.Create();
        var page = new ResourceViewModel();
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        page.SelectedTab = xray;

        xray.CreateCommand.Execute(null);

        var editor = Assert.IsType<ReferenceModelEditorViewModel>(page.ModelSheet.Editor);
        Assert.True(editor.InSheet);
        Assert.False(editor.IsDirty);
        Assert.False(page.SheetIsDirty);

        editor.Make = "Siemens";
        Assert.True(editor.IsDirty);
        Assert.False(page.TryLeave(() => { }));   // leaving asks first

        // Another sheet waits until this one is saved or cancelled
        xray.SelectedView = ResourceViewModel.ResourcesView;
        xray.CreateCommand.Execute(null);
        Assert.Null(page.DocumentSheet.Editor);
        Assert.Same(editor, page.ModelSheet.Editor);

        editor.CancelCommand.Execute(null);
        Assert.False(page.ModelSheet.IsOpen);
        Assert.True(page.TryLeave(() => { }));
    }

    [AvaloniaFact]
    public void Add_document_opens_the_document_sheet_and_cancel_closes_it()
    {
        using var db = TestDatabase.Create();
        var page = new ResourceViewModel();
        var general = page.Tabs.Single(t => t.IsGeneral);
        page.SelectedTab = general;

        general.CreateCommand.Execute(null);

        var editor = Assert.IsType<ResourceEditorViewModel>(page.DocumentSheet.Editor);
        Assert.True(editor.InSheet);
        editor.CancelCommand.Execute(null);
        Assert.False(page.DocumentSheet.IsOpen);
    }

    [AvaloniaFact]
    public void In_the_sheet_the_editor_card_drops_its_dialog_header_and_footer()
    {
        var inSheet = new ResourceEditorViewModel(new DialogManager(), ModalityGroup.CT, null) { Closer = _ => { } };
        var view = new ResourceEditorView { DataContext = inSheet };
        var frame = view.FindControl<Card>("Frame")!;
        Assert.Null(frame.Header);
        Assert.Null(frame.Footer);

        var dialog = new ResourceEditorView { DataContext = new ResourceEditorViewModel(new DialogManager(), ModalityGroup.CT, null) };
        Assert.NotNull(dialog.FindControl<Card>("Frame")!.Header);
    }
}
