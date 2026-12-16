using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;

namespace Olympus_2.ViewModels;

/// <summary>
/// Record due checks (QC-04): a side sheet for one unit listing every check due or missed today, each with its limits, a
/// value box and a live Pass or Fail pill. Enter records the row (and the view moves to the next box); Record all
/// (Ctrl+Enter) records every row with a value in one pass. The rows are the page's own check rows, so the water scan fill
/// and the in-place update after a record (QC-08) work here as on the detail pane.
/// </summary>
public sealed partial class QcDueSheetViewModel : ViewModelBase
{
    private readonly QualityControlViewModel _page;

    public QcDueSheetViewModel(QualityControlViewModel page, QcUnitRow unit, IReadOnlyList<QcCheckRow> rows)
    {
        _page = page;
        Unit = unit;
        Rows = rows;
        foreach (var row in rows) row.PropertyChanged += OnRowChanged;
    }

    /// <summary>The sheet the editor is shown in; Record all and Cancel close it.</summary>
    public SideSheetState<QcDueSheetViewModel>? Sheet { get; init; }

    /// <summary>The page, for the water scan fill in the sheet.</summary>
    public QualityControlViewModel Page => _page;

    public QcUnitRow Unit { get; }

    /// <summary>The unit's checks due or missed today, in checklist order.</summary>
    public IReadOnlyList<QcCheckRow> Rows { get; }

    public bool HasRows => Rows.Count > 0;

    /// <summary>The sheet's lead: the unit in one line.</summary>
    public string Lead => Unit.Line;

    /// <summary>"3 of 5 recorded": how far the pass has got.</summary>
    public string Progress => $"{Rows.Count(r => r.IsDone)} of {Rows.Count} recorded";

    /// <summary>Why Record all did nothing, or what part of it failed (the sheet's footer status).</summary>
    [ObservableProperty] private string? _message;

    /// <summary>A value is typed and not recorded yet: closing the sheet asks first.</summary>
    public bool IsDirty => Rows.Any(r => !r.IsDone && !string.IsNullOrWhiteSpace(r.Value));

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(Progress));
        if (e.PropertyName == nameof(QcCheckRow.Value)) Message = null;
    }

    /// <summary>Stops listening to the page's rows (the sheet closed).</summary>
    internal void Detach()
    {
        foreach (var row in Rows) row.PropertyChanged -= OnRowChanged;
    }

    /// <summary>Record all (Ctrl+Enter): every row with a value, written in one pass off the UI thread.</summary>
    [RelayCommand]
    private Task RecordAll() => _page.RecordAllAsync(this);

    [RelayCommand]
    private void Cancel() => Sheet?.Close(saved: false);
}

// The page side of Record due checks (QC-04).
public partial class QualityControlViewModel
{
    /// <summary>The Record due checks side sheet.</summary>
    public SideSheetState<QcDueSheetViewModel> DueSheet { get; } = new();

    /// <summary>The selected unit has a check due or missed today (Record due checks is offered).</summary>
    public bool CanRecordDue => CanRecord && Checks.Any(c => c.IsDue || c.IsMissed);

    /// <summary>Opens Record due checks for the selected unit, with its checks due or missed today.</summary>
    [RelayCommand]
    private void OpenRecordDue()
    {
        if (!CanRecordDue || SelectedUnit is not { } unit) return;
        CheckSheet.Close(saved: false);   // one sheet at a time
        DueSheet.Close(saved: false);
        DueSheet.Open(new QcDueSheetViewModel(this, unit, Checks.Where(c => c.IsDue || c.IsMissed).ToList()) { Sheet = DueSheet },
            (editor, _) => editor.Detach());
    }

    /// <summary>
    /// Records every row of the sheet that has a value: all are checked first (a row that is not a number stops the pass
    /// before anything is written), then written off the UI thread, then the unit is read again once (QC-08). A write that
    /// fails part way keeps the sheet open and says how many were recorded.
    /// </summary>
    internal async Task RecordAllAsync(QcDueSheetViewModel sheet)
    {
        if (!CanRecord) return;
        var rows = sheet.Rows.Where(r => !r.IsDone && !string.IsNullOrWhiteSpace(r.Value) && r.Check.Id is not null).ToList();
        if (rows.Count == 0)
        {
            sheet.Message = "Type a value in at least one row.";
            return;
        }

        var values = new List<(QcCheckRow Row, int Id, double? Value)>();
        foreach (var row in rows)
        {
            if (!TryValueOf(row, out var value, out var problem))
            {
                sheet.Message = problem;
                return;
            }

            values.Add((row, row.Check.Id!.Value, value));
        }

        var by = GlobalConfig.currentUser?.DisplayName;
        var written = new List<(QcCheckRow Row, QcRecord Record)>();
        var failure = await AttemptAsync(() => Loader.Heavy(() =>
        {
            foreach (var (row, id, value) in values) written.Add((row, QualityControl.Record(id, DateTime.Today, value, row.DoneBy.NullIfBlank() ?? by)));
            return written.Count;
        }), "Could not record the checks.");

        foreach (var (row, record) in written)
        {
            LinkWaterScan(record.CheckId, record.Id);
            row.Value = null;
        }

        var failed = written.Count(w => w.Record.Status == QualityControl.Fail);
        if (written.Count > 0 && sheet.Unit.Unit.id is { } unitId) await RefreshUnitAsync(unitId);
        if (failure is not null)
        {
            sheet.Message = written.Count == 0 ? failure : $"{written.Count.Plural("check")} recorded, then: {failure}";
            return;
        }

        var review = written.Any(w => w.Record.IsAwaitingReview) ? " They wait for your medical physicist's review." : string.Empty;
        NotifyUser("QC", $"{written.Count.Plural("check")} recorded" + (failed > 0 ? $" · {failed} {Words.OutOfLimit.ToLowerInvariant()}." : ".") + review,
            failed == 0);
        sheet.Sheet?.Close(saved: true);
    }
}
