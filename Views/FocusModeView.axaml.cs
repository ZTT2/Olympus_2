using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// Focus mode's steps over the testing dialog (glossary: Focus mode). Keys: Enter next box, Shift+Enter back, PgDn / PgUp the
/// next or earlier step, Alt+S Skip reading, = repeats the reading above and Backspace in an empty box goes back (Keyboard
/// rhythm). Esc is the dialog's: it leaves Focus mode.
/// </summary>
public partial class FocusModeView : UserControl
{
    public static readonly IValueConverter Bold = new FuncValueConverter<bool, FontWeight>(b => b ? FontWeight.SemiBold : FontWeight.Normal);

    private FocusModeViewModel? _viewModel;

    public FocusModeView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.FocusRequested -= OnFocusRequested;
        _viewModel = DataContext as FocusModeViewModel;
        if (_viewModel is null) return;
        _viewModel.FocusRequested += OnFocusRequested;
        OnFocusRequested(_viewModel.CurrentField);
    }

    /// <summary>The box (text box or drop-down) that shows a field, if it is on screen.</summary>
    internal Control? BoxOf(FocusField field) => this.GetVisualDescendants().OfType<Control>()
        .FirstOrDefault(c => c is TextBox or ComboBox && ReferenceEquals(c.DataContext, field) && c.IsEffectivelyVisible);

    private void OnFocusRequested(FocusField? field) => Dispatcher.UIThread.Post(() =>
    {
        if (_viewModel is null) return;
        if (field is not null && BoxOf(field) is { } box)
        {
            box.BringIntoView();
            box.Focus(NavigationMethod.Tab);
            if (box is TextBox text) text.SelectAll();
            return;
        }
        if (field is null)
        {
            var button = _viewModel.IsLastStep ? (Control)CompleteStepButton : NextStepButton;
            if (button.IsEffectivelyEnabled) button.Focus(NavigationMethod.Tab);
        }
    }, DispatcherPriority.Background);

    private static FocusField? FieldOf(object? source) => source is Visual visual
        ? visual.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => c is TextBox or ComboBox)?.DataContext as FocusField
        : null;

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (_viewModel is not null && FieldOf(e.Source) is { } field) _viewModel.FieldFocused(field);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is not { } vm) return;
        var field = FieldOf(e.Source);
        var mods = e.KeyModifiers;
        switch (e.Key)
        {
            case Key.PageDown when mods == KeyModifiers.None:
                vm.NextStep(); e.Handled = true; return;
            case Key.PageUp when mods == KeyModifiers.None:
                vm.PreviousStep(); e.Handled = true; return;
            case Key.S when mods == KeyModifiers.Alt && vm.ShowSkip:
                vm.Skip(); e.Handled = true; return;
        }
        if (field is null) return;
        if (e.Source is Visual v && v.GetSelfAndVisualAncestors().OfType<ComboBox>().FirstOrDefault() is { IsDropDownOpen: true }) return;
        if (field != vm.CurrentField) vm.FieldFocused(field);
        if (e.Key == Key.Enter && mods == KeyModifiers.None) { vm.Enter(); e.Handled = true; }
        else if (e.Key == Key.Enter && mods == KeyModifiers.Shift) { vm.Back(); e.Handled = true; }
        else if (e.Key == Key.Back && mods == KeyModifiers.None && vm.ShowTicker && field.IsEmpty) { vm.Back(); e.Handled = true; }
    }

    private void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (_viewModel is not { ShowTicker: true } vm || e.Text != "=" || FieldOf(e.Source) is not { Kind: FocusFieldKind.Reading } field) return;
        if (field != vm.CurrentField) vm.FieldFocused(field);
        vm.RepeatAbove();
        e.Handled = true;
    }
}
