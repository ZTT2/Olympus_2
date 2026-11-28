using System;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the lazily read unit tabs (Reports, Shielding Designs, Components, Service Log) share: which unit is selected,
/// whether its rows have been read since, and the read itself. The page calls <see cref="SetUnit"/> when the selected unit
/// changes and <see cref="Load"/> or <see cref="EnsureLoaded"/> while the tab is shown. Each tab keeps its own rows, count,
/// selection and <c>UnitSelected</c> (each raises its own empty-state property), and says how to read and show its rows.
/// </summary>
/// <typeparam name="TData">What one read returns (read off the UI thread, shown on it).</typeparam>
public abstract class UnitTabViewModel<TData> : ViewModelBase
{
    private readonly string _what;
    private readonly Action<string, string, bool> _notify;

    /// <summary>The unit the rows were last loaded for.</summary>
    private int? _loadedUnitId;

    /// <param name="what">The read's name in the load state ("the reports" …).</param>
    protected UnitTabViewModel(string what, DialogManager dialog, bool readOnly, Action<string, string, bool> notify)
    {
        _what = what;
        Dialog = dialog;
        _notify = notify;
        IsReadOnly = readOnly;
    }

    protected DialogManager Dialog { get; }

    /// <summary>The selected unit; null for none.</summary>
    protected Units? Unit { get; private set; }

    /// <summary>The tab has no toasts of its own: they go to the page that hosts it.</summary>
    protected override void NotifyUser(string title, string message, bool success = true) => _notify(title, message, success);

    public bool IsReadOnly { get; }

    /// <summary>True once the rows of the selected unit have been read since it was selected.</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>Sets the tab's own <c>UnitSelected</c> property.</summary>
    protected abstract void ShowUnitSelected(bool selected);

    /// <summary>Runs after the unit is stored and before another unit's rows are dropped (Components works out its catalogue here).</summary>
    protected virtual void OnUnitSet(Units? unit)
    {
    }

    /// <summary>Empties the rows, the count and the selection.</summary>
    protected abstract void ClearRows();

    /// <summary>The read for <paramref name="unitId"/>, or null when there is nothing to read.</summary>
    protected abstract Func<TData>? ReadFor(int unitId);

    /// <summary>Shows what the read returned: the rows and the count, with nothing selected.</summary>
    protected abstract void ShowRows(TData data);

    /// <summary>
    /// Shows <paramref name="unit"/> (null for none) without reading its rows yet; they are read by <see cref="Load"/> or
    /// <see cref="EnsureLoaded"/>. Another unit's rows never stay on screen.
    /// </summary>
    public void SetUnit(Units? unit)
    {
        Unit = unit;
        ShowUnitSelected(unit is not null);
        IsLoaded = false;
        OnUnitSet(unit);
        var unitId = unit?.id;
        if (_loadedUnitId != unitId)
        {
            _loadedUnitId = unitId;   // the rows of another unit must never stay on screen
            ClearRows();
            Loading.Forget(_what);    // a failed load of the unit no longer selected is dropped
        }

        if (unitId is null) Loading.Forget(_what);
    }

    /// <summary>Shows <paramref name="unit"/> and reads its rows now.</summary>
    public void Load(Units? unit)
    {
        SetUnit(unit);
        Read();
    }

    /// <summary>Reads the selected unit's rows unless they have been read since it was selected.</summary>
    public void EnsureLoaded()
    {
        if (!IsLoaded) Read();
    }

    private void Read()
    {
        if (_loadedUnitId is not { } id || ReadFor(id) is not { } read) return;
        _ = Loading.Run(_what, read, data =>
        {
            ShowRows(data);
            IsLoaded = true;
        });
    }
}
