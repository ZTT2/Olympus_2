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
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The shielding design editor as a full page of the Shielding page (rework G4, sample shieldEditor): the page header
///     (Back To Designs, the design with its revision line and status chip, Export PDF, Cancel and one Primary), no dialog
///     header or footer, Ctrl+S and Esc (Enter never saves), the editor opening on the floor plan, the result card and
///     the Delete button named for the item, the unsaved-changes question, the floorplan toolbar in three labelled
///     groups, and every command the editor bound before the redesign still bound.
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
        var window = TestWindows.Show(view, 1800, 1400);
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

    private static string ButtonText(Button button) =>
        string.Join(" ", button.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).Where(t => !string.IsNullOrEmpty(t)));

    [AvaloniaFact]
    public void The_editor_is_a_page_with_the_sample_header_keys_and_one_primary_button()
    {
        var vm = NewEditor(new DialogManager());
        var (window, view) = Show(vm);
        try
        {
            // Not a dialog any more: no dialog header or footer, no card of a fixed width.
            Assert.Empty(view.GetVisualDescendants().OfType<DialogHeader>());
            Assert.Empty(view.GetVisualDescendants().OfType<DialogFooter>());
            Assert.Empty(view.GetVisualDescendants().OfType<Card>());

            // The shared editor frame (SHD-03, S11): Back with the path, then Export PDF, Filing Pack (SHD.15) and the one Primary (Create Design / Save).
            var frame = view.GetVisualDescendants().OfType<EditorFrame>().Single();
            var header = frame.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("PanelHeader"));
            var buttons = header.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            var back = buttons.First();
            Assert.Equal("PART_BackButton", back.Name);
            Assert.Equal("Shielding · S · " + Modalities.XRayRoom, ButtonText(back));
            Assert.Same(vm.CancelCommand, frame.BackCommand);   // Back runs Cancel, which asks about unsaved changes itself
            Assert.Equal(new[] { "Shielding · S · " + Modalities.XRayRoom, "Export PDF", "Filing Pack", "Create Design" }, buttons.Select(ButtonText));
            Assert.Same(vm.GenerateReportCommand, buttons[1].Command);
            var save = Assert.Single(view.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Classes.Contains("Primary"));
            Assert.Same(vm.SaveCommand, save.Command);
            Assert.Same(buttons[^1], save);

            // The title, the revision line (the save-state line) and the status pill.
            TextBlock Part(string name) => frame.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == name);
            Assert.Equal("New Shielding Design", Part("PART_Title").Text);
            vm.Name = "Room 5 CT suite";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Room 5 CT suite", Part("PART_Title").Text);
            Assert.StartsWith("Revision 1 · ", vm.HeaderLine);
            Assert.DoesNotContain("saved", vm.HeaderLine);   // never saved yet
            var chip = frame.GetVisualDescendants().OfType<StatusPill>().Single(p => p.Name == "PART_StatePill");
            Assert.Equal("Draft", chip.Text);

            // Ctrl+S saves and Esc runs Cancel (Back), the same command as the buttons, so the unsaved check is never skipped.
            Assert.Same(vm.CancelCommand, DialogKeys.GetCancelCommand(view));
            Assert.Same(vm.SaveCommand, DialogKeys.GetSaveCommand(view));
            // Enter must never save while the user types or draws: no default button.
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.IsDefault);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_editor_opens_on_the_floor_plan_and_the_long_form_is_the_second_tab()
    {
        var vm = NewEditor(new DialogManager());
        var (window, view) = Show(vm);
        try
        {
            Assert.Equal(ShieldingDesignEditorViewModel.FloorplanTab, vm.SelectedTabIndex);
            var tabs = view.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "EditorTabs");
            Assert.Equal(new[] { "Floorplan", "Details" }, tabs.Items.OfType<TabItem>().Select(t => t.Header as string));
            Assert.True(view.GetVisualDescendants().OfType<FloorplanCanvas>().Single().IsEffectivelyVisible);
            Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FloorplanToolbar").IsEffectivelyVisible);
            Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FloorplanProperties").IsEffectivelyVisible);

            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.DetailsTab;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(view.GetVisualDescendants().OfType<TextBox>(), b => b.IsEffectivelyVisible && !b.IsReadOnly);
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<FloorplanCanvas>(), c => c.IsEffectivelyVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void In_View_mode_Cancel_says_Close_and_Edit_is_the_one_primary_button()
    {
        var vm = NewEditor(new DialogManager(), ShieldingEditorMode.View);
        var (window, view) = Show(vm);
        try
        {
            // Back (the frame's, with the path) closes: in View mode there is nothing to cancel.
            Assert.Same(vm.CancelCommand, view.GetVisualDescendants().OfType<EditorFrame>().Single().BackCommand);
            var primary = Assert.Single(view.GetVisualDescendants().OfType<Button>(),
                b => b.IsEffectivelyVisible && b.Classes.Contains("Primary"));
            Assert.Same(vm.SwitchToEditCommand, primary.Command);

            primary.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Same(vm.SaveCommand, Assert.Single(view.GetVisualDescendants().OfType<Button>(),
                b => b.IsEffectivelyVisible && b.Classes.Contains("Primary")).Command);
            Assert.False(vm.HasUnsavedChanges);   // switching to Edit is not a change
        }
        finally
        {
            window.Close();
        }
    }

    // ------------------------------------------------------------------ unsaved changes

    [AvaloniaFact]
    public void Back_without_changes_leaves_at_once()
    {
        var vm = NewEditor(new DialogManager());
        bool? closed = null;
        vm.Closed = saved => closed = saved;

        vm.CancelCommand.Execute(null);

        Assert.False(vm.IsConfirmingClose);
        Assert.True(vm.IsClosed);
        Assert.False(closed);
    }

    [AvaloniaFact]
    public void Back_with_changes_asks_and_Cancel_stays_with_everything_entered()
    {
        var vm = NewEditor(new DialogManager());
        bool? closed = null;
        vm.Closed = saved => closed = saved;
        vm.Name = "Room 5";
        Assert.True(vm.HasUnsavedChanges);

        vm.CancelCommand.Execute(null);
        Assert.True(vm.IsConfirmingClose);
        Assert.False(vm.IsClosed);
        Assert.Null(closed);

        vm.KeepEditing();
        Assert.False(vm.IsConfirmingClose);
        Assert.False(vm.IsClosed);
        Assert.Equal("Room 5", vm.Name);
        Assert.Null(closed);
    }

    [AvaloniaFact]
    public void A_drawn_barrier_is_an_unsaved_change_and_Discard_leaves_without_saving()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var vm = ShieldingEditorTestHelper.NewEditor(site, unit);
        bool? closed = null;
        vm.Closed = saved => closed = saved;
        vm.Floorplan.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 3, Y2 = 0 });
        Assert.True(vm.HasUnsavedChanges);

        vm.CancelCommand.Execute(null);
        Assert.True(vm.IsConfirmingClose);
        vm.DiscardAndClose();

        Assert.True(vm.IsClosed);
        Assert.False(closed);
        Assert.Empty(ShieldingManager.GetDesignsForUnit(unit.id));
    }

    [AvaloniaFact]
    public void Save_in_the_question_saves_and_leaves_and_a_missing_name_keeps_the_editor_open()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var vm = ShieldingEditorTestHelper.NewEditor(site, unit);
        bool? closed = null;
        vm.Closed = saved => closed = saved;
        vm.Notes = "Some notes";

        vm.CancelCommand.Execute(null);
        Assert.Equal("Create Design", vm.CloseSaveText);
        vm.SaveAndClose();
        Assert.False(vm.IsClosed);                                   // no name: not saved, the message shows
        Assert.False(string.IsNullOrWhiteSpace(vm.ValidationMessage));
        Assert.Null(closed);

        vm.Name = "Room 5";
        vm.CancelCommand.Execute(null);
        vm.SaveAndClose();
        Assert.True(vm.IsClosed);
        Assert.True(closed);
        Assert.Equal("Room 5", Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).Name);
        Assert.False(vm.HasUnsavedChanges);
    }

    // ------------------------------------------------------------------ properties pane

    [AvaloniaFact]
    public void The_Delete_button_is_named_for_the_selected_item()
    {
        var vm = NewEditor(new DialogManager());
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 3, Y2 = 0 };
        var door = new FloorplanWall { X1 = 0, Y1 = 1, X2 = 1, Y2 = 1, Kind = WallKinds.Door };
        var window_ = new FloorplanWall { X1 = 0, Y1 = 2, X2 = 1, Y2 = 2, Kind = WallKinds.Window };
        var zone = new FloorplanZone { X = 0, Y = 0, Width = 2, Height = 2 };
        var desk = new FloorplanItem { Kind = FloorplanSymbols.Desk, X = 1, Y = 2, Width = 1.5, Height = 0.75 };
        vm.Floorplan.Walls.Add(wall);
        vm.Floorplan.Walls.Add(door);
        vm.Floorplan.Walls.Add(window_);
        vm.Floorplan.Zones.Add(zone);
        vm.Floorplan.Items.Add(desk);
        var (window, view) = Show(vm);
        try
        {
            var delete = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DeleteItemButton");
            foreach (var (item, label) in new (object Item, string Label)[]
                     {
                         (wall, "Delete Barrier"), (door, "Delete Door"), (window_, "Delete Window"), (zone, "Delete Area"),
                         (desk, "Delete Symbol")
                     })
            {
                vm.SelectedFloorplanItem = item;
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(label, vm.DeleteItemText);
                Assert.Equal(label, ButtonText(delete));
                Assert.Same(vm.DeleteSelectedItemCommand, delete.Command);
                Assert.True(delete.IsEffectivelyEnabled);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_result_card_shows_the_required_thickness_and_whether_the_specified_one_is_enough()
    {
        // A CT room (as in ShieldingEditorStructureTests): a corridor beyond the north wall, the isocentre in the room.
        TestEnvironment.UseInvariantNumbers();
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, new Sites { Name = "S" },
            new Units { id = 2, Modality = Modalities.CT }, null, new DialogManager());
        vm.Floorplan.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 6, Height = 3, Name = "Corridor", Occupancy = 0.2 });
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 3, Y = 2.7, Label = "Isocentre", Kind = FloorplanSourceKinds.CtIsocentre });
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" };
        vm.Floorplan.Walls.Add(wall);
        vm.MethodInputs.HeadProceduresText = "100";
        vm.MethodInputs.BodyProceduresText = "150";
        var (window, view) = Show(vm);
        try
        {
            vm.SelectedFloorplanItem = wall;
            Dispatcher.UIThread.RunJobs();
            var card = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "BarrierResultCard");
            Assert.True(card.IsEffectivelyVisible);
            Assert.Equal(vm.SelectedWallRequiredDisplay,
                card.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "RequiredThicknessText").Text);
            var notEnough = card.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "NotEnoughChip");
            var sufficient = card.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "SufficientChip");

            wall.Thickness = "0.01 mm Pb";
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.IsSelectedWallNotEnough, vm.SelectedWallAdditionalDisplay);
            Assert.Equal("Specified 0.01 mm Pb: not enough", vm.SelectedWallVerdict);
            Assert.True(notEnough.IsEffectivelyVisible);
            Assert.False(sufficient.IsEffectivelyVisible);
            Assert.Contains("Fail", notEnough.Classes);

            wall.Thickness = "50 mm Pb";
            Dispatcher.UIThread.RunJobs();
            Assert.True(vm.IsSelectedWallSufficient, vm.SelectedWallAdditionalDisplay);
            Assert.Equal("Specified 50 mm Pb: sufficient", vm.SelectedWallVerdict);
            Assert.True(sufficient.IsEffectivelyVisible);
            Assert.False(notEnough.IsEffectivelyVisible);
            Assert.Contains("Pass", sufficient.Classes);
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

            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.DetailsTab; // the form: Enter in a text box does not save
            Dispatcher.UIThread.RunJobs();
            DesignNameBox(view).Focus();
            Dispatcher.UIThread.RunJobs();
            Press(window, PhysicalKey.Enter);
            Assert.Null(vm.ValidationMessage);

            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.FloorplanTab; // the floorplan: Enter on the canvas does not save either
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
            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.FloorplanTab;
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
    public void Esc_leaves_a_floorplan_tool_first_then_runs_Cancel_which_is_Back()
    {
        var vm = NewEditor(new DialogManager());
        var cancelled = 0;
        vm.Closed = _ => cancelled++;
        var (window, view) = Show(vm);
        try
        {
            Assert.Same(vm.CancelCommand, DialogKeys.GetCancelCommand(view));

            vm.SetToolCommand.Execute("Wall");
            // Focus in the editor page (the floor plan's CAD tool rail), where the tool's Esc binding lives.
            view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FloorplanToolbar").GetVisualDescendants().OfType<Button>().First().Focus();
            Dispatcher.UIThread.RunJobs();
            Press(window, PhysicalKey.Escape);
            Assert.Equal(FloorplanTool.Select, vm.Tool); // the first Esc only leaves the tool
            Assert.Equal(0, cancelled);

            Press(window, PhysicalKey.Escape);              // with Select active, Esc is Cancel (Back To Designs)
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
            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.FloorplanTab;
            Dispatcher.UIThread.RunJobs();
            var toolbar = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FloorplanToolbar");
            Assert.NotNull(toolbar.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "DrawGroup"));
            Assert.NotNull(toolbar.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "InsertGroup"));
            Assert.NotNull(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ViewGroup"));

            // Delete is not in the tool rail; it is in the properties panel of the selection. Export PNG sits in the slim top bar.
            var toolbarButtons = toolbar.GetVisualDescendants().OfType<Button>().ToList();
            Assert.DoesNotContain(toolbarButtons, b => ReferenceEquals(b.Command, vm.DeleteSelectedItemCommand));
            Assert.Contains(view.GetVisualDescendants().OfType<Button>(), b => ReferenceEquals(b.Command, vm.ExportFloorplanPngCommand));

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
            vm.SelectedTabIndex = ShieldingDesignEditorViewModel.FloorplanTab;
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
        return File.ReadAllText(Path.Combine(RepoRoot.Find(), "Views", "ShieldingDesignEditorView.axaml"));
    }
}
