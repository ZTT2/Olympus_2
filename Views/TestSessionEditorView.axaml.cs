using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Views;

public partial class TestSessionEditorView : UserControl
{
    private TestSessionEditorViewModel? _viewModel;
    private Window? _window;

    public TestSessionEditorView()
    {
        InitializeComponent();
        // Tunnel, so Enter is seen before a TextBox or ComboBox acts on it.
        TestsList.AddHandler(KeyDownEvent, OnReadingKeyDown, RoutingStrategies.Tunnel);
        AnchorDataMenu();
    }

    /// <summary>
    /// Import meter file opens a file picker on the window of the control it is given. A menu item sits in a popup that
    /// closes as it runs, so the item is anchored to the Data button, which stays in the dialog (as the old button was).
    /// </summary>
    private void AnchorDataMenu()
    {
        if (DataMenuButton.Flyout is not MenuFlyout menu) return;
        foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.Name == "ImportMeterFileItem"))
            item.CommandParameter = DataMenuButton;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null) _viewModel.ScrollRequested -= OnScrollRequested;
        _viewModel = DataContext as TestSessionEditorViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ScrollRequested += OnScrollRequested;
            _viewModel.FolderPicker = PickExportFolder;
            _viewModel.ExistingFilesChooser = ChooseExistingFiles;
        }
    }

    /// <summary>Shows the folder dialog for the CSV export of every input page; null when cancelled.</summary>
    private async Task<string?> PickExportFolder()
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return null;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose a folder for the CSV files", AllowMultiple = false
        });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    /// <summary>
    /// Asks once what to do with the files that already exist (Replace All, Keep Both or Cancel).
    /// A dismissed dialog gives Cancel. The dialog is shown on the session's inner dialog host.
    /// </summary>
    private Task<ExistingFileChoice> ChooseExistingFiles(IReadOnlyList<string> existingNames)
    {
        if (_viewModel is not { } vm) return Task.FromResult(ExistingFileChoice.Cancel);
        var dialog = vm.InnerDialog;
        try { dialog.Register<ExistingFilesView, ExistingFilesViewModel>(); }
        catch (ArgumentException) { /* Registered by an earlier export in this session. */ }
        var done = new TaskCompletionSource<ExistingFileChoice>();
        ExistingFilesViewModel? prompt = null;
        prompt = new ExistingFilesViewModel(existingNames, choice =>
        {
            done.TrySetResult(choice);
            try { dialog.Close(prompt!, new CloseDialogOptions { Success = choice != ExistingFileChoice.Cancel }); }
            catch (InvalidOperationException) { /* The dialog was never shown: the choice is already given. */ }
        });
        dialog.CreateDialog(prompt).Dismissible()
            .WithCancelCallback(() => done.TrySetResult(ExistingFileChoice.Cancel)).Show();
        return done.Task;
    }

    /// <summary>The cursor starts in the first reading still to enter, so testing can begin without the mouse.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window is not null) _window.Closing += OnWindowClosing;
        // The dialog host covers the page area (not the sidebar); without one (a test window) the window is the area.
        _area = this.FindAncestorOfType<ShadUI.DialogHost>() ?? (Control?)TopLevel.GetTopLevel(this);
        if (_area is not null)
        {
            _area.PropertyChanged += OnAreaPropertyChanged;
            FitToWindow();
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (_viewModel is { CanEdit: true } vm && vm.FirstEmptyShownReading() is { } first) Focus(first);
        }, DispatcherPriority.Background);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window is not null) _window.Closing -= OnWindowClosing;
        _window = null;
        if (_area is not null) _area.PropertyChanged -= OnAreaPropertyChanged;
        _area = null;
    }

    /// <summary>The area the dialog is shown over: the page's dialog host, else the window.</summary>
    private Control? _area;

    private void OnAreaPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty || e.Property == TopLevel.ClientSizeProperty) FitToWindow();
    }

    /// <summary>
    /// The testing dialog fills the area it is shown over (the page's dialog host), less a margin on each side: a session
    /// can hold dozens of tests and large input pages. The design-time size (DialogWidthEditor, EditorMinHeight) stays as
    /// the size until the area is known.
    /// </summary>
    private void FitToWindow()
    {
        if (_area is null) return;
        var margin = this.TryFindResource("EditorWindowMargin", out var m) && m is double d ? d : 24;
        var size = _area is TopLevel top ? top.ClientSize : _area.Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) return;
        EditorCard.Width = Math.Max(640, size.Width - 2 * margin);
        EditorCard.Height = Math.Max(480, size.Height - 2 * margin);
    }

    /// <summary>The window's close button asks about unsaved changes as Close does, and the window closes once they are dealt with.</summary>
    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown) return;
        if (_viewModel is not { HasUnsavedChanges: true } vm || _window is not { } window) return;
        e.Cancel = true;
        vm.RequestClose(window.Close);
    }

    /// <summary>
    /// Enter in a reading moves to the next reading of the input, then the first reading of the next input (skipping
    /// tests marked Not performed), scrolling it into view.
    /// A checklist's drop-down, when open, takes Enter itself to pick the highlighted item.
    /// </summary>
    private void OnReadingKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || _viewModel is null) return;
        if (e.Source is not Control source) return;
        if (source.GetSelfAndVisualAncestors().OfType<InputPageEntryView>().Any()) return;
        var field = FindReading(source);
        if (field is null) return;
        if (field is ComboBox { IsDropDownOpen: true }) return;
        var current = field.DataContext switch
        {
            ReadingViewModel reading => reading,
            TestInputViewModel input => input.Readings[0],
            _ => null
        };
        if (current is null) return;

        e.Handled = true;
        if (_viewModel.NextReading(current) is { } next) Focus(next);
    }

    /// <summary>The reading control the key came from (the event's source may be a part inside it).</summary>
    private static Control? FindReading(Control source)
    {
        for (Visual? v = source; v is not null; v = v.GetVisualParent())
            if (v is Control control && control.Classes.Contains("Reading")) return control;
        return null;
    }

    /// <summary>Focuses the visible field of a reading (its box, the one box of a single-reading input, or the drop-down of a checklist item).</summary>
    private void Focus(ReadingViewModel reading)
    {
        // The next reading may be in another group: show that group's tab first, then focus once its cards are laid out.
        if (_viewModel?.SelectGroupOf(reading.Input.Entry) == true)
        {
            Dispatcher.UIThread.Post(() => Focus(reading), DispatcherPriority.Background);
            return;
        }
        var input = reading.Input;
        var target = TestsList.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(c => c.Classes.Contains("Reading") && c.IsVisible &&
                                 (ReferenceEquals(c.DataContext, reading) || !input.IsMultiReading && ReferenceEquals(c.DataContext, input)));
        if (target is null) return;
        target.Focus(NavigationMethod.Tab);
        target.BringIntoView();
        if (target is TextBox box) box.SelectAll();
    }

    /// <summary>
    /// Scrolls a tab so an entry is at the top. The tab may only just have been selected, so this waits
    /// until its content has been laid out.
    /// </summary>
    private void OnScrollRequested(int tab, int index)
    {
        var (viewer, list) = tab == TestSessionEditorViewModel.WalkthroughTab
            ? (WalkthroughScroll, WalkthroughList)
            : (TestsScroll, TestsList);
        Dispatcher.UIThread.Post(() => Dispatcher.UIThread.Post(() => ScrollTo(viewer, list, index), DispatcherPriority.Background),
            DispatcherPriority.Background);
    }

    private static void ScrollTo(ScrollViewer viewer, ItemsControl list, int index)
    {
        if (list.ContainerFromIndex(index) is not { } container || viewer.Content is not Visual content) return;
        if (container.TranslatePoint(new Point(0, 0), content) is not { } point) return;
        viewer.Offset = new Vector(viewer.Offset.X, Math.Max(0, point.Y - 4));
    }
}
