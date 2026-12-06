using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The QC page: the site cards, then the open site's floor plan. A room opens its unit in the details bar under its row;
/// Escape (or the bar's Close) folds it when no dialog, drop-down or text box has the key. The tiles per row follow the
/// width of the plan.
/// </summary>
public partial class QualityControlView : UserControl
{
    private QualityControlViewModel? _page;
    private TopLevel? _top;

    public QualityControlView()
    {
        InitializeComponent();
        PlanScroll.SizeChanged += (_, e) => FitTiles(e.NewSize.Width);
    }

    // Escape is heard on the window, not on the page: after a click on a tile the keyboard focus can be anywhere, the
    // sidebar included, and the key would never pass through the page.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        // Handled events too: the shell marks Escape handled on its way up even when nothing used it.
        _top?.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _top?.RemoveHandler(KeyDownEvent, OnKeyDown);
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>A unit is open in the details bar.</summary>
    public bool IsSingleUnitLayout => _page?.IsSingleUnit == true;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_page is not null) _page.PropertyChanged -= OnPagePropertyChanged;
        _page = DataContext as QualityControlViewModel;
        if (_page is not null) _page.PropertyChanged += OnPagePropertyChanged;
        _openUnit = OpenUnitId;
        FitTiles(PlanScroll.Bounds.Width);
    }

    /// <summary>The unit in the details bar as last seen, to tell an opened, switched or closed bar from a reload.</summary>
    private int? _openUnit;

    private int? OpenUnitId => _page?.SelectedUnitChoice?.Unit?.Unit.id;

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(QualityControlViewModel.SelectedUnitChoice)) return;
        var open = OpenUnitId;
        if (open == _openUnit) return;   // a reload picks the same unit again: the bar stays as it is
        var closed = _openUnit;
        _openUnit = open;
        // The rows are rebuilt after this notification: once they are laid out, a new bar takes the focus (so Escape and
        // Tab start from it), and a closed bar hands it back to its room's tile.
        if (open is not null) Dispatcher.UIThread.Post(FocusDetailBar, DispatcherPriority.Loaded);
        else if (closed is { } unit) Dispatcher.UIThread.Post(() => FocusTile(unit), DispatcherPriority.Loaded);
    }

    private void FocusTile(int unitId) =>
        PlanScroll.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && (b.DataContext as QcRoomTile)?.UnitId == unitId)?.Focus();

    private void FocusDetailBar()
    {
        var bar = PlanScroll.GetVisualDescendants().OfType<QcUnitDetailBar>().FirstOrDefault(b => b.IsEffectivelyVisible);
        if (bar is null) return;
        // The room's row (its tiles, then the bar) goes to the top of the page, so the room stays in sight over its bar.
        var row = bar.FindAncestorOfType<ContentControl>()?.Parent as Control ?? bar;
        if (row.TranslatePoint(new Point(0, 0), PlanScroll) is { } top)
        {
            var gap = this.TryFindResource("SpaceSm", ActualThemeVariant, out var g) && g is double s ? s : 8;
            PlanScroll.Offset = new Vector(0, Math.Max(0, PlanScroll.Offset.Y + top.Y - gap));
        }

        bar.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "CloseUnitButton")?.Focus();
    }

    /// <summary>As many tiles per row as fit the plan at their minimum width (at least one).</summary>
    private void FitTiles(double width)
    {
        if (_page is null || width <= 0) return;
        var min = this.TryFindResource("QcRoomTileMinWidth", ActualThemeVariant, out var value) && value is double d ? d : 220;
        var gap = this.TryFindResource("SpaceMd", ActualThemeVariant, out var g) && g is double s ? s : 12;
        _page.TileColumns = Math.Max(1, (int)((width + gap) / (min + gap)));
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
        // Only a bar that is shown: All Sites keeps the unit open behind the cards.
        if (!IsEffectivelyVisible || _page is not { IsSingleUnit: true, IsSiteOpen: true } page) return;
        // Escape belongs first to whatever is using it: an open drop-down, a text box (the search box closes its list with
        // it), or a dialog, which always holds the focus while it is open.
        var source = e.Source as Visual;
        if (source is ComboBox { IsDropDownOpen: true } || source?.FindAncestorOfType<ComboBox>() is { IsDropDownOpen: true }) return;
        if (source is TextBox || source?.FindAncestorOfType<TextBox>() is not null) return;
        // The page's own dialog layer counts too: a key whose source has already left the closing dialog must not also leave this view.
        if (DialogLayer.IsDialogActive(source)) return;
        page.ShowAllUnitsCommand.Execute(null);
        e.Handled = true;
    }
}
