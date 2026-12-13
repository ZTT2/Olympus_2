using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Daily QC page (<see cref="DailyQcViewModel"/>). Enter in a value box records the row; the cursor then goes to the next
/// value box in list order (DQC-02), and Start today's checks puts it in the first one.
/// </summary>
public partial class DailyQcView : UserControl
{
    private DailyQcViewModel? _page;

    public DailyQcView()
    {
        InitializeComponent();
    }

    /// <summary>On a narrow page the header's Large keypad and View last 4 weeks show their icons only (as on Sim Med).</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        HeaderActions.Classes.Set("Compact", e.NewSize.Width > 0 && e.NewSize.Width < SimMedView.CompactBelowWidth);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Watch(DataContext as DailyQcViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(DataContext as DailyQcViewModel);
    }

    private void Watch(DailyQcViewModel? page)
    {
        if (_page is not null) _page.FocusRequested -= OnFocusRequested;
        _page = page;
        if (_page is not null) _page.FocusRequested += OnFocusRequested;
    }

    /// <summary>QC.18: Enter in the scan box reads the scanned label.</summary>
    private void OnScanKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || _page is null) return;
        e.Handled = true;
        _page.ScanCommand.Execute(null);
    }

    /// <summary>QC.18: the large keypad types into the value box that has the cursor.</summary>
    private void OnValueGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: DailyQcRow row }) _page?.UseRow(row);
    }

    private void OnValueKeyDown(object? sender, KeyEventArgs e)
    {
        // QC.16: Ctrl+D copies the last value into the box ("same as last time"); Enter then records it.
        if (e.Key == Key.D && e.KeyModifiers == KeyModifiers.Control && sender is TextBox { DataContext: DailyQcRow last } box)
        {
            e.Handled = true;
            if (last.QuickFill()) box.CaretIndex = box.Text?.Length ?? 0;
            return;
        }

        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None) return;
        if (sender is TextBox { DataContext: DailyQcRow row } && _page is not null)
        {
            e.Handled = true;
            _page.RecordCommand.Execute(row);
        }
    }

    /// <summary>
    /// Puts the cursor in the first value box after <paramref name="after"/>'s row (or the first box), once layout has caught
    /// up with the row that just changed (its box may have gone).
    /// </summary>
    private void OnFocusRequested(DailyQcRow? after) => Dispatcher.UIThread.Post(() =>
    {
        TodayTab.IsSelected = true;
        var boxes = TodayList.GetVisualDescendants().OfType<TextBox>().Where(b => b.Classes.Contains("QcValue")).ToList();
        var start = after is null ? 0 : boxes.FindIndex(b => ReferenceEquals(b.DataContext, after)) + 1;
        if (start == 0 && after is not null)
        {
            // The recorded row's box is gone: start after the last box of the rows before it.
            var rows = _page?.Groups.SelectMany(g => g.Rows).ToList() ?? [];
            var index = rows.IndexOf(after);
            start = boxes.FindIndex(b => b.DataContext is DailyQcRow r && rows.IndexOf(r) > index);
            if (start < 0) return;
        }

        var next = boxes.Skip(start).FirstOrDefault(b => b.IsEffectivelyVisible);
        if (next is null) return;
        next.Focus();
        next.BringIntoView();
    }, DispatcherPriority.Background);
}
