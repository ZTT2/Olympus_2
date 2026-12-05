using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The Site Workspace page. Escape closes the details pane when no dialog, drop-down or text box has it.</summary>
public partial class SiteWorkspaceView : UserControl
{
    private TopLevel? _top;

    public SiteWorkspaceView()
    {
        InitializeComponent();
    }

    // Heard on the window, as on the QC page: the focus can be anywhere, and the shell marks Escape handled on its way up.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        _top?.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
        if (!IsEffectivelyVisible || DataContext is not SiteWorkspaceViewModel { HasDetail: true } page) return;
        var source = e.Source as Visual;
        if (source is ComboBox { IsDropDownOpen: true } || source?.FindAncestorOfType<ComboBox>() is { IsDropDownOpen: true }) return;
        if (source is TextBox || source?.FindAncestorOfType<TextBox>() is not null) return;
        if (DialogLayer.IsDialogActive(source)) return;
        page.CloseDetailCommand.Execute(null);
        e.Handled = true;
    }
}
