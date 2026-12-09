using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Test Equipment's instrument editor in the side sheet (FND-03's proof page).</summary>
public class TestEquipmentSheetTests
{
    private static void AsAdmin(Action<TestEquipmentViewModel> test)
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            InstrumentManager.Save(new TestInstrument { Name = "Farmer chamber", Category = "Ion chamber" });
            test(new TestEquipmentViewModel());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Add_opens_the_editor_in_the_sheet_and_saving_closes_it_and_selects_the_new_instrument()
    {
        AsAdmin(page =>
        {
            page.AddCommand.Execute(null);
            var editor = Assert.IsType<InstrumentEditorViewModel>(page.Sheet.Editor);
            Assert.True(page.Sheet.IsOpen);
            Assert.True(editor.IsNew);
            Assert.False(editor.IsDirty);

            editor.Name = "RaySafe X2";
            Assert.True(editor.IsDirty);
            editor.SaveCommand.Execute(null);

            Assert.False(page.Sheet.IsOpen);
            Assert.Contains(page.Items, i => i.Name == "RaySafe X2");
            Assert.Equal("RaySafe X2", page.Selected?.Name);
        });
    }

    [AvaloniaFact]
    public void A_failed_check_keeps_the_sheet_open_with_the_message()
    {
        AsAdmin(page =>
        {
            page.AddCommand.Execute(null);
            page.Sheet.Editor!.SaveCommand.Execute(null);
            Assert.True(page.Sheet.IsOpen);
            Assert.Equal("Required: Name", page.Sheet.Editor.ValidationMessage);
        });
    }

    [AvaloniaFact]
    public void Cancel_closes_without_saving_and_unsaved_changes_are_not_dropped_by_another_Add()
    {
        AsAdmin(page =>
        {
            page.Selected = page.Items.Single();
            page.EditCommand.Execute(null);
            var editor = page.Sheet.Editor!;
            Assert.Same(page.Items.Single(), editor.Existing);
            editor.Name = "Renamed";

            page.AddCommand.Execute(null);   // refused: the open editor has changes
            Assert.Same(editor, page.Sheet.Editor);

            editor.CancelCommand.Execute(null);
            Assert.False(page.Sheet.IsOpen);
            Assert.Equal("Farmer chamber", InstrumentManager.GetInstruments(false).Single().Name);
        });
    }

    [AvaloniaFact]
    public void The_check_source_dialog_starts_without_unsaved_changes()
    {
        var editor = InstrumentEditorViewModel.ForCheckSource(new DialogManager(), null);
        Assert.False(editor.IsDirty);
        Assert.Null(editor.Sheet);
    }

    [AvaloniaFact]
    public void The_sheet_takes_the_detail_panes_place_while_it_is_open()
    {
        AsAdmin(page =>
        {
            var window = new Window { Width = 1800, Height = 1000, Content = new TestEquipmentView { DataContext = page } };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                var sheet = window.GetVisualDescendants().OfType<SideSheet>().First();   // the instrument sheet; Record Calibration and the kit have their own (TEQ)
                Assert.False(sheet.IsVisible);

                page.AddCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();

                Assert.True(sheet.IsVisible);
                Assert.Equal("Add Test Equipment", sheet.Title);
                Assert.True(sheet.HasMenu);
                Assert.Contains(sheet.GetVisualDescendants().OfType<InstrumentEditorFields>(), v => v.DataContext == page.Sheet.Editor);
                Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(),
                    t => t.Text == "Select an instrument to see its calibration" && t.IsEffectivelyVisible);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
