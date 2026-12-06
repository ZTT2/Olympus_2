using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The CBT item editor. The code here only links the text box's selection to the toolbar: the view model wraps or prefixes the
/// selection and asks for the caret back (<see cref="CbtItemEditorViewModel.SelectionRequested"/>); Ctrl+B, Ctrl+I and Ctrl+K run
/// Bold, Italic and Web link.
/// </summary>
public partial class CbtItemEditorView : UserControl
{
    private CbtItemEditorViewModel? _vm;

    public CbtItemEditorView()
    {
        InitializeComponent();
        BodyBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty) KeepSelection();
        };
        BodyBox.AddHandler(KeyDownEvent, OnBodyKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => TitleBox.Focus());
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm is not null) _vm.SelectionRequested -= Select;
        _vm = DataContext as CbtItemEditorViewModel;
        if (_vm is not null) _vm.SelectionRequested += Select;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_vm is not null) _vm.SelectionRequested -= Select;
        _vm = null;
    }

    private void KeepSelection()
    {
        if (_vm is null) return;
        var start = Math.Min(BodyBox.SelectionStart, BodyBox.SelectionEnd);
        var end = Math.Max(BodyBox.SelectionStart, BodyBox.SelectionEnd);
        _vm.Selection = (start, end - start);
    }

    private void Select(int start, int length) => Dispatcher.UIThread.Post(() =>
    {
        BodyBox.Focus();
        BodyBox.CaretIndex = start + length;
        BodyBox.SelectionStart = start;
        BodyBox.SelectionEnd = start + length;
    });

    private void OnBodyKeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null || (e.KeyModifiers & KeyModifiers.Control) == 0) return;
        var command = e.Key switch
        {
            Key.B => _vm.BoldCommand,
            Key.I => _vm.ItalicCommand,
            Key.K => _vm.InsertLinkCommand,
            _ => null
        };
        if (command is null) return;
        KeepSelection();
        command.Execute(null);
        e.Handled = true;
    }
}
