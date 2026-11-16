using System;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Views.Simulation;

/// <summary>
/// The study screen of the Simulation page (see <see cref="StudyScreenViewModel"/>). It shows the workspace's view
/// (picked by the <see cref="ViewLocator"/>) in the WorkspaceSlot and moves its one <see cref="DicomViewerView"/> into
/// that view's <c>ViewerSlot</c> on every switch (plan §3.0): the viewer is never created again, because it subscribes to
/// its view model in code-behind; its <c>DataContext</c> is set explicitly (it would otherwise inherit the workspace's);
/// it leaves the old slot before it joins the new one, with its side-panel window kept open across the move.
/// </summary>
public partial class StudyScreenView : UserControl
{
    /// <summary>The name of the element of every workspace view that holds the viewer (a <see cref="Decorator"/>).</summary>
    public const string ViewerSlotName = "ViewerSlot";

    private readonly ViewLocator _locator = new();
    private StudyScreenViewModel? _vm;

    public StudyScreenView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
        if (WorkspaceButton.Flyout is { } flyout) flyout.Opened += (_, _) => _vm?.DismissLayoutHintCommand.Execute(null);
        RenameBox.LostFocus += (_, _) => _vm?.CommitRenameCommand.Execute(null);
    }

    /// <summary>The one viewer view of the study on screen (null before a study is shown).</summary>
    internal DicomViewerView? ViewerView { get; private set; }

    /// <summary>The workspace view on screen (null before a study is shown).</summary>
    internal Control? WorkspaceView => WorkspaceSlot.Child;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ReferenceEquals(_vm, DataContext)) return;
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelPropertyChanged;
        DetachViewer();
        WorkspaceSlot.Child = null;
        _vm = DataContext as StudyScreenViewModel;
        // A new study has a new viewer view model: its own view, made once and moved from slot to slot.
        ViewerView = _vm is null ? null : new DicomViewerView { DataContext = _vm.Viewer };
        if (_vm is null) return;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        ShowWorkspace();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StudyScreenViewModel.IsRenaming) && _vm is { IsRenaming: true })
        {
            // Rename (⋯): the name's text box takes the focus with its text selected.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                RenameBox.Focus();
                RenameBox.SelectAll();
            });
            return;
        }
        if (e.PropertyName != nameof(StudyScreenViewModel.Workspace)) return;
        WorkspaceButton.Flyout?.Hide();
        ShowWorkspace();
    }

    /// <summary>Puts the workspace's view in the WorkspaceSlot and the viewer in its ViewerSlot.</summary>
    private void ShowWorkspace()
    {
        if (_vm is null || ViewerView is null) return;
        DetachViewer();
        // The old workspace view lets go of the study screen's view model, so nothing of it stays subscribed.
        if (WorkspaceSlot.Child is { } old)
        {
            WorkspaceSlot.Child = null;
            old.DataContext = null;
        }
        // The chrome changes while the viewer is in no view: hiding its ribbon inside a view kept that view alive after the next move.
        _vm.ApplyViewerChrome();
        var view = _locator.Build(_vm.Workspace);
        if (view is not null) view.DataContext = _vm.Workspace;
        WorkspaceSlot.Child = view;
        if (view?.FindControl<Decorator>(ViewerSlotName) is not { } slot) return;
        slot.Child = ViewerView;
        ViewerView.KeepSidePanelWindowOnDetach = false;
    }

    /// <summary>
    /// Takes the viewer out of its slot (it may join only one parent), keeping its side-panel window open and letting no hidden part of
    /// it hold on to the view it leaves (<see cref="DicomViewerView.MoveOutOf"/>).
    /// </summary>
    private void DetachViewer()
    {
        if (ViewerView?.Parent is not Decorator slot) return;
        ViewerView.MoveOutOf(slot);
    }

    /// <summary>Ctrl+Shift+L (⌘⇧L) opens the Workspace menu; the viewer's own keys take no modifier, so they never see it.</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.L) return;
        var command = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!command || !e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
        OpenWorkspaceMenu();
        e.Handled = true;
    }

    /// <summary>Opens the Workspace menu under its button (Ctrl+Shift+L).</summary>
    internal void OpenWorkspaceMenu() => WorkspaceButton.Flyout?.ShowAt(WorkspaceButton);
}
