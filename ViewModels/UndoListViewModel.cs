using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One line of the Undo list: what was done, when, and its Undo.</summary>
public sealed class UndoListItem(IUndoableAction action, DateTime at)
{
    public IUndoableAction Action { get; } = action;
    public string Message => Action.Message;
    public DateTime At { get; } = at;
    public string WhenText => At.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// The Undo list in the header (SHL.12): the last changes of this sign-in that can still be taken back (the undo journal, shared
/// block #4, <see cref="UndoJournal.Capacity"/> at most), newest first, each with Undo. A toast goes in seconds; this list stays
/// until the change is undone, too late or the account signs out. Each Undo runs the owner's own undo (which audits it).
/// </summary>
public sealed partial class UndoListViewModel : ObservableObject
{
    private readonly UndoJournal _journal;
    private readonly Func<DateTime> _now;
    private readonly Dictionary<IUndoableAction, DateTime> _seen = new(ReferenceEqualityComparer.Instance);

    /// <param name="onUiThread">Runs the reload on the UI thread (default: the Avalonia dispatcher; tests run it at once).</param>
    public UndoListViewModel(UndoJournal journal, Func<DateTime>? now = null, Action<Action>? onUiThread = null)
    {
        _journal = journal;
        _now = now ?? (() => DateTime.Now);
        var post = onUiThread ?? (static reload =>
        {
            if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) reload();
            else Avalonia.Threading.Dispatcher.UIThread.Post(reload);
        });
        _journal.Changed += (_, _) => post(Reload);
        Reload();
    }

    /// <summary>The actions that can still be taken back, newest first.</summary>
    public ObservableCollection<UndoListItem> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    /// <summary>The header button's tooltip.</summary>
    public string Tip => Items.Count == 0 ? "Undo list: nothing to undo" : $"Undo list: {Items.Count} change{(Items.Count == 1 ? "" : "s")} you can undo";

    /// <summary>What the last Undo reported (a late Undo says why), or null.</summary>
    [ObservableProperty] private string? _status;

    /// <summary>Reads the journal again.</summary>
    public void Reload()
    {
        var entries = _journal.Entries;
        var now = _now();
        foreach (var gone in _seen.Keys.Where(k => !entries.Contains(k)).ToList()) _seen.Remove(gone);
        Items.Clear();
        foreach (var entry in entries)
        {
            if (!_seen.TryGetValue(entry, out var at)) _seen[entry] = at = now;
            Items.Add(new UndoListItem(entry, at));
        }
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(Tip));
    }

    [RelayCommand]
    private void Undo(UndoListItem? item)
    {
        if (item is null) return;
        try
        {
            Status = _journal.Undo(item.Action) ? "Undone: " + item.Message : item.Action.TooLateMessage;
        }
        catch (InvalidOperationException e) { Failed(e); }
        catch (UnauthorizedAccessException e) { Failed(e); }
        catch (Microsoft.Data.Sqlite.SqliteException e) { Failed(e); }
    }

    private void Failed(Exception e)
    {
        LogService.Error("Undo from the Undo list failed", e);
        Status = "It could not be undone: " + e.Message;
    }

    /// <summary>A new account signs in: the last account's changes can't be undone from here.</summary>
    public void Forget()
    {
        _journal.Clear();
        Status = null;
    }
}
