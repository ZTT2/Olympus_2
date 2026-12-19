using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Lucide.Avalonia;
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
        _fill = new WindowFill(this, EditorCard);
        // Tunnel, so Enter is seen before a TextBox or ComboBox acts on it.
        TestsList.AddHandler(KeyDownEvent, OnReadingKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnFocusModeKeyDown, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnFieldGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
        AnchorDataMenu();
        _imageSeriesItems.AddRange(ImageSeriesMenu.AddTo((MenuFlyout)DataMenuButton.Flyout!));
        _imageSeriesItems.AddRange(ImageSeriesMenu.AddTo((MenuFlyout)AddImageSeriesButton.Flyout!));
        BindImageSeriesItems();
        AttachVoice();
        AttachUndoKeys();
    }

    /// <summary>The Add image series items of the Data menu and of the Images tab's button (built by <see cref="ImageSeriesMenu" />).</summary>
    private readonly List<MenuItem> _imageSeriesItems = new();

    /// <summary>Points the Add image series items at the session's commands and shows them only where images can be linked.</summary>
    private void BindImageSeriesItems()
    {
        foreach (var item in _imageSeriesItems) ImageSeriesMenu.Bind(item, _viewModel);
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(TestSessionEditorViewModel.CanLinkImages) or nameof(TestSessionEditorViewModel.CanEdit)
            or nameof(TestSessionEditorViewModel.IsReadOnly) or nameof(TestSessionEditorViewModel.IsTrial))
            BindImageSeriesItems();
        if (e.PropertyName is null or nameof(TestSessionEditorViewModel.IsSideBySideShown) or nameof(TestSessionEditorViewModel.IsReportPreviewShown))
            ApplyLayout();
        if (e.PropertyName is null or nameof(TestSessionEditorViewModel.IsFocusMode) or nameof(TestSessionEditorViewModel.CanUseFocusMode))
            ApplyFocusMode();
    }

    /// <summary>
    /// Side by side: Data Entry in the left column, the section's cards in the right one. Tabs: whichever pane is shown
    /// takes the whole width. The report preview, when shown, takes a column at the right as wide as each of the others.
    /// </summary>
    private void ApplyLayout()
    {
        var split = _viewModel?.IsSideBySideShown == true;
        var preview = _viewModel?.IsReportPreviewShown == true;
        var space = this.TryFindResource("SpaceMd", out var gap) && gap is double d ? d : 12;
        Grid.SetColumn(DataEntryScroll, 0);
        Grid.SetColumnSpan(DataEntryScroll, split ? 1 : 2);
        Grid.SetColumn(TestsScroll, split ? 1 : 0);
        Grid.SetColumnSpan(TestsScroll, split ? 1 : 2);
        TestsBody.ColumnSpacing = split ? space : 0;
        PreviewSplit.ColumnDefinitions[0].Width = new GridLength(split ? 2 : 1, GridUnitType.Star);
        PreviewSplit.ColumnDefinitions[1].Width = preview ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        PreviewSplit.ColumnSpacing = preview ? space : 0;
    }

    /// <summary>Edit in Data Entry: scrolls the Data Entry pane to the table (or the page's cells) once it is laid out.</summary>
    private void OnDataEntryScrollRequested(object target) =>
        Dispatcher.UIThread.Post(() => Dispatcher.UIThread.Post(() =>
        {
            var control = DataEntryList.GetVisualDescendants().OfType<Control>().FirstOrDefault(c =>
                ReferenceEquals(c.DataContext, target) && c is Border b && (b.Classes.Contains("PageTable") || b.Classes.Contains("PageCells")));
            if (control is null || DataEntryScroll.Content is not Visual content) return;
            if (control.TranslatePoint(new Point(0, 0), content) is not { } point) return;
            DataEntryScroll.Offset = new Vector(DataEntryScroll.Offset.X, Math.Max(0, point.Y - 4));
        }, DispatcherPriority.Background), DispatcherPriority.Background);

    /// <summary>
    /// Import meter file opens a file picker on the window of the control it is given. A menu item sits in a popup that
    /// closes as it runs, so the item is anchored to the Data button, which stays in the dialog (as the old button was).
    /// </summary>
    private void AnchorDataMenu()
    {
        if (DataMenuButton.Flyout is not MenuFlyout menu) return;
        foreach (var item in menu.Items.OfType<MenuItem>().Where(i => i.Name is "ImportMeterFileItem" or "ImportDoseReportItem" or "ShowKvWaveformItem"))
            item.CommandParameter = DataMenuButton;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.ScrollRequested -= OnScrollRequested;
            _viewModel.ReadingFocusRequested -= Focus;
            _viewModel.FindFocusRequested -= OnFindFocusRequested;
            _viewModel.DataEntryScrollRequested -= OnDataEntryScrollRequested;
            _viewModel.Closing -= OnClosing;
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.SentToReading -= OnSentToReading;
            _viewModel.FocusStepsClosed -= OnFocusStepsClosed;
        }
        _viewModel = DataContext as TestSessionEditorViewModel;
        BindImageSeriesItems();
        ApplyLayout();
        ApplyFill();
        ApplyFocusMode();
        if (_viewModel is not null)
        {
            _viewModel.ScrollRequested += OnScrollRequested;
            _viewModel.ReadingFocusRequested += Focus;
            _viewModel.FindFocusRequested += OnFindFocusRequested;
            _viewModel.DataEntryScrollRequested += OnDataEntryScrollRequested;
            _viewModel.Closing += OnClosing;
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.SentToReading += OnSentToReading;
            _viewModel.FocusStepsClosed += OnFocusStepsClosed;
            _viewModel.FolderPicker = PickExportFolder;
            _viewModel.ExistingFilesChooser = ChooseExistingFiles;
            _viewModel.ShowPhantomFillPreview = ShowPhantomFillPreview;
        }
    }

    /// <summary>
    /// Shows the phantom reading fill preview on the session's inner dialog host, bringing this window to the front first (the fill
    /// can start from a viewer window's QA tab).
    /// </summary>
    private Task<bool> ShowPhantomFillPreview(PhantomFillPreviewViewModel preview)
    {
        if (_viewModel is not { } vm) return Task.FromResult(false);
        (TopLevel.GetTopLevel(this) as Window)?.Activate();
        var dialog = vm.InnerDialog;
        try { dialog.Register<PhantomFillPreviewView, PhantomFillPreviewViewModel>(); }
        catch (ArgumentException) { /* Registered by an earlier fill in this session. */ }
        preview.Dialog = dialog;
        var completion = new TaskCompletionSource<bool>();
        dialog.CreateDialog(preview).Dismissible()
            .WithSuccessCallback(_ => completion.TrySetResult(true))
            .WithCancelCallback(() => completion.TrySetResult(false)).Show();
        return completion.Task;
    }

    /// <summary>Shows the folder dialog for the CSV export of every input page; null when cancelled.</summary>
    private Task<string?> PickExportFolder() => PageViewHelpers.OpenFolderAsync(this, "Choose a folder for the CSV files");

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
        ApplyFill();
        ApplyFocusMode();
        Dispatcher.UIThread.Post(() =>
        {
            if (_viewModel is not { CanEdit: true } vm) return;
            if (vm.FirstEmptyShownReading() is { } first) Focus(first);
            else if (vm.FirstEmptyPageCell() is { } cell) FocusPageCell(cell, attempts: 4);
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Focuses a page cell's box on the Data Entry pane. The pages are built after the dialog is drawn (DeferredContentControl),
    /// so this tries again on the next few layout passes until the box exists.
    /// </summary>
    private void FocusPageCell(PageCellViewModel cell, int attempts)
    {
        var box = DataEntryList.GetVisualDescendants().OfType<TextBox>()
            .FirstOrDefault(b => ReferenceEquals(b.DataContext, cell) && b.IsEffectivelyVisible);
        if (box is null)
        {
            if (attempts > 0) Dispatcher.UIThread.Post(() => FocusPageCell(cell, attempts - 1), DispatcherPriority.Background);
            return;
        }

        box.Focus(NavigationMethod.Tab);
        box.BringIntoView();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window is not null) _window.Closing -= OnWindowClosing;
        _focus.Exit();
        _window = null;
        _fill.Detach();
    }

    /// <summary>
    /// The testing dialog fills the window's content area less a margin (<see cref="WindowFill"/>): a session can hold dozens of
    /// tests and large input pages, and Side by side needs the width. Shown inside the survey (<see cref="SiteSurveyView"/>), the
    /// survey fills the window and the testing dialog's card fills the survey's main area instead.
    /// </summary>
    private readonly WindowFill _fill;

    /// <summary>Fits the card to the window, or (in the survey) lets it fill the space it is given.</summary>
    private void ApplyFill()
    {
        // In the survey the footer is narrower (the units are beside it): the key hints give way to the buttons.
        KeyHints.IsVisible = _viewModel?.InSurvey != true;
        if (_viewModel?.IsEmbedded == true)
        {
            _fill.Detach();
            EditorCard.Width = double.NaN;
            EditorCard.Height = double.NaN;
            EditorCard.HorizontalAlignment = HorizontalAlignment.Stretch;
            EditorCard.VerticalAlignment = VerticalAlignment.Stretch;
            return;
        }

        if (TopLevel.GetTopLevel(this) is not null) _fill.Attach();
    }

    private void OnClosing()
    {
        _focus.Exit();
        if (_viewModel?.IsEmbedded != true) _fill.Closing();
    }

    /// <summary>How long the host stays stretched after the dialog starts closing (<see cref="WindowFill.RestoreDelay"/>).</summary>
    internal static TimeSpan RestoreDelay
    {
        get => WindowFill.RestoreDelay;
        set => WindowFill.RestoreDelay = value;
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

    /// <summary>
    /// Focuses the visible field of a reading (its box, the one box of a single-reading input, or the drop-down of a checklist
    /// item). A card draws an input either in its row or as a line under it, so only the shown one counts.
    /// </summary>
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
            .FirstOrDefault(c => c.Classes.Contains("Reading") && c.IsEffectivelyVisible &&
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

    private static void ScrollTo(ScrollViewer viewer, ItemsControl list, int index, bool retried = false)
    {
        // The walkthrough builds only the steps in view (EQM-07): bring a step that has no container yet into view first.
        if (list.ContainerFromIndex(index) is null && !retried && index >= 0 && index < list.ItemCount)
        {
            list.ScrollIntoView(index);
            Dispatcher.UIThread.Post(() => ScrollTo(viewer, list, index, retried: true), DispatcherPriority.Background);
            return;
        }

        if (list.ContainerFromIndex(index) is not { } container || viewer.Content is not Visual content) return;
        if (container.TranslatePoint(new Point(0, 0), content) is not { } point) return;
        viewer.Offset = new Vector(viewer.Offset.X, Math.Max(0, point.Y - 4));
    }
}

/// <summary>
/// The three Add image series items, defined once and used in two menus: the Data menu (band under the Tests tab) and the
/// Images tab's Add image series button. A MenuItem belongs to one menu, so each menu gets its own items from this one list.
/// </summary>
internal static class ImageSeriesMenu
{
    private const string Tip = "Save anonymised phantom images and link them to this test";

    /// <summary>Label, icon, which command, its parameter and the tooltip of each item, in menu order.</summary>
    private static readonly (string Header, LucideIconKind Icon, bool FromLibrary, string? Parameter, string Tip)[] Entries =
    [
        ("Add image series from DICOM files or a ZIP…", LucideIconKind.ImagePlus, false, "files", Tip),
        ("Add image series from a folder…", LucideIconKind.FolderOpen, false, "folder", Tip),
        ("Add image series from the unit library…", LucideIconKind.Layers, true, null, "Link a test series already saved to this unit"),
    ];

    /// <summary>Appends the three items to a menu and returns them.</summary>
    public static List<MenuItem> AddTo(MenuFlyout menu)
    {
        var items = Entries.Select(e =>
        {
            var icon = new LucideIcon { Kind = e.Icon };
            icon.Bind(LucideIcon.SizeProperty, icon.GetResourceObservable("IconSizeSm"));
            var item = new MenuItem { Header = e.Header, Icon = icon, CommandParameter = e.Parameter, Tag = e.FromLibrary, IsVisible = false };
            Avalonia.Controls.ToolTip.SetTip(item, e.Tip);
            return item;
        }).ToList();
        foreach (var item in items) menu.Items.Add(item);
        return items;
    }

    /// <summary>The same command and visibility as the old XAML items: shown when images can be linked (CanLinkImages).</summary>
    public static void Bind(MenuItem item, TestSessionEditorViewModel? vm)
    {
        item.Command = vm is null ? null : item.Tag is true ? vm.AddFromUnitLibraryCommand : vm.AddImageSeriesCommand;
        item.IsVisible = vm?.CanLinkImages == true;
    }
}
