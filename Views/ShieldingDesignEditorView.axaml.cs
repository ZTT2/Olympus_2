using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ShieldingDesignEditorView : UserControl
{
    public ShieldingDesignEditorView()
    {
        InitializeComponent();

        // Esc anywhere in the editor (a text box, the tool bar, a panel, the canvas) first leaves Insert and the other
        // temporary floorplan tools for Select. Key bindings are seen before the key event and from the focused control
        // up, so this binding on the page wins over the editor frame's Esc (Back). With Select already
        // active it declines, and Esc runs the frame's Back (Cancel, which asks first when there are unsaved changes).
        // An open drop-down keeps Esc for itself.
        EditorPage.KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.Escape),
            Command = new RelayCommand(LeaveTool, CanLeaveTool)
        });

        // Enter in the Real distance box applies the scale. DialogKeys takes plain Enter at the root (and does nothing
        // here: there is no DialogFooter PrimaryCommand), so the box handles it first.
        ScaleDistanceBox.AddHandler(KeyDownEvent, OnScaleDistanceKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private bool CanLeaveTool() =>
        DataContext is ShieldingDesignEditorViewModel { Tool: not FloorplanTool.Select } && !DialogKeys.HasOpenDropDown(this);

    private void LeaveTool()
    {
        // Esc while clicking an area's corners drops those corners and keeps the Area tool.
        if (FloorplanEditor.IsDrawingZone) FloorplanEditor.CancelZoneDraft();
        else if (DataContext is ShieldingDesignEditorViewModel vm) vm.CancelTool();
    }

    private void OnScaleDistanceKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return) || e.KeyModifiers != KeyModifiers.None) return;
        e.Handled = true;
        if (DataContext is ShieldingDesignEditorViewModel vm && vm.DrawingImport.ApplyScaleCommand.CanExecute(null))
            vm.DrawingImport.ApplyScaleCommand.Execute(null);
    }

    /// <summary>A section link of the Details tab (SHD-06): scrolls the form so that section starts at the top.</summary>
    private void OnSectionLink(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag }) return;
        Control? target = tag == "Workload"
            ? new[] { CtSection, OutsideSection, NmSection, RadiographicSection }.FirstOrDefault(c => c.Content is not null)
            : this.FindControl<Control>(tag + "Section");
        if (target?.TranslatePoint(default, DetailsBody) is { } top)
            DetailsScroll.Offset = new Vector(DetailsScroll.Offset.X, top.Y);
    }

    private void OnZoomToFit(object? sender, RoutedEventArgs e) => FloorplanEditor.ZoomToFit();
    private void OnZoomIn(object? sender, RoutedEventArgs e) => FloorplanEditor.ZoomIn();
    private void OnZoomOut(object? sender, RoutedEventArgs e) => FloorplanEditor.ZoomOut();
    private void OnZoomReset(object? sender, RoutedEventArgs e) => FloorplanEditor.SetZoomPercent(100);

    /// <summary>Closes the Symbols menu once a symbol is picked and hands the keyboard back to the canvas.</summary>
    private void OnInsertPicked(object? sender, RoutedEventArgs e)
    {
        InsertButton.Flyout?.Hide();
        FloorplanEditor.Focus();
    }
}
