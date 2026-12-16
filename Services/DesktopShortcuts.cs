using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>One unit of the taskbar list: its Uid (never a local number) and the name that Windows shows.</summary>
public sealed record TaskbarUnit(string Uid, string Title);

/// <summary>The list of the taskbar button's right-click menu.</summary>
public interface ITaskbarList
{
    bool IsSupported { get; }

    /// <summary>Replaces the whole list: New follow-up, and <paramref name="units"/> as "Recent units" when there are any.</summary>
    void Show(IReadOnlyList<TaskbarUnit> units);
}

/// <summary>A key that Olympus can have in every program: Windows' own modifier and key numbers, and its text.</summary>
public sealed record GlobalKeyChoice(string Text, uint Modifiers, uint Key)
{
    private const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    public const string Off = "Off";

    /// <summary>The keys that Settings offers; the first is the default. Fixed, so that nobody takes a key away from the other programs by mistake.</summary>
    public static IReadOnlyList<GlobalKeyChoice> All { get; } =
    [
        new("Win+Alt+O", Win | Alt, 'O'),
        new("Win+Alt+Q", Win | Alt, 'Q'),
        new("Ctrl+Alt+Shift+O", Ctrl | Alt | Shift, 'O'),
        new("Ctrl+Alt+Shift+Q", Ctrl | Alt | Shift, 'Q'),
    ];

    /// <summary>The stored choice: null for Off, the default for a text that is not known.</summary>
    public static GlobalKeyChoice? Named(string? text) => text == Off ? null : All.FirstOrDefault(k => k.Text == text) ?? All[0];
}

/// <summary>A key that works in every program.</summary>
public interface IGlobalKey
{
    bool IsSupported { get; }

    /// <summary>Takes the key, in place of the one held before. False when another program has it.</summary>
    bool Register(GlobalKeyChoice key, Action pressed);

    void Unregister();
}

/// <summary>macOS, Linux and every test that gives no fake of its own: nothing.</summary>
public sealed class NoDesktopShortcuts : ITaskbarList, IGlobalKey
{
    public bool IsSupported => false;
    public void Show(IReadOnlyList<TaskbarUnit> units) { }
    public bool Register(GlobalKeyChoice key, Action pressed) => false;
    public void Unregister() { }
}

/// <summary>
/// The taskbar list and the key for Quick capture in every program (Q85). Everyone at the computer can read the taskbar, also while
/// Olympus is locked or closed, so names of units and sites are on it only when the signed-in account turned that on, and only
/// while it is signed in and not locked: the list is cleared at start, at the lock, at sign-out and at exit. The key belongs to a
/// signed-in account that may capture; while Olympus is locked it asks to unlock first (<c>MainViewModel.Take</c>).
/// </summary>
public sealed class DesktopShortcuts(ITaskbarList taskbar, IGlobalKey key, StartPageStore? store = null,
    Func<IReadOnlyList<ShellPlace>, User, IReadOnlyList<TaskbarUnit>>? readUnits = null)
{
    /// <summary>Recent units on the taskbar.</summary>
    public const int UnitsShown = 6;

    public static DesktopShortcuts Current { get; set; } = None();

    private readonly StartPageStore _store = store ?? StartPageStore.Default;
    private readonly Func<IReadOnlyList<ShellPlace>, User, IReadOnlyList<TaskbarUnit>> _readUnits = readUnits ?? ReadUnits;
    private User? _user;
    private bool _isLocked;
    private int _read;

    public static DesktopShortcuts None()
    {
        var none = new NoDesktopShortcuts();
        return new DesktopShortcuts(none, none);
    }

    /// <summary>
    /// The taskbar list and the key of this computer. Nothing of Windows' shell may stop Olympus: a part that can't be made is left out.
    /// </summary>
    public static DesktopShortcuts For(Func<ITaskbarList> taskbar, Func<IGlobalKey> key)
    {
        var none = new NoDesktopShortcuts();
        ITaskbarList list = none;
        IGlobalKey held = none;
        Try(() => list = taskbar());
        Try(() => held = key());
        return new DesktopShortcuts(list, held);
    }

    // Every exception: the shell's error codes come as many types, and this runs at each start, lock and sign-out.
    private static bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e)
        {
            LogService.Warn("The taskbar list or the key for every program does not work", e);
            return false;
        }
    }

    private void Show(IReadOnlyList<TaskbarUnit> units) => Try(() => taskbar.Show(units));

    /// <summary>Settings shows its choices.</summary>
    public bool IsSupported => taskbar.IsSupported || key.IsSupported;

    /// <summary>The units that the account opened last, newest first (the shell's recent places).</summary>
    public Func<IReadOnlyList<ShellPlace>> RecentUnits { get; set; } = () => [];

    /// <summary>The key was pressed, in whatever program.</summary>
    public Action CaptureRequested { get; set; } = () => { };

    /// <summary>Tells the person (title, text).</summary>
    public Action<string, string> Notify { get; set; } = UserNotices.Warn;

    /// <summary>Start-up: whatever an Olympus that ended suddenly left on the taskbar goes.</summary>
    public void Start() => Clear();

    public void SignedIn(User user)
    {
        _user = user;
        _isLocked = false;
        Apply();
    }

    /// <summary>Sign-out and exit.</summary>
    public void SignedOut()
    {
        _user = null;
        if (key.IsSupported) Try(key.Unregister);
        Clear();
    }

    public void SetLocked(bool locked)
    {
        _isLocked = locked;
        if (locked) Clear();
        else _ = ShowUnitsAsync();
    }

    /// <summary>The account opened another unit.</summary>
    public void UnitsChanged() => _ = ShowUnitsAsync();

    /// <summary>The account signed in or changed its choices.</summary>
    public void Apply()
    {
        _ = ShowUnitsAsync();
        TakeKey();
    }

    private void TakeKey()
    {
        if (!key.IsSupported || _user is not { } user) return;
        Try(key.Unregister);
        var state = _store.Load(user.UserId ?? 0);
        if (GlobalKeyChoice.Named(state.CaptureKey) is not { } choice || !ClientAccess.CanEdit(user)) return;
        var isTaken = false;
        if (!Try(() => isTaken = key.Register(choice, () => CaptureRequested()))) return;
        if (isTaken)
        {
            if (state.CaptureKeyTaken is null) return;
            state.CaptureKeyTaken = null;
            _store.Save(user.UserId ?? 0, state);
            return;
        }
        // Said once for this key, then quiet at each later start.
        if (state.CaptureKeyTaken == choice.Text) return;
        state.CaptureKeyTaken = choice.Text;
        _store.Save(user.UserId ?? 0, state);
        Notify("Quick capture key", $"Another program uses {choice.Text}. Choose another key in Settings › Start page. Ctrl+Shift+Space still works in Olympus.");
    }

    private async Task ShowUnitsAsync()
    {
        if (!taskbar.IsSupported) return;
        var read = ++_read;
        if (_user is not { } user || _isLocked || !_store.Load(user.UserId ?? 0).UnitsOnTaskbar)
        {
            Show([]);
            return;
        }
        var places = RecentUnits().Take(UnitsShown).ToList();
        IReadOnlyList<TaskbarUnit> units;
        try
        {
            units = await ViewModels.Loader.Heavy(() => _readUnits(places, user));
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Could not read the recent units for the taskbar", e);
            units = [];
        }
        // Locked, signed out, or a newer read meanwhile: these names do not go up.
        if (read == _read && !_isLocked && _user?.UserId == user.UserId) Show(units);
    }

    private void Clear()
    {
        _read++;
        if (taskbar.IsSupported) Show([]);
    }

    private static IReadOnlyList<TaskbarUnit> ReadUnits(IReadOnlyList<ShellPlace> places, User user) =>
        RecordTabCheck.StillThere(places.Where(p => p.Kind == SearchHit.Unit), user)
            .Select(p => (p, Uid: UnitUid(p.Id))).Where(x => x.Uid is not null)
            .Select(x => new TaskbarUnit(x.Uid!, $"{x.p.Title} · {x.p.Subtitle}")).ToList();

    private static string? UnitUid(int unitId) => Db.Query("SELECT Uid FROM Units WHERE ID = $id", r => r.Str(0), ("$id", unitId)).FirstOrDefault();

    /// <summary>The unit of a Uid from the taskbar as a place, when it is still there and <paramref name="user"/> may see it.</summary>
    public static ShellPlace? FindUnit(string uid, User? user)
    {
        var ids = Db.Query("SELECT ID FROM Units WHERE Uid = $u", r => r.GetInt32(0), ("$u", uid));
        return ids.Count == 0 ? null : RecordTabCheck.StillThere([new ShellPlace { Kind = SearchHit.Unit, Id = ids[0] }], user).FirstOrDefault();
    }
}
