using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The dose report editor, in the editor frame (FND-08: Back, title and state pill, save-state line, Save Report). It takes the
/// width and height of the area it is shown over (less EditorWindowMargin each side, up to DialogWidthEditorWide wide), in three columns: patient and exam, the
/// worksheet, and the Result, which so stays in view as values are typed. Its body still scrolls on a small window.
/// "Units used" is a dropdown (grouped by modality group, with search) whose ticked units show as chips (D290).
/// </summary>
public partial class DoseReportEditorView : UserControl
{
    /// <summary>The frame's least height on a small window (the body scrolls inside it).</summary>
    private const double FrameMinHeight = 480;

    private Control? _area;

    public DoseReportEditorView()
    {
        InitializeComponent();
        UnitsFlyout.Opened += (_, _) => Dispatcher.UIThread.Post(() => { if (UnitsSearch.IsVisible) UnitsSearch.Focus(); });
    }

    /// <summary>The units dropdown (a flyout has no generated field: it is not a control).</summary>
    private FlyoutBase UnitsFlyout => FlyoutBase.GetAttachedFlyout(UnitsBox)!;

    private void OpenUnits()
    {
        if (UnitsBox.IsEffectivelyEnabled) FlyoutBase.ShowAttachedFlyout(UnitsBox);
    }

    private void OnUnitsBoxTapped(object? sender, TappedEventArgs e) => OpenUnits();

    /// <summary>Enter, Space, F4 or Alt+Down open the dropdown from the keyboard, as on a combo box.</summary>
    private void OnUnitsBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space or Key.F4 || (e.Key == Key.Down && e.KeyModifiers.HasFlag(KeyModifiers.Alt)))
        {
            OpenUnits();
            e.Handled = true;
        }
    }

    /// <summary>Hands the file and folder dialogs of *Fill from DICOM…* to the view model.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is DoseReportEditorViewModel vm)
        {
            vm.PickDicomFile = () => PageViewHelpers.OpenFileAsync(this, "Fill from a DICOM file",
                new FilePickerFileType("DICOM files") { Patterns = new[] { "*.dcm", "*.dicom", "*.ima", "*" } });
            vm.PickDicomFolder = () => PageViewHelpers.OpenFolderAsync(this, "Fill from a DICOM folder");
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // The page's dialog host (it covers the page area), as the Testing dialog does; without one (a test window) the window.
        _area = this.FindAncestorOfType<ShadUI.DialogHost>() ?? (Control?)TopLevel.GetTopLevel(this);
        if (_area is not null) _area.PropertyChanged += OnAreaPropertyChanged;
        Fit();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_area is not null) _area.PropertyChanged -= OnAreaPropertyChanged;
        _area = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnAreaPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty) Fit();
    }

    /// <summary>Sizes the editor frame to the area, less the margins (width up to DialogWidthEditorWide); the body scrolls inside it.</summary>
    private void Fit()
    {
        if (_area is null) return;
        var size = _area.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) return;
        var margin = Resource("EditorWindowMargin", 40);
        var width = Math.Max(640, Math.Min(Resource("DialogWidthEditorWide", 1640), size.Width - 2 * margin));
        if (Math.Abs(Frame.Width - width) > 1) Frame.Width = width;
        var height = Math.Max(FrameMinHeight, size.Height - 2 * margin);
        if (double.IsNaN(Frame.Height) || Math.Abs(Frame.Height - height) > 1) Frame.Height = height;
    }

    private double Resource(string key, double fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is double d ? d : fallback;

    /// <summary>Done closes the units dropdown (ticking a unit keeps it open, so several can be ticked).</summary>
    private void OnUnitsDoneClick(object? sender, RoutedEventArgs e)
    {
        UnitsFlyout.Hide();
        UnitsBox.Focus();
    }
}
