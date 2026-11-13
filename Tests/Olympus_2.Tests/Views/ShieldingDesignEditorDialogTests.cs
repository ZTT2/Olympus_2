using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The shielding design editor as a dialog (step 4.7b): the shared dialog anatomy (header, footer, Ctrl+S and Esc;
///     Enter never saves, as in the testing dialog), the floorplan toolbar in three labelled groups, Delete in the
///     properties panel, and every command the editor bound before the redesign still bound.
/// </summary>
public class ShieldingDesignEditorDialogTests
{
    private static ShieldingDesignEditorViewModel NewEditor(DialogManager dialogs,
        ShieldingEditorMode mode = ShieldingEditorMode.Create)
    {
        TestEnvironment.UseInvariantNumbers();
        return new ShieldingDesignEditorViewModel(mode, new Sites { Name = "S" },
            new Units { id = 1, Modality = Modalities.XRayRoom }, null, dialogs);
    }

    private static (Window Window, ShieldingDesignEditorView View) Show(ShieldingDesignEditorViewModel vm)
    {
        var view = new ShieldingDesignEditorView { DataContext = vm };
        // A plain window, not MainWindow (flyouts cannot open inside it headlessly).
        var window = new Window { Width = 1800, Height = 1400, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static void Press(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static TextBox DesignNameBox(Control view) =>
        view.GetVisualDescendants().OfType<TextBox>().First(b => b.IsEffectivelyVisible && !b.IsReadOnly);

    [AvaloniaFact]
    public void The_editor_has_the_dialog_header_footer_and_keys_and_one_primary_button()
    {
        var vm = NewEditor(new DialogManager());
        var (window, view) = Show(vm);
        try
        {
            var header = Assert.Single(view.GetVisualDescendants().OfType<DialogHeader>());
            var footer = Assert.Single(view.GetVisualDescendants().OfType<DialogFooter>());
            Assert.Equal(vm.Title, header.Title);
            Assert.True(header.ShowRequiredLegend);
            Assert.DoesNotContain("required", header.Lead ?? "", StringComparison.OrdinalIgnoreCase); // the legend says it once

            // Close, Cancel and Esc run the same command, so a check in Cancel is never skipped.
            Assert.Same(vm.CancelCommand, header.CloseCommand);
            Assert.Same(vm.CancelCommand, footer.CancelCommand);
            Assert.Same(vm.CancelCommand, DialogKeys.GetCancelCommand(view));
            Assert.Same(vm.SaveCommand, DialogKeys.GetSaveCommand(view));
            Assert.Equal("Cancel", footer.CancelText);

            // Enter must never save while the user types or draws: no footer PrimaryCommand, no default button.
            Assert.Null(footer.PrimaryCommand);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.IsDefault);

            // Cancel (Outline, in the footer) left of the one visible Primary button: Save.
            var cancel = footer.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_CancelButton");
            var primaries = view.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("Primary")).ToList();
            var save = Assert.Single(primaries);
            Assert.Same(vm.SaveCommand, save.Command);
            Assert.True(cancel.TranslatePoint(default, window)!.Value.X < save.TranslatePoint(default, window)!.Value.X);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void In_View_mode_the_footer_says_Close_and_Edit_is_the_one_primary_button()
    {
        var vm = NewEditor(new DialogManager(), ShieldingEditorMode.View);
        var (window, view) = Show(vm);
        try
        {
            var footer = Assert.Single(view.GetVisualDescendants().OfType<DialogFooter>());
            Assert.Equal("Close", footer.CancelText);
            Assert.False(Assert.Single(view.GetVisualDescendants().OfType<DialogHeader>()).ShowRequiredLegend);
            var primary = Assert.Single(view.GetVisualDescendants().OfType<Button>(),
                b => b.IsEffectivelyVisible && b.Classes.Contains("Primary"));
            Assert.Same(vm.SwitchToEditCommand, primary.Command);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Plain_Enter_never_saves_and_Ctrl_S_does()
    {
        var vm = NewEditor(new DialogManager());
        var (window, view) = Show(vm);
        try
        {
            // The design has no name, so a save attempt shows the validation message.
            DesignNameBox(view).Focus();
            Dispatcher.UIThread.RunJobs();
            Press(window, PhysicalKey.Enter);
            Assert.Null(vm.ValidationMessage);

            vm.SelectedTabIndex = 1; // the floorplan: Enter on the canvas does not save either
            Dispatcher.UIThread.RunJobs();
            view.GetVisualDescendants().OfType<FloorplanCanvas>().Single().Focus();
            Dispatcher.UIThread.RunJobs();
            Press(window, PhysicalKey.Enter);
            Assert.Null(vm.ValidationMessage);

            Press(window, PhysicalKey.S, RawInputModifiers.Control);
            Assert.False(string.IsNullOrWhiteSpace(vm.ValidationMessage));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Enter_in_the_real_distance_box_applies_the_scale_and_does_not_save()
    {
        var vm = NewEditor(new DialogManager());
        var (window, view) = Show(vm);
        try
        {
            vm.SelectedTabIndex = 1;
            vm.SetToolCommand.Execute("SetScale");
            vm.DrawingImport.MeasuredScaleLength = 2;
            vm.DrawingImport.ScaleRealDistanceText = "4 m";
            Dispatcher.UIThread.RunJobs();
            var box = view.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "ScaleDistanceBox");
            box.Focus();
            Dispatcher.UIThread.RunJobs();

            Press(window, PhysicalKey.Enter);
            Assert.Null(vm.DrawingImport.MeasuredScaleLength); // applied
            Assert.Equal(FloorplanTool.Select, vm.Tool);
            Assert.Null(vm.ValidationMessage);                 // and not saved
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Esc_leaves_a_floorplan_tool_first_then_runs_Cancel()
    {
        var dialogs = new DialogManager();
        dialogs.Register<ShieldingDesignEditorView, ShieldingDesignEditorViewModel>();
        var vm = NewEditor(dialogs);
        var (window, host) = DialogProbe.Show(dialogs);
        var cancelled = 0;
        try
        {
            dialogs.CreateDialog(vm).WithCancelCallback(() => cancelled++).Show();
            Dispatcher.UIThread.RunJobs();
            var view = window.GetVisualDescendants().OfType<ShieldingDesignEditorView>().Single();
            Assert.Same(vm.CancelCommand, DialogKeys.GetCancelCommand(view));

            vm.SetToolCommand.Execute("Wall");
            DesignNameBox(view).Focus();
            Dispatcher.UIThread.RunJobs();
            Press(window, PhysicalKey.Escape);
            Assert.Equal(FloorplanTool.Select, vm.Tool); // the first Esc only leaves the tool
            Assert.Equal(0, cancelled);
            Assert.True(DialogProbe.IsOpen(host));

            Press(window, PhysicalKey.Escape);              // with Select active, Esc is Cancel
            Assert.Equal(1, cancelled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_floorplan_toolbar_has_three_labelled_groups_and_Delete_is_in_the_properties_panel()
    {
        var vm = NewEditor(new DialogManager());
        var (window, view) = Show(vm);
        try
        {
            vm.SelectedTabIndex = 1;
            Dispatcher.UIThread.RunJobs();
            var toolbar = view.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "FloorplanToolbar");
            var labels = toolbar.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("SectionLabel"))
                .Select(t => t.Text ?? "").ToList();
            Assert.Equal(new[] { "DRAW", "INSERT", "VIEW" }, labels);

            // Delete is not in the toolbar (it sat next to Export PNG); it is in the properties panel of the selection.
            var toolbarButtons = toolbar.GetVisualDescendants().OfType<Button>().ToList();
            Assert.DoesNotContain(toolbarButtons, b => ReferenceEquals(b.Command, vm.DeleteSelectedItemCommand));
            Assert.Contains(toolbarButtons, b => ReferenceEquals(b.Command, vm.ExportFloorplanPngCommand));

            var item = new FloorplanItem { Kind = FloorplanSymbols.Desk, X = 1, Y = 2, Width = 1.5, Height = 0.75 };
            vm.Floorplan.Items.Add(item);
            vm.SelectedFloorplanItem = item;
            Dispatcher.UIThread.RunJobs();
            var panel = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FloorplanProperties");
            var delete = Assert.Single(panel.GetVisualDescendants().OfType<Button>(),
                b => ReferenceEquals(b.Command, vm.DeleteSelectedItemCommand));
            Assert.True(delete.IsEffectivelyVisible);
            Assert.True(delete.IsEffectivelyEnabled);
            Assert.Equal("Delete the selected item (Del)", ToolTip.GetTip(delete));

            delete.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(item, vm.Floorplan.Items);
            Assert.False(delete.IsEffectivelyVisible); // nothing selected: nothing to delete
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Delete_in_the_properties_panel_keeps_its_enabled_rule_in_View_mode()
    {
        var vm = NewEditor(new DialogManager(), ShieldingEditorMode.View);
        var item = new FloorplanItem { Kind = FloorplanSymbols.Desk, X = 1, Y = 2, Width = 1.5, Height = 0.75 };
        vm.Floorplan.Items.Add(item);
        var (window, view) = Show(vm);
        try
        {
            vm.SelectedTabIndex = 1;
            vm.SelectedFloorplanItem = item;
            Dispatcher.UIThread.RunJobs();
            var delete = view.GetVisualDescendants().OfType<Button>()
                .Single(b => ReferenceEquals(b.Command, vm.DeleteSelectedItemCommand));
            Assert.False(delete.IsEffectivelyEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    // ------------------------------------------------------------------ source checks

    /// <summary>
    ///     Every command the editor bound before the redesign (grep <c>Command="{Binding</c> of the original view), with
    ///     the parameter where one command does several things. Each must still be bound somewhere in the view.
    /// </summary>
    public static TheoryData<string, string?> CommandsBoundBefore() => new()
    {
        { "ImportFloorplanImageCommand", null }, { "DrawingImport.ImportFloorplanPdfCommand", null },
        { "RemoveFloorplanImageCommand", null }, { "OpenFloorplanTabCommand", null }, { "AddBarrierCommand", null },
        { "RemoveBarrierCommand", null }, { "ReloadConstantsCommand", null },
        { "SetToolCommand", "Select" }, { "SetToolCommand", "Wall" }, { "SetToolCommand", "Door" },
        { "SetToolCommand", "Window" }, { "SetToolCommand", "Zone" }, { "SetToolCommand", "Source" },
        { "SetToolCommand", "Pan" }, { "SetToolCommand", "SetScale" },
        { "InsertSymbolCommand", "{Binding Kind}" }, { "InsertSymbolCommand", "Text" },
        { "InsertImageCommand", null }, { "ExportFloorplanPngCommand", null }, { "DeleteSelectedItemCommand", null },
        { "SetGridSizeCommand", "0.01" }, { "SetGridSizeCommand", "0.05" }, { "SetGridSizeCommand", "0.1" },
        { "SetGridSizeCommand", "0.25" }, { "SetGridSizeCommand", "0.5" }, { "SetGridSizeCommand", "1" },
        { "DrawingImport.ApplyScaleCommand", null }, { "DrawingImport.CancelScaleCommand", null },
        { "DrawingImport.PreviousPdfPageCommand", null }, { "DrawingImport.NextPdfPageCommand", null },
        { "AlignWallLabelCommand", null }, { "LevelWallLabelCommand", null }, { "ResetWallLabelCommand", null },
        { "UnlinkSourceCommand", null }, { "UseAsSourceLocationCommand", null },
        { "RotateSelectedCommand", "-90" }, { "RotateSelectedCommand", "90" }, { "MirrorSelectedCommand", null },
        { "DuplicateSelectedCommand", null }, { "ArrangeSelectedCommand", "Front" }, { "ArrangeSelectedCommand", "Back" },
        { "GenerateReportCommand", null }, { "CancelCommand", null }, { "SwitchToEditCommand", null }, { "SaveCommand", null },
    };

    [Theory]
    [MemberData(nameof(CommandsBoundBefore))]
    public void Every_command_bound_before_the_redesign_is_still_bound(string command, string? parameter)
    {
        var source = Source();
        // Command="…", CancelCommand="…", CloseCommand="…" and the DialogKeys commands all count.
        var binding = @"Command=""\{Binding [^""]*?\b" + Regex.Escape(command) + @"\}""";
        Assert.Matches(binding, source);
        if (parameter is not null)
            Assert.Matches(binding + @"\s+CommandParameter=""" + Regex.Escape(parameter) + @"""", source);
    }

    [Fact]
    public void Fit_is_only_in_the_zoom_overlay_and_the_view_uses_no_literal_sizes()
    {
        var source = Source();
        // Fit was in the toolbar and in the zoom overlay, both running OnZoomToFit: the overlay keeps it.
        Assert.Single(Regex.Matches(source, @"Click=""OnZoomToFit"""));

        // Sizes and spacing come from tokens: no literal number other than 0 (proportional star widths are fine).
        var literal = new Regex(
            @"\b(Width|Height|MinWidth|MaxWidth|MinHeight|MaxHeight|Margin|Padding|Size|Spacing|ColumnSpacing|RowSpacing|ItemSpacing|LineSpacing|FontSize|CornerRadius)=""(?!0"")[0-9.,\s-]+""");
        Assert.Empty(literal.Matches(source).Select(m => m.Value));
        Assert.DoesNotMatch(@"(Column|Row)Definitions=""[^""]*[0-9]", source);
    }

    /// <summary>The view's .axaml source, found from the test output folder up to the repo root.</summary>
    private static string Source()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Olympus_2.sln"))) dir = dir.Parent;
        Assert.True(dir is not null, "Olympus_2.sln was not found above the test output folder");
        return File.ReadAllText(Path.Combine(dir!.FullName, "Views", "ShieldingDesignEditorView.axaml"));
    }
}
