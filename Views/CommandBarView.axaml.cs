using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The command palette over the shell (Ctrl+Shift+P, also available as &gt; in Search). Ctrl+Space is no longer intercepted so voice
/// entry and formula autocomplete keep it. The keyboard goes back to where it was when the bar closes. It does not open over an open
/// dialog, so a command never leaves an unsaved dialog behind.
/// </summary>
public partial class CommandBarView : UserControl
{
    private const int PageStep = 8;

    private TopLevel? _window;
    private CommandBarViewModel? _bar;
    private IInputElement? _focusBefore;

    public CommandBarView()
    {
        InitializeComponent();
        // Before the box: Up, Down and Page keys would move its caret.
        QueryBox.AddHandler(KeyDownEvent, OnBoxKeyDown, RoutingStrategies.Tunnel);
        // The bar's view model outlives this view, so it is listened to only while the view is in a window.
        DataContextChanged += (_, _) => Follow(_window is null ? null : DataContext as CommandBarViewModel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        _window?.AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Follow(DataContext as CommandBarViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _window?.RemoveHandler(KeyDownEvent, OnWindowKeyDown);
        _window = null;
        _focusBefore = null;
        _bar?.Close();   // signed out: the next account starts with a closed bar
        Follow(null);
        base.OnDetachedFromVisualTree(e);
    }

    private void Follow(CommandBarViewModel? bar)
    {
        if (_bar is not null) _bar.PropertyChanged -= OnBarChanged;
        _bar = bar;
        if (_bar is not null) _bar.PropertyChanged += OnBarChanged;
    }

    private void OnBarChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CommandBarViewModel.IsOpen) || _bar is not { IsOpen: false }) return;
        var before = _focusBefore;
        _focusBefore = null;
        if (before is Visual visual && visual.IsAttachedToVisualTree()) before.Focus();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        // Not while the idle lock covers the shell (its content is disabled then).
        if (_bar is null || !IsEffectivelyEnabled || !KeyMap.CommandBar.Matches(e.Key, e.KeyModifiers)) return;
        if (!_bar.IsOpen)
        {
            if (HasOpenDialog()) return;
            _focusBefore = _window?.FocusManager?.GetFocusedElement();
            _bar.Open();
            if (_bar.IsOpen) QueryBox.Focus();
        }
        e.Handled = true;
    }

    private bool HasOpenDialog() =>
        _window?.GetVisualDescendants().OfType<ShadUI.DialogHost>().Any(h => h.IsEffectivelyVisible && MainWindow.HasOpenDialog(h)) == true;

    private void OnBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (_bar is not { IsOpen: true } bar) return;
        switch (e.Key)
        {
            case Key.Down:
            case Key.Tab when e.KeyModifiers == KeyModifiers.None:
                bar.Move(1);
                break;
            case Key.Up:
            case Key.Tab when e.KeyModifiers == KeyModifiers.Shift:
                bar.Move(-1);
                break;
            case Key.PageDown:
                bar.MovePage(PageStep);
                break;
            case Key.PageUp:
                bar.MovePage(-PageStep);
                break;
            case Key.Enter:
                bar.Run();
                break;
            case Key.Escape:
                bar.Close();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnOutsidePressed(object? sender, PointerPressedEventArgs e)
    {
        _bar?.Close();
        e.Handled = true;
    }

    private void OnListTapped(object? sender, TappedEventArgs e)
    {
        // A tap on the scroll bar or between rows runs nothing.
        if ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is CommandBarRow row) _bar?.Run(row);
    }
}
