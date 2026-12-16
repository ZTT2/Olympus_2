using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The idle lock screen (D227) over the main window: "Olympus is locked", who is signed in, the password with Unlock, and
/// Sign out instead. Owned by <see cref="MainViewModel"/>; holds no reference to it (D52): the account, the password check
/// and the sign-out come in as delegates.
/// </summary>
public sealed partial class IdleLockViewModel : ObservableObject
{
    /// <summary>Wrong passwords in a row before the lock signs the account out.</summary>
    public const int MaxAttempts = 5;

    public const string Title = "Olympus is locked";
    public const string WrongPasswordMessage = "Incorrect password.";
    public const string UnavailableMessage = "Could not check the password right now. Wait a moment and try again.";

    private readonly Func<User?> _user;
    private readonly Func<User, string, bool?> _checkPassword;
    private readonly Action _signOut;
    private readonly UnlockPinStore _pins;
    private readonly HelloUnlock? _hello;
    private readonly Func<User, bool?> _mayContinue;
    private int _failures;
    private int _pinFailures;

    /// <param name="idleLock">The clock that locks.</param>
    /// <param name="user">The signed-in account.</param>
    /// <param name="signOut">The normal sign-out path (<see cref="MainViewModel"/>'s Logout, which asks about unsaved work).</param>
    /// <param name="checkPassword">True when the password is the account's own, null when it could not be checked; the app's checks it as sign-in does.</param>
    /// <param name="pins">The unlock PINs on this computer (SET.06); the data folder's by default.</param>
    /// <param name="hello">Windows Hello (Q33); the app's by default.</param>
    /// <param name="mayContinue">The account may still sign in (<see cref="IdleLock.MayContinue"/> by default); null when it could not be read.</param>
    public IdleLockViewModel(IdleLock idleLock, Func<User?> user, Action signOut, Func<User, string, bool?>? checkPassword = null,
        UnlockPinStore? pins = null, HelloUnlock? hello = null, Func<User, bool?>? mayContinue = null)
    {
        _mayContinue = mayContinue ?? IdleLock.MayContinue;
        _hello = hello;
        _pins = pins ?? UnlockPinStore.Default;
        Lock = idleLock;
        _user = user;
        _signOut = signOut;
        _checkPassword = checkPassword ?? IdleLock.IsOwnPassword;
        Lock.LockChanged += (_, _) => OnLockChanged();
        Lock.WarningChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsWarning));
            OnPropertyChanged(nameof(WarningText));
        };
    }

    public IdleLock Lock { get; }

    /// <summary>The lock is a minute away (SHL-10): the warning bar shows; any key or click, or Stay Signed In, takes it away.</summary>
    public bool IsWarning => Lock.IsWarning && !Lock.IsLocked;

    /// <summary>"Olympus locks in 60 s because nothing has been used for 14 minutes." Null while there is no warning.</summary>
    public string? WarningText => IsWarning && Lock.Minutes is { } minutes
        ? $"Olympus locks in {IdleLock.WarningLead.TotalSeconds:0} s because nothing has been used for {minutes - 1} {(minutes - 1 == 1 ? "minute" : "minutes")}."
        : null;

    /// <summary>Stay Signed In on the warning: the idle time starts again.</summary>
    [RelayCommand]
    private void StaySignedIn() => Lock.NoteInput();

    /// <summary>
    /// What is kept while locked (SHL-10), read when the lock comes on: the open page, running simulations, sync. Set by the main
    /// window's view model; none in tests that leave it unset.
    /// </summary>
    public Func<System.Collections.Generic.IReadOnlyList<string>>? DescribeKept { get; set; }

    /// <summary>The lock card's "Kept while locked" lines, so Sign Out Instead shows its cost first.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasKeptItems))]
    private System.Collections.Generic.IReadOnlyList<string> _keptItems = Array.Empty<string>();

    public bool HasKeptItems => KeptItems.Count > 0;

    /// <summary>The app is locked (also while a sign-out question is answered).</summary>
    public bool IsLocked => Lock.IsLocked;

    /// <summary>The lock screen shows: locked, and no sign-out question is waiting for an answer.</summary>
    public bool IsShown => IsLocked && !IsSigningOut;

    /// <summary>Sign out instead was pressed and the page or a simulation is asking about it: the lock screen steps aside.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsShown))]
    private bool _isSigningOut;

    [ObservableProperty] private string _password = string.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    private bool _isCheckingPassword;

    /// <summary>"Signed in as Jane Doe (jdoe)".</summary>
    public string AccountText => _user() is { } u ? $"Signed in as {u.DisplayName} ({u.Username})" : string.Empty;

    /// <summary>Raised when the lock screen appears, so the view puts the cursor in the password box.</summary>
    public event EventHandler? Shown;

    /// <summary>Checks the input timer (the app's timer calls it every second).</summary>
    public void Check() => Lock.Check();

    private void OnLockChanged()
    {
        if (!Lock.IsLocked)
        {
            IsSigningOut = false;
            IsCheckingPassword = false;
        }

        Password = string.Empty;
        Message = null;
        _failures = 0;
        _pinFailures = 0;
        UsePasswordInstead = false;
        OnPropertyChanged(nameof(HasPin));
        OnPropertyChanged(nameof(UsesPin));
        OnPropertyChanged(nameof(EntryLabel));
        OnPropertyChanged(nameof(SwitchEntryText));
        OnPropertyChanged(nameof(CanSwitchEntry));
        OnPropertyChanged(nameof(CanUseHello));
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(IsShown));
        OnPropertyChanged(nameof(AccountText));
        OnPropertyChanged(nameof(IsWarning));
        OnPropertyChanged(nameof(WarningText));
        if (!Lock.IsLocked) return;
        KeptItems = DescribeKept?.Invoke() ?? Array.Empty<string>();
        Shown?.Invoke(this, EventArgs.Empty);
    }

    private bool CanUnlock() => !IsCheckingPassword;

    /// <summary>Unlock (button or Enter): the locking account's own password lifts the lock; five wrong ones sign it out.</summary>
    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private async Task Unlock()
    {
        if (!IsLocked || IsSigningOut) return;
        if (_user() is not { } account)
        {
            Lock.Unlock();
            return;
        }

        if (string.IsNullOrEmpty(Password))
        {
            Message = UsesPin ? "Enter your PIN." : "Enter your password.";
            return;
        }

        if (UsesPin)
        {
            await UnlockWithPin(account);
            return;
        }

        var password = Password;
        IsCheckingPassword = true;
        bool? right;
        try
        {
            // The check (600,000 hash rounds) runs on the pool in the app, as sign-in's does.
            right = await Loader.Heavy(() => _checkPassword(account, password));
        }
        finally
        {
            IsCheckingPassword = false;
        }

        if (!IsLocked) return;   // signed out meanwhile
        switch (right)
        {
            case true:
                LogService.Info($"Idle lock: unlocked by {account.Username}");
                PasswordSession.Current.Note(account.UserId);   // Windows Hello counts from here (Q33)
                Lock.Unlock();
                return;
            case null:
                Message = UnavailableMessage;
                return;
        }

        Password = string.Empty;
        _failures++;
        if (_failures >= MaxAttempts)
        {
            LogService.Warn($"Idle lock: {MaxAttempts} wrong passwords for {account.Username}; signing out");
            Message = $"{MaxAttempts} incorrect passwords. Signing out.";
            SignOutInstead();
            return;
        }

        var left = MaxAttempts - _failures;
        Message = $"{WrongPasswordMessage} {left} {(left == 1 ? "attempt" : "attempts")} left before Olympus signs you out.";
    }

    /// <summary>Wrong PINs in a row before the lock asks for the password instead (SET.06): a short PIN gets only a few tries.</summary>
    public const int MaxPinAttempts = 3;

    /// <summary>The account has an unlock PIN on this computer (Settings › Password › Unlock PIN, SET.06).</summary>
    public bool HasPin => _user() is { UserId: { } id } u && _pins.HasPin(id, u.Username);

    /// <summary>The user chose Use Password Instead, or the PIN's tries ran out: the box takes the password.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(UsesPin), nameof(EntryLabel))]
    private bool _usePasswordInstead;

    /// <summary>The box takes the PIN: the account has one, the user did not switch to the password and the PIN has tries left.</summary>
    public bool UsesPin => !UsePasswordInstead && _pinFailures < MaxPinAttempts && HasPin;

    /// <summary>"PIN" or "Password": the box's label and placeholder.</summary>
    public string EntryLabel => UsesPin ? "PIN" : "Password";

    /// <summary>"Use Password Instead" or "Use PIN": the link under the box.</summary>
    public string SwitchEntryText => UsePasswordInstead ? "Use PIN" : "Use Password Instead";

    /// <summary>The switch shows only for an account with a PIN that still has tries left.</summary>
    public bool CanSwitchEntry => HasPin && _pinFailures < MaxPinAttempts;

    /// <summary>Use Password Instead (or Use PIN): switches what the box takes.</summary>
    [RelayCommand]
    private void SwitchEntry()
    {
        UsePasswordInstead = !UsePasswordInstead;
        OnPropertyChanged(nameof(SwitchEntryText));
        Password = string.Empty;
        Message = null;
        Shown?.Invoke(this, EventArgs.Empty);
    }

    private async Task UnlockWithPin(User account)
    {
        var pin = Password;
        IsCheckingPassword = true;
        bool right;
        try
        {
            right = account.UserId is { } id && await Loader.Heavy(() => _pins.Check(id, account.Username, pin));
        }
        finally
        {
            IsCheckingPassword = false;
        }

        if (!IsLocked) return;   // signed out meanwhile
        if (right)
        {
            if (!AccountMayContinue(account)) return;
            LogService.Info($"Idle lock: unlocked with the PIN by {account.Username}");
            Lock.Unlock();
            return;
        }

        Password = string.Empty;
        _failures++;
        _pinFailures++;
        if (_failures >= MaxAttempts)
        {
            LogService.Warn($"Idle lock: {MaxAttempts} wrong entries for {account.Username}; signing out");
            Message = $"{MaxAttempts} incorrect entries. Signing out.";
            SignOutInstead();
            return;
        }

        OnPropertyChanged(nameof(UsesPin));
        OnPropertyChanged(nameof(EntryLabel));
        OnPropertyChanged(nameof(CanSwitchEntry));
        if (_pinFailures >= MaxPinAttempts)
        {
            LogService.Warn($"Idle lock: {MaxPinAttempts} wrong PINs for {account.Username}; password needed");
            Message = $"{MaxPinAttempts} incorrect PINs. Enter your password.";
            return;
        }

        var left = MaxPinAttempts - _pinFailures;
        Message = $"Incorrect PIN. {left} {(left == 1 ? "attempt" : "attempts")} left before Olympus asks for your password.";
    }

    /// <summary>
    /// Signs an account out that may not sign in any more, without a question about unsaved work: set by the main window's view model.
    /// Without it the normal sign-out runs.
    /// </summary>
    public Action? EndAccount { get; set; }

    /// <summary>
    /// Before a PIN or Windows Hello lifts the lock: the account must exist and may sign in today. One that may not is signed out; one
    /// that can't be read keeps the lock.
    /// </summary>
    private bool AccountMayContinue(User account)
    {
        switch (_mayContinue(account))
        {
            case true: return true;
            case null:
                Password = string.Empty;
                Message = UnavailableMessage;
                return false;
        }

        LogService.Warn($"Idle lock: {account.Username} may not sign in any more; signing out");
        Password = string.Empty;
        Message = AccountEndedMessage;
        if (EndAccount is { } end)
        {
            end();
            if (_user() is null) Lock.Unlock();
        }
        else SignOutInstead();
        return false;
    }

    public const string AccountEndedMessage = "Your account was suspended or its access ended. Ask an administrator.";

    /// <summary>
    /// Sign out instead: the normal sign-out path. Signed out, the lock lifts (<see cref="UserChanged"/>). When the page or a
    /// simulation asks first, the lock screen steps aside for the question; if the user stays signed in, the view calls
    /// <see cref="SignOutQuestionClosed"/> and the lock screen comes back.
    /// </summary>
    [RelayCommand]
    private void SignOutInstead()
    {
        if (!IsLocked) return;
        IsSigningOut = true;
        _signOut();
        if (_user() is null) Lock.Unlock();
    }

    /// <summary>The sign-out question was answered and the account is still signed in: the lock screen shows again.</summary>
    public void SignOutQuestionClosed()
    {
        if (!IsSigningOut) return;
        if (_user() is null)
        {
            Lock.Unlock();
            return;
        }

        IsSigningOut = false;
        Message = "You are still signed in. Unlock with your password, or sign out.";
        Shown?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The signed-in account changed: nobody signed in means nothing to lock.</summary>
    public void UserChanged()
    {
        if (_user() is null) Lock.Unlock();
        OnPropertyChanged(nameof(AccountText));
    }
}
