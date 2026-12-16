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

    private static Func<string, IDeviceSecrets> _secretsFor = DeviceSecrets.ForThisComputer;

    /// <summary>What an administrator account is refused with when it is not one.</summary>
    public const string Refusal = "Only an administrator can change the list of practices on this computer.";

    /// <summary>False while <c>OLYMPUS_DATA_DIR</c> fixes the data folder: one practice, and no list.</summary>
    public static bool IsAvailable => _store is not null;

    /// <summary>The practice this process has open.</summary>
    public static PracticeEntry Open => _list.Open;

    public static IReadOnlyList<PracticeEntry> All => _list.Practices;

    /// <summary>Two or more: the window names the open one and Switch Practice shows.</summary>
    public static bool HasSeveral => _list.HasSeveral;

    /// <summary>The practice that this computer had first: its administrators add practices and put them back.</summary>
    public static bool IsFirstOpen => Open.Id == PracticeStore.FirstId;

    /// <summary>
    /// Why no practice opened: the person chooses one (<see cref="Choose"/>) and Olympus starts again. Null when one is open. While it
    /// is set nothing of any practice may be read or written.
    /// </summary>
    public static PracticeStart? Question { get; private set; }

    /// <summary>Raised after the list or a name changed.</summary>
    public static event EventHandler? Changed;

    /// <summary>
    /// First thing in <c>Main</c>: reads the list and points the data folder at the open practice's folder. The first practice changes
    /// nothing at all. When it is not sure which practice was open, or its folder is gone, none opens (<see cref="Question"/>).
    /// </summary>
    public static void OpenAtStart(string? root, string firstFolder, Action<string> openDataFolder)
    {
        Question = null;
        _store = root is null ? null : new PracticeStore(root, firstFolder);
        if (_store is null) return;
        var start = _store.ReadAtStart();
        if (start.Problem is not null)
        {
            Question = start;
            return;
        }
        if (start.List.OpenId != PracticeStore.FirstId) openDataFolder(_store.FolderOf(start.List.OpenId));
        _list = start.List;
    }

    /// <summary>The person's answer to <see cref="Question"/>: stored for the next start. The caller starts Olympus again.</summary>
    public static void Choose(string id) =>
        Store().Choose(Question ?? throw new InvalidOperationException("A practice is open already."), id);

    /// <summary>When the practice was last used, for the question at start; null when it has no database.</summary>
    public static DateTime? LastUsed(string id) => _store?.LastUsed(id);

    private static PracticeStore Store() => _store ?? throw new InvalidOperationException("This copy of Olympus has a fixed data folder, so it has one practice.");

    private static PracticeStore ForAdministrator()
    {
        ClientAccess.EnsureAdministrator(Refusal);
        return Store();
    }

    private static PracticeStore ForAdministratorOfFirst()
    {
        var store = ForAdministrator();
        return IsFirstOpen ? store : throw new UnauthorizedAccessException($"Only an administrator of {All[0].Name} can add a practice to this computer.");
    }

    // An administrator of one practice is nobody in the others.
    private static PracticeStore ForAdministratorOf(string id)
    {
        var store = ForAdministrator();
        return id == Open.Id ? store : throw new UnauthorizedAccessException("Only an administrator of that practice can do this, with that practice open.");
    }

    /// <summary>Practices with a folder on this computer that are not on the list.</summary>
    public static IReadOnlyList<PracticeEntry> Found() => _store?.Found() ?? [];

    /// <summary>What is wrong with the password for the administrator of a new practice, or null. The shipped one is never taken.</summary>
    public static string? AdministratorPasswordProblem(string? password) =>
        UserManager.PasswordProblem(password)
        ?? (string.Equals(password, EquipmentManager.DefaultAdminPassword, StringComparison.OrdinalIgnoreCase) ? "Choose another password." : null);

    /// <summary>
    /// Adds a practice (administrators of the first practice). Its database and key are made when it first opens, as on a new computer,
    /// but with this password for its administrator instead of the shipped one. Until then the password's hash waits in the new
    /// practice's device secret store.
    /// </summary>
    public static PracticeEntry Add(string name, string administratorPasswordHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(administratorPasswordHash);
        var store = ForAdministratorOfFirst();
        var added = store.Add(name, beforeListed: entry =>
            _secretsFor(store.FolderOf(entry.Id)).Write(AdministratorSecret(entry.Id), System.Text.Encoding.UTF8.GetBytes(administratorPasswordHash)));
        LogService.Info("Practices: a practice was added to this computer");
        Refresh();
        return added;
    }

    private static string AdministratorSecret(string id) => $"first-administrator-{id}";

    /// <summary>
    /// The hash of the password that the administrator of the open practice gets in a new database; null in the first practice and once
    /// the practice has its database.
    /// </summary>
    public static string? NewAdministratorPasswordHash() =>
        _store is { } store && !IsFirstOpen && _secretsFor(store.FolderOf(Open.Id)).Read(AdministratorSecret(Open.Id)) is { Length: > 0 } hash
            ? System.Text.Encoding.UTF8.GetString(hash)
            : null;

    /// <summary>The database is there with its administrator: the waiting hash goes.</summary>
    public static void ForgetNewAdministratorPassword()
    {
        if (_store is { } store && !IsFirstOpen) _secretsFor(store.FolderOf(Open.Id)).Delete(AdministratorSecret(Open.Id));
    }

    /// <summary>Gives a practice another name (administrators of that practice).</summary>
    public static void Rename(string id, string name)
    {
        ForAdministratorOf(id).Rename(id, name);
        Refresh();
    }

    /// <summary>
    /// Takes the open practice off the list (its administrators); its data stays in its folder. The first practice opens at the next
    /// start, and the caller closes Olympus now.
    /// </summary>
    public static void Remove(string id)
    {
        ForAdministratorOf(id).Remove(id);
        LogService.Info($"Practices: practice {id} was taken off the list; its data folder stays");
    }

    /// <summary>Set by the main window: asks about unsaved work, runs the change, then closes Olympus and starts it again.</summary>
    public static Action<Action>? LeaveWith { get; set; }

    public static void PutBack(string id)
    {
        ForAdministratorOfFirst().PutBack(id);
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
    internal static IDisposable UseForTests(PracticeStore? store, PracticeList? list = null, Func<string, IDeviceSecrets>? secretsFor = null)
    {
        var saved = (_store, _list, _secretsFor, Question, LeaveWith);
        var perFolder = new System.Collections.Concurrent.ConcurrentDictionary<string, IDeviceSecrets>();
        _store = store;
        _list = list ?? store?.Read() ?? _list;
        _secretsFor = secretsFor ?? (folder => perFolder.GetOrAdd(folder, _ => new InMemorySecrets()));
        return new Scope(() => (_store, _list, _secretsFor, Question, LeaveWith) = saved);
    }

    private sealed class Scope(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
