using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;

namespace Olympus_2.ViewModels;

/// <summary>One unit read again after a write to one of its checks (QC-08): its standing and its records in the grid's range.</summary>
internal sealed record QcUnitRead(QcUnitData Data, List<QcRecord> Records);

// Recording and reviewing without re-reading the site (QC-08, DQC-03). The write runs off the UI thread; then only the unit
// written to is read again (three queries for one unit) and folded into the site read in memory: its row's counts, its grid
// rows, its tile and mark, the totals and the selected check's row are updated in place, so the value box keeps the focus
// and nothing else is rebuilt. F5 (LoadUnits) still reads the whole site.
public partial class QualityControlViewModel
{
    /// <summary>The checks being written now: Enter pressed twice records once.</summary>
    private readonly HashSet<int> _writing = new();

    /// <summary>The band's totals and the summary line, from the unit rows.</summary>
    private void ApplySiteTotals()
    {
        SiteDue = Units.Sum(u => u.Due);
        SiteMissed = Units.Sum(u => u.Missed);
        SiteFailed = Units.Sum(u => u.Failed);
        SiteSummary = $"{SiteDue} due today · {SiteMissed} missed · {SiteFailed} {Words.OutOfLimit.ToLowerInvariant()}";
    }

    /// <summary>A unit's standing as the page shows it: its items and how many are due, missed and out of limit (Q18).</summary>
    internal static QcUnitData UnitData(Units unit, List<QcDueItem> items, ILookup<int, QcRecord> byCheck, DateTime day) =>
        new(unit, items, items.Count(i => i.State == QcDueState.Due), items.Count(i => i.State == QcDueState.Missed),
            items.Count(i => QcStanding.IsOutOfLimit(i, byCheck[i.Check.Id ?? 0], day)));

    /// <summary>One unit read as <see cref="ReadUnits"/> reads each unit of the site (off the UI thread).</summary>
    internal static QcUnitRead ReadUnit(Units unit, DateTime today)
    {
        var day = today.Date;
        var id = unit.id ?? 0;
        var from = QcDayGrid.FirstDay(day, QcDayGrid.FourWeeks);
        var to = from.AddDays(QcDayGrid.FourWeeks);
        var standing = QualityControl.StandingFor(new[] { id }, day, from);
        var data = UnitData(unit, standing.Items[id], standing.Records.ToLookup(r => r.CheckId), day);
        return new QcUnitRead(data, standing.Records.Where(r => r.UnitId == id && r.Performed.Date >= from && r.Performed.Date < to).ToList());
    }

    /// <summary>
    /// Reads one unit again and shows it (after Record, Mark Reviewed or Reject). Another day, or a unit the page no longer
    /// shows, reads the whole site instead.
    /// </summary>
    internal Task RefreshUnitAsync(int unitId)
    {
        if (_site is not { } site || site.Today != DateTime.Today.Date || Units.FirstOrDefault(u => u.Unit.id == unitId) is not { } row)
        {
            LoadUnits();
            return Task.CompletedTask;
        }

        return Loading.RunHeavy("the unit's QC", () => ReadUnit(row.Unit, site.Today), ApplyUnitRead);
    }

    /// <summary>Folds a unit read into the site read and updates what shows it, in place.</summary>
    internal void ApplyUnitRead(QcUnitRead read)
    {
        if (_site is not { } site || read.Data.Unit.id is not { } id || Units.FirstOrDefault(u => u.Unit.id == id) is not { } row) return;
        var units = site.Units.Select(u => u.Unit.id == id ? read.Data with { Unit = u.Unit } : u).ToList();
        var records = site.Records.Where(r => r.UnitId != id).Concat(read.Records).OrderBy(r => r.Performed).ThenBy(r => r.Id).ToList();
        TakeSiteRead(new QcSiteData(site.Today, units, records));
        row.SetCounts(read.Data.Due, read.Data.Missed, read.Data.Failed);
        ApplySiteTotals();
        ReplaceGridUnit(row, site.Today);
        RebuildOverview();   // in memory: the rings, the calendar and the tiles (updated in place, the layout is unchanged)
        UpdateChecks(id);
    }

    /// <summary>Rebuilds the day grid's rows of one unit (the other units' rows are left as they are).</summary>
    private void ReplaceGridUnit(QcUnitRow row, DateTime today)
    {
        var index = GridUnits.ToList().FindIndex(u => u.Unit.Unit.id == row.Unit.id);
        if (index < 0) return;
        var single = SelectedUnitChoice?.Unit?.Unit.id;
        var days = single is null ? QcDayGrid.TwoWeeks : QcDayGrid.FourWeeks;
        GridUnits[index] = BuildGridUnit(row, today, days, showsBar: single is null);
        if (single == row.Unit.id) ShownUnit = GridUnits[index];
        MarkGridSelection();
    }

    /// <summary>
    /// The selected unit's check rows take their new standing in place (the selection, the value boxes and the focus stay),
    /// and the selected check's history is read again. A checklist that changed shape is loaded again.
    /// </summary>
    private void UpdateChecks(int unitId)
    {
        if (SelectedUnit?.Unit.id != unitId || !_unitItems.TryGetValue(unitId, out var items)) return;
        if (!Checks.Select(c => c.Check.Id).SequenceEqual(items.Select(i => i.Check.Id)))
        {
            _applyingSiteRead = true;
            try
            {
                _checksUnitId = null;   // a fresh load of the same unit
                LoadChecks();
            }
            finally
            {
                _applyingSiteRead = false;
            }

            return;
        }

        foreach (var (check, item) in Checks.Zip(items))
            check.Update(item with { Check = item.Check.Copy() }, IsOutOfLimitNow(item));
        UnitSummary = $"{Checks.Count.Plural("check")} · {SelectedUnit?.StatusText}";
        OnPropertyChanged(nameof(CanFillFromWaterScan));
        OnPropertyChanged(nameof(CanRecordDue));
        LoadHistory();
    }

    /// <summary>The value typed in a row: a number, or nothing for a check that is not judged. False (with a message) otherwise.</summary>
    internal static bool TryValueOf(QcCheckRow row, out double? value, out string? problem)
    {
        value = null;
        problem = null;
        if (!string.IsNullOrWhiteSpace(row.Value))
        {
            if (!DoseWorksheet.TryNumber(row.Value.Trim(), out var v))
            {
                problem = $"'{row.Value}' is not a number.";
                return false;
            }

            value = v;
            return true;
        }

        if (!row.Check.HasLimits) return true;
        problem = $"Enter the value for {row.Name} ({row.LimitText}).";
        return false;
    }

    /// <summary>Records a check for today with the value typed in its row (Enter or Record).</summary>
    internal void RecordCheck(QcCheckRow row) => _ = RecordCheckAsync(row);

    /// <summary>
    /// Writes the record off the UI thread, then reads only its unit again (QC-08). True when it was recorded. The row's box
    /// is emptied and the row shows its new standing; the focus stays where it is.
    /// </summary>
    internal async Task<bool> RecordCheckAsync(QcCheckRow row)
    {
        if (!CanRecord || row.Check.Id is not { } id) return false;
        if (!TryValueOf(row, out var value, out var problem))
        {
            NotifyUser("QC", problem!, false);
            return false;
        }

        if (!_writing.Add(id)) return false;
        QcRecord? record = null;
        try
        {
            var by = row.DoneBy.NullIfBlank() ?? GlobalConfig.currentUser?.DisplayName;
            // QC.07: a value recorded after today's failed one is its repeat, noted with the reason.
            var repeatNote = row.IsRepeat ? QcRepeats.Note(row.RepeatReason) : null;
            if (!await TryAsync("QC", async () => record = await Loader.Heavy(() => QualityControl.Record(id, DateTime.Today, value, by, repeatNote)),
                    failure: "Could not record the check.")) return false;
        }
        finally
        {
            _writing.Remove(id);
        }

        LinkWaterScan(id, record!.Id);
        row.Value = null;
        row.RepeatReason = null;
        var outOfLimit = record.Status == QualityControl.Fail;
        var review = record.IsAwaitingReview ? " It waits for your medical physicist's review." : string.Empty;
        NotifyUser("QC", outOfLimit
            ? $"{row.Name}: {value} is outside {row.LimitText}. Recorded as {Words.OutOfLimit.ToLowerInvariant()}.{review}"
            : $"{row.Name} recorded.{review}", !outOfLimit);
        await RefreshUnitAsync(record.UnitId);
        return true;
    }
}
