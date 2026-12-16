using System;
using System.Collections.Generic;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// The practices on this computer (Q86): which one is open, the list, and what an administrator may change. The process belongs to
/// one practice from start to end (<see cref="OpenAtStart"/>); a switch stores the choice (<see cref="PrepareSwitch"/>), closes
/// Olympus the normal way and starts it again, so no cache, connection, sync run, listener or timer of one practice lives on in another.
/// </summary>
public static class Practices
{
    private static PracticeStore? _store;
    private static PracticeList _list = new([new PracticeEntry(PracticeStore.FirstId, PracticeStore.DefaultFirstName)], PracticeStore.FirstId);

    /// <summary>What an administrator account is refused with when it is not one.</summary>
    public const string Refusal = "Only an administrator can change the list of practices on this computer.";

    /// <summary>False while <c>OLYMPUS_DATA_DIR</c> fixes the data folder: one practice, and no list.</summary>
    public static bool IsAvailable => _store is not null;

    /// <summary>The practice this process has open.</summary>
    public static PracticeEntry Open => _list.Open;

    public static IReadOnlyList<PracticeEntry> All => _list.Practices;

    /// <summary>Two or more: the window names the open one and Switch Practice shows.</summary>
    public static bool HasSeveral => _list.HasSeveral;

    /// <summary>Why the chosen practice did not open at start and the first one did, for a notice after the window is up; or null.</summary>
    public static string? StartProblem { get; private set; }

    /// <summary>Raised after the list or a name changed.</summary>
    public static event EventHandler? Changed;

    /// <summary>
    /// First thing in <c>Main</c>: reads the list and points the data folder at the open practice's folder. The first practice changes
    /// nothing at all. A practice whose folder is gone is not opened as a new, empty one: the first practice opens and says why.
    /// </summary>
    public static void OpenAtStart(string? root, string firstFolder, Action<string> openDataFolder)
    {
        StartProblem = null;
        _store = root is null ? null : new PracticeStore(root, firstFolder);
        if (_store is null) return;
        var list = _store.Read();
        if (!_store.Exists(list.OpenId))
        {
            StartProblem = $"The folder of {list.Open.Name} was not found on this computer, so {list.Practices[0].Name} opened.";
            list = list with { OpenId = PracticeStore.FirstId };
        }
        if (list.OpenId != PracticeStore.FirstId) openDataFolder(_store.FolderOf(list.OpenId));
        _list = list;
    }

    private static PracticeStore Store() => _store ?? throw new InvalidOperationException("This copy of Olympus has a fixed data folder, so it has one practice.");

    private static PracticeStore ForAdministrator()
    {
        ClientAccess.EnsureAdministrator(Refusal);
        return Store();
    }

    /// <summary>Practices with a folder on this computer that are not on the list.</summary>
    public static IReadOnlyList<PracticeEntry> Found() => _store?.Found() ?? [];

    /// <summary>Adds a practice (administrators). Its database and key are made when it first opens, as on a new computer.</summary>
    public static PracticeEntry Add(string name)
    {
        var added = ForAdministrator().Add(name);
        LogService.Info("Practices: a practice was added to this computer");
        Refresh();
        return added;
    }

    public static void Rename(string id, string name)
    {
        ForAdministrator().Rename(id, name);
        Refresh();
    }

    /// <summary>Takes a practice off the list (administrators); its data stays in its folder.</summary>
    public static void Remove(string id)
    {
        var store = ForAdministrator();
        if (id == Open.Id) throw new InvalidOperationException("This practice is open. Switch to another practice first.");
        store.Remove(id);
        LogService.Info($"Practices: practice {id} was taken off the list; its data folder stays");
        Refresh();
    }

    public static void PutBack(string id)
    {
        ForAdministrator().PutBack(id);
        LogService.Info($"Practices: practice {id} is on the list again");
        Refresh();
    }

    /// <summary>
    /// Stores that the practice opens at the next start. Anyone at the sign-in page or signed in may switch: the other practice asks
    /// for an account of its own. The caller then closes Olympus and starts it again.
    /// </summary>
    public static void PrepareSwitch(string id)
    {
        Store().SetOpen(id);
        LogService.Info($"Practices: the next start opens practice {id}");
    }

    private static void Refresh()
    {
        // The file's "open" can already name the next practice; this process stays with the one it opened.
        _list = Store().Read() with { OpenId = _list.OpenId };
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>For tests: puts the state back.</summary>
    internal static IDisposable UseForTests(PracticeStore? store, PracticeList? list = null)
    {
        var saved = (_store, _list);
        _store = store;
        _list = list ?? store?.Read() ?? _list;
        return new Scope(() => (_store, _list) = saved);
    }

    private sealed class Scope(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
