using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Insert Standard Finding button and its dropdown (<see cref="StandardFindingPickerViewModel"/>): the list is read when the
/// dropdown opens and the dropdown closes once an entry is inserted. <see cref="Compact"/> draws it as an icon button.
/// </summary>
public partial class StandardFindingPicker : UserControl
{
    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<StandardFindingPicker, bool>(nameof(Compact));

    private StandardFindingPickerViewModel? _model;

    public StandardFindingPicker()
    {
        InitializeComponent();
        if (PickerButton.Flyout is PopupFlyoutBase flyout)
        {
            flyout.Opening += (_, _) => _model?.Refresh();
            flyout.Opened += (_, _) => FilterBox.Focus();
        }
        ApplyCompact(false);
    }

    /// <summary>An icon button (Ghost) instead of the labelled Outline button.</summary>
    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    /// <summary>Opens the dropdown (for tests).</summary>
    internal void Open() => PickerButton.Flyout?.ShowAt(PickerButton);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CompactProperty) ApplyCompact(change.GetNewValue<bool>());
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null) _model.Inserted -= OnInserted;
        _model = DataContext as StandardFindingPickerViewModel;
        if (_model is not null) _model.Inserted += OnInserted;
    }

    private void OnInserted(object? sender, EventArgs e) => PickerButton.Flyout?.Hide();

    private void ApplyCompact(bool compact)
    {
        PickerLabel.IsVisible = !compact;
        PickerButton.Classes.Set("Outline", !compact);
        PickerButton.Classes.Set("Ghost", compact);
        PickerButton.Classes.Set("IconButton", compact);
    }
}
