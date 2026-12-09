using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The CBT item editor. The code here links the text box's selection to the toolbar (the view model wraps or prefixes the
/// selection and asks for the caret back, <see cref="CbtItemEditorViewModel.SelectionRequested"/>; Ctrl+B, Ctrl+I and Ctrl+K run
/// Bold, Italic and Web link) and, for a text item, makes the dialog as large as the window allows: the wide frame, and a text
/// box and preview whose height follows the window. In the CBT page's side sheet (CBT-06) the card's own header, footer, frame and
/// dialog keys give way to the sheet's, and only the text area's height follows the window.
/// </summary>
public partial class CbtItemEditorView : UserControl
{
    // What a text item's dialog keeps clear of the window: its header, title field, toolbar, attached files and footer, plus a margin
    // above and below; and a margin at each side.
    private const double TextChromeHeight = 560;
    private const double DialogChromeHeight = 240;
    private const double WindowSideMargins = 96;
    private const double SmallestTextAreaHeight = 320;
    private const double SmallestDialogWidth = 720;

    private CbtItemEditorViewModel? _vm;
    private Control? _room;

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
        if (_vm is not null) { _vm.SelectionRequested -= Select; _vm.PropertyChanged -= OnVmPropertyChanged; }
        _vm = DataContext as CbtItemEditorViewModel;
        if (_vm is not null) { _vm.SelectionRequested += Select; _vm.PropertyChanged += OnVmPropertyChanged; }
        if (_vm is { InSheet: true }) UseSheetFrame();
        FitToWindow();
        ShowSourcePane();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _room = (Control?)this.FindAncestorOfType<ShadUI.DialogHost>() ?? TopLevel.GetTopLevel(this);
        if (_room is not null) _room.SizeChanged += OnRoomSizeChanged;
        FitToWindow();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_vm is not null) { _vm.SelectionRequested -= Select; _vm.PropertyChanged -= OnVmPropertyChanged; }
        _vm = null;
        if (_room is not null) _room.SizeChanged -= OnRoomSizeChanged;
        _room = null;
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CbtItemEditorViewModel.IsSourceOpen) or nameof(CbtItemEditorViewModel.TextTab)) ShowSourcePane();
    }

    /// <summary>The text's tabs (CBT-06): Preview or Source takes the whole width alone; Side by Side splits it.</summary>
    private void ShowSourcePane()
    {
        var source = _vm?.IsSourceOpen ?? true;
        var preview = _vm?.IsPreviewOpen ?? true;
        TextArea.ColumnDefinitions[0].Width = source ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        TextArea.ColumnDefinitions[1].Width = preview ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        TextArea.ColumnSpacing = source && preview && this.TryFindResource("SpaceLg", ActualThemeVariant, out var space) && space is double gap ? gap : 0;
    }

    private void OnRoomSizeChanged(object? sender, SizeChangedEventArgs e) => FitToWindow();

    /// <summary>The side sheet brings the title, Save, Cancel, the frame and the keys: the card shows only its fields.</summary>
    private void UseSheetFrame()
    {
        Frame.Header = null;
        Frame.Footer = null;
        Frame.Width = double.NaN;
        Frame.MaxWidth = double.PositiveInfinity;
        Frame.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        Frame.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        Frame.BorderThickness = new Thickness(0);
        Frame.Padding = new Thickness(0);
        Frame.Background = Avalonia.Media.Brushes.Transparent;
        DialogScroll.MaxHeight = double.PositiveInfinity;
        Olympus_2.Controls.DialogKeys.SetSaveCommand(this, null);
        Olympus_2.Controls.DialogKeys.SetCancelCommand(this, null);
    }

    /// <summary>A text item: the wide frame inside the window's width, and the text area as tall as the window allows.</summary>
    private void FitToWindow()
    {
        if (_vm is not { IsText: true } || _room is null) return;
        var window = _room.Bounds.Size;
        if (window.Width <= 0 || window.Height <= 0) return;
        if (_vm.InSheet)
        {
            TextArea.Height = Math.Max(SmallestTextAreaHeight, window.Height - TextChromeHeight);
            return;
        }
        if (this.TryFindResource("DialogWidthEditorWide", ActualThemeVariant, out var wide) && wide is double width) Frame.Width = width;
        Frame.MaxWidth = Math.Max(SmallestDialogWidth, window.Width - WindowSideMargins);
        DialogScroll.MaxHeight = Math.Max(SmallestTextAreaHeight, window.Height - DialogChromeHeight);
        TextArea.Height = Math.Max(SmallestTextAreaHeight, window.Height - TextChromeHeight);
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
