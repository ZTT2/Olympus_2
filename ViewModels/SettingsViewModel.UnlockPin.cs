using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings â€º Password â€º Unlock PIN (SET.06): a short PIN that lifts the idle lock on this computer instead of the full password.
/// Setting one needs the current password, so a person at an unlocked computer cannot give themselves a way back in. Changing the
/// password removes the PIN.
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>The unlock PINs on this computer; the data folder's (tests give their own).</summary>
    internal UnlockPinStore UnlockPins { get; set; } = UnlockPinStore.Default;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnlockPinMismatchText), nameof(CanSetUnlockPin))]
    private string? _newUnlockPin;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnlockPinMismatchText), nameof(CanSetUnlockPin))]
    private string? _confirmUnlockPin;

    /// <summary>The account's password, asked before a PIN is set.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSetUnlockPin))]
    private string? _unlockPinPassword;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnlockPinMessage))]
    private string? _unlockPinMessage;

    public bool HasUnlockPinMessage => !string.IsNullOrWhiteSpace(UnlockPinMessage);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSetUnlockPin))]
    private bool _isSettingUnlockPin;

    /// <summary>The account has a PIN on this computer.</summary>
    public bool HasUnlockPin => GlobalConfig.currentUser is { UserId: { } id } u && UnlockPins.HasPin(id, u.Username);

    /// <summary>"A PIN unlocks Olympus on this computer." or "No PIN: the lock asks for your password."</summary>
    public string UnlockPinStatus => HasUnlockPin
        ? "Your PIN unlocks Olympus on this computer after the idle lock. Signing in still needs your password."
        : "No PIN set: the idle lock asks for your password.";

    public string SetUnlockPinText => HasUnlockPin ? "Change PIN" : "Set PIN";

    /// <summary>Under Confirm PIN: said once something is typed there and it does not match yet.</summary>
    public string? UnlockPinMismatchText =>
        !string.IsNullOrEmpty(ConfirmUnlockPin) && ConfirmUnlockPin != NewUnlockPin ? "Does not match the PIN yet." : null;

    public bool CanSetUnlockPin => !IsSettingUnlockPin && !string.IsNullOrEmpty(UnlockPinPassword)
                                   && UnlockPinStore.Problem(NewUnlockPin) is null && ConfirmUnlockPin == NewUnlockPin;

    /// <summary>The rule line under the PIN box: digits only, 4 to 8 of them.</summary>
    public string UnlockPinRule => $"{UnlockPinStore.MinLength} to {UnlockPinStore.MaxLength} digits.";

    /// <summary>Checks the password, then stores the PIN's hash (the PIN itself is never kept).</summary>
    [RelayCommand]
    private async Task SetUnlockPin()
    {
        UnlockPinMessage = null;
        if (GlobalConfig.currentUser is not { UserId: { } userId } account) return;
        if (UnlockPinStore.Problem(NewUnlockPin) is { } problem)
        {
            UnlockPinMessage = problem;
            return;
        }
        if (NewUnlockPin != ConfirmUnlockPin)
        {
            UnlockPinMessage = "The PINs don't match.";
            return;
        }
        if (string.IsNullOrEmpty(UnlockPinPassword))
        {
            UnlockPinMessage = "Enter your password.";
            return;
        }

        var had = HasUnlockPin;
        var password = UnlockPinPassword;
        var pin = NewUnlockPin!;
        var store = UnlockPins;
        IsSettingUnlockPin = true;
        bool? right;
        bool saved = false;
        try
        {
            right = await Loader.Heavy(() => CheckPassword(account, password));
            if (right == true) saved = await Loader.Heavy(() => store.SetPin(userId, account.Username, pin));
        }
        finally
        {
            IsSettingUnlockPin = false;
        }

        switch (right)
        {
            case null:
                UnlockPinMessage = IdleLockViewModel.UnavailableMessage;
                return;
            case false:
                UnlockPinMessage = "Incorrect password.";
                UnlockPinPassword = null;
                return;
        }
        if (!saved)
        {
            UnlockPinMessage = "The PIN could not be saved on this computer.";
            return;
        }


        NewUnlockPin = ConfirmUnlockPin = UnlockPinPassword = null;
        RefreshUnlockPin();
        RecordChange(PasswordSection, "Unlock PIN", had ? "Set" : "None", had ? "Changed" : "Set");
        Notify(had ? "PIN changed" : "PIN set: it unlocks Olympus on this computer");
    }

    /// <summary>Remove PIN: the idle lock asks for the password again.</summary>
    [RelayCommand]
    private void RemoveUnlockPin()
    {
        if (GlobalConfig.currentUser is not { UserId: { } userId }) return;
        if (!UnlockPins.Clear(userId))
        {
            UnlockPinMessage = "The PIN could not be removed.";
            return;
        }
        RefreshUnlockPin();
        RecordChange(PasswordSection, "Unlock PIN", "Set", "None");
        Notify("PIN removed");
    }

    /// <summary>The password changed: the PIN goes with the old password.</summary>
    private void ClearUnlockPinAfterPasswordChange()
    {
        if (GlobalConfig.currentUser is not { UserId: { } userId }) return;
        _ = WindowsHello.Load();   // the new password turned it off (Q33)
        if (!HasUnlockPin) return;
        UnlockPins.Clear(userId);
        RefreshUnlockPin();
    }

    /// <summary>The password check (the idle lock's); tests give their own.</summary>
    internal System.Func<Models.User, string, bool?> CheckPassword { get; set; } = IdleLock.IsOwnPassword;

    private WindowsHelloViewModel? _windowsHello;

    /// <summary>Windows Hello, under the PIN (Q33).</summary>
    public WindowsHelloViewModel WindowsHello => _windowsHello ??= new WindowsHelloViewModel(text => Notify(text));

    private void RefreshUnlockPin()
    {
        OnPropertyChanged(nameof(HasUnlockPin));
        OnPropertyChanged(nameof(UnlockPinStatus));
        OnPropertyChanged(nameof(SetUnlockPinText));
    }
}
