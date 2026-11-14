using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The QC page. Its layout follows the Unit drop-down: every unit (the grid on the left, the selected check beside it)
/// or one unit (the grid across the page over four weeks, the selected check wide beneath it, so the trend is large).
/// Escape goes back to every unit when no dialog or drop-down has it.
/// </summary>
public partial class QualityControlView : UserControl
{
    private QualityControlViewModel? _page;

    public QualityControlView()
    {
        InitializeComponent();
        ApplyLayout(single: false);
    }

    private TopLevel? _top;

    // Escape is heard on the window, not on the page: after Open This Unit (whose button the single-unit view replaces) or a
    // click on a row, the keyboard focus can be anywhere, the sidebar included, and the key would never pass through the page.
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

    /// <summary>The layout shown: true for the single-unit view.</summary>
    public bool IsSingleUnitLayout { get; private set; }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_page is not null) _page.PropertyChanged -= OnPagePropertyChanged;
        _page = DataContext as QualityControlViewModel;
        if (_page is not null) _page.PropertyChanged += OnPagePropertyChanged;
        ApplyLayout(_page?.IsSingleUnit == true);
    }

    private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(QualityControlViewModel.IsSingleUnit)) return;
        var single = _page?.IsSingleUnit == true;
        var opened = single && !IsSingleUnitLayout;   // every reload repeats the notification: only the change counts
        ApplyLayout(single);
        // Open This Unit sits in a unit bar that the single-unit view replaces, so the keyboard would be left nowhere and
        // Escape would not reach the page: the way back takes the focus.
        if (opened) Avalonia.Threading.Dispatcher.UIThread.Post(() => AllUnitsButton.Focus());
    }

    /// <summary>Every unit: grid | detail. One unit: the grid (up to its maximum height) over the wide detail.</summary>
    private void ApplyLayout(bool single)
    {
        IsSingleUnitLayout = single;
        Body.ColumnDefinitions = new ColumnDefinitions(single ? "*" : "*,Auto");
        Body.RowDefinitions = new RowDefinitions(single ? "Auto,*" : "*");
        Grid.SetRow(DetailArea, single ? 1 : 0);
        Grid.SetColumn(DetailArea, single ? 0 : 1);
        GridArea.Classes.Set("Single", single);
        DetailArea.IsWide = single;
    }

    /// <summary>
    /// True while the page's dialog host shows a dialog. ShadUI exposes no public flag, so this reads the host's visuals
    /// (as TestSuitesView does): an open dialog turns its overlay on, a second visible border across the whole host.
    /// </summary>
    internal bool IsDialogOpen() =>
        DialogLayer.GetVisualDescendants().OfType<Border>()
            .Count(b => b.IsEffectivelyVisible && b.Bounds.Width >= DialogLayer.Bounds.Width - 1 && DialogLayer.Bounds.Width > 0) > 1;

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
        if (!IsEffectivelyVisible || _page is not { IsSingleUnit: true } page) return;
        // Escape belongs first to whatever is using it: an open drop-down, a text box (the search box closes its list with
        // it), or a dialog, which always holds the focus while it is open.
        var source = e.Source as Visual;
        if (source is ComboBox { IsDropDownOpen: true } || source?.FindAncestorOfType<ComboBox>() is { IsDropDownOpen: true }) return;
        if (source is TextBox || source?.FindAncestorOfType<TextBox>() is not null) return;
        if (source?.FindAncestorOfType<ShadUI.DialogHost>(includeSelf: true) is not null) return;
        page.ShowAllUnitsCommand.Execute(null);
        e.Handled = true;
    }
}
