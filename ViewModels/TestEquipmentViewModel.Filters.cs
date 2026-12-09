using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// Test Equipment's filter bar (S2, TEQ-02, TEQ-06): search, the calibration chips (Expired, Due in 30 days, Checked out,
// Check sources, Retired) with their counts, and the Instruments / Kits / Bookings view switch (TEQ-10). Every instrument is
// read once, retired ones too, and filtered in memory; the bar waits for typing to pause (200 ms) before it filters.
public partial class TestEquipmentViewModel
{
    // Filter chip keys (saved views store them).
    public const string ExpiredKey = "Expired", DueSoonKey = "DueSoon", CheckedOutKey = "CheckedOut", CheckSourcesKey = "CheckSources",
        RetiredKey = "Retired";

    // The view switch (TEQ-10).
    public const string InstrumentsMode = "Instruments", KitsMode = "Kits", BookingsMode = "Bookings";

    /// <summary>The filter bar: search, the chips, and the view switch.</summary>
    public FilterBarState Filters { get; } = new();

    private void InitFilters()
    {
        Filters.AddToggle(ExpiredKey, "Expired", FilterChip.Bad);
        Filters.AddToggle(DueSoonKey, $"Due in {TestInstrument.DueSoonDays} days", FilterChip.Warn);
        Filters.AddToggle(CheckedOutKey, "Checked out");
        Filters.AddToggle(CheckSourcesKey, "Check sources");
        Filters.AddToggle(RetiredKey, "Retired");
        Filters.SetViewModes(InstrumentsMode, KitsMode, BookingsMode);
        Filters.Changed += (_, _) => BuildGroups();
        Filters.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(FilterBarState.ViewMode)) return;
            OnPropertyChanged(nameof(IsInstrumentsView));
            OnPropertyChanged(nameof(IsKitsView));
            OnPropertyChanged(nameof(IsBookingsView));
            OnPropertyChanged(nameof(HeaderPrimaryText));
            OnPropertyChanged(nameof(HeaderPrimaryCommand));
            RefreshOtherViews();
        };
    }

    /// <summary>The Instruments view (the list and the detail pane) is shown.</summary>
    public bool IsInstrumentsView => Filters.ViewMode is null or InstrumentsMode;

    /// <summary>The Kits view (kits with their readiness, TEQ-10) is shown.</summary>
    public bool IsKitsView => Filters.ViewMode == KitsMode;

    /// <summary>The Bookings view (the next two weeks across instruments, TEQ-10) is shown.</summary>
    public bool IsBookingsView => Filters.ViewMode == BookingsMode;

    /// <summary>
    /// True when the instrument passes the filters: the search (name, type, make / model, serial number), Expired and Due in 30
    /// days (either, when both are on), Checked out, Check sources; retired instruments only with Retired on, and then only them.
    /// </summary>
    public bool Keep(TestInstrument instrument, FilterQuery query, DateTime today)
    {
        if (!query.Matches(instrument.Name, TypeText(instrument), instrument.MakeModel, instrument.SerialNumber)) return false;
        if (query.IsOn(RetiredKey) != instrument.IsRetired) return false;
        var expired = query.IsOn(ExpiredKey);
        var dueSoon = query.IsOn(DueSoonKey);
        if (expired || dueSoon)
        {
            var state = instrument.StateOn(today);
            if (!(expired && state == CalibrationState.Expired) && !(dueSoon && state == CalibrationState.DueSoon)) return false;
        }

        if (query.IsOn(CheckedOutKey) && (instrument.Id is not { } id || InstrumentBookings.CheckoutOf(_bookings, id) is null)) return false;
        if (query.IsOn(CheckSourcesKey) && !instrument.IsCheckSource) return false;
        return true;
    }

    /// <summary>The chips' counts, among the instruments in use (retired: how many are retired).</summary>
    private void UpdateChipCounts()
    {
        var today = DateTime.Today;
        var active = Items.Where(i => !i.IsRetired).ToList();
        SetCount(ExpiredKey, active.Count(i => i.StateOn(today) == CalibrationState.Expired));
        SetCount(DueSoonKey, active.Count(i => i.StateOn(today) == CalibrationState.DueSoon));
        SetCount(CheckedOutKey, active.Count(i => i.Id is { } id && InstrumentBookings.CheckoutOf(_bookings, id) is not null));
        SetCount(CheckSourcesKey, active.Count(i => i.IsCheckSource));
        SetCount(RetiredKey, Items.Count - active.Count);
    }

    private void SetCount(string key, int count)
    {
        if (Filters.Chip(key) is { } chip) chip.Count = count;
    }

    /// <summary>
    /// Builds the rows from the instruments the filters keep, keeping the selection when it is still shown. The list is a few
    /// hundred rows at most, so it is filtered here; the bar's debounce keeps typing from rebuilding it on each key.
    /// </summary>
    private void BuildGroups()
    {
        var selected = Selected;
        var query = Filters.Query;
        var today = DateTime.Today;
        var kept = Items.Where(i => Keep(i, query, today)).ToList();
        Groups.ReplaceAll(GroupedRows.Build(kept, i => i.Name, i => i.Category, order: TestInstrument.Categories));
        Source.ExpandAll();
        var inUse = Items.Count(i => !i.IsRetired);
        Filters.ResultText = Items.Count == 0 ? null : $"{kept.Count} of {inUse.Plural("instrument")}";
        OnPropertyChanged(nameof(NoMatches));
        if (selected is null) return;
        // Rebuilding the rows clears the grid's selection: put it back when the instrument is still shown.
        if (kept.Any(i => i.Id == selected.Id)) Select(selected);
        else Selected = null;
    }

    /// <summary>Instruments are recorded, and the filters hide them all (the empty state: Clear all).</summary>
    public bool NoMatches => Items.Count > 0 && Groups.Count == 0;

    // ------------------------------------------------------------------ row-end actions (S3, TEQ-03)

    /// <summary>
    /// The row-end actions of an instrument row: Record Calibration and a ⋯ menu (Check Out or Return, Book…, Edit, QR Label…).
    /// The view shows them on the hovered and the selected row only (class <c>RowAction</c>).
    /// </summary>
    private Control RowActionsCell(TestInstrument instrument)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (!CanEdit || instrument.IsRetired) return panel;

        var record = new Button
        {
            Classes = { "Ghost", "IconButton", "RowAction" },
            Content = new LucideIcon { Kind = LucideIconKind.ClipboardCheck },
            Command = new RelayCommand(() => RunOn(instrument, RecordCalibrationCommand))
        };
        ToolTip.SetTip(record, "Record Calibration");
        panel.Children.Add(record);

        var checkedOut = instrument.Id is { } id && InstrumentBookings.CheckoutOf(_bookings, id) is not null;
        var more = new Button
        {
            Classes = { "Ghost", "IconButton", "RowAction" },
            Content = new LucideIcon { Kind = LucideIconKind.Ellipsis },
            Flyout = new MenuFlyout
            {
                Items =
                {
                    new MenuItem { Header = checkedOut ? "Return" : "Check Out", Command = new RelayCommand(() => RunOn(instrument, ToggleCheckoutCommand)) },
                    new MenuItem { Header = "Book…", Command = new RelayCommand(() => RunOn(instrument, BookCommand)) },
                    new MenuItem { Header = "Edit", InputGesture = new Avalonia.Input.KeyGesture(Avalonia.Input.Key.F2), Command = new RelayCommand(() => RunOn(instrument, EditCommand)) }
                }
            }
        };
        ToolTip.SetTip(more, "More actions");
        panel.Children.Add(more);
        return panel;
    }

    /// <summary>Selects the row's instrument, then runs the command on it (a row-end action).</summary>
    private void RunOn(TestInstrument instrument, System.Windows.Input.ICommand command)
    {
        if (Selected?.Id != instrument.Id) Select(Items.FirstOrDefault(i => i.Id == instrument.Id) ?? instrument);
        if (command.CanExecute(null)) command.Execute(null);
    }
}
