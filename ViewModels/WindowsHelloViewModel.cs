using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Password › Windows Hello (Q33): the signed-in person turns it on for this computer with their password, and off again.
/// Shown only where Windows Hello is set up. It holds no reference to its page (D52).
/// </summary>
public sealed partial class WindowsHelloViewModel(Action<string> notify, HelloUnlock? hello = null) : ViewModelBase
{
    private HelloUnlock Hello => hello ?? HelloUnlock.Current;

    /// <summary>The password check; tests give their own.</summary>
    internal Func<User, string, bool?> CheckPassword { get; set; } = IdleLock.IsOwnPassword;

    [ObservableProperty] private bool _isShown;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsOff))]
    private bool _isOn;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(TurnOnCommand))]
    private string? _password;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    public bool IsOff => !IsOn;
    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public string StatusText => IsOn
        ? "On. Windows Hello unlocks Olympus after the idle lock and confirms each signature. Your password always works too."
        : "Off. Windows Hello can unlock Olympus after the idle lock and confirm each signature. Signing in still needs your password.";

    public async Task Load()
    {
        IsOn = Hello.StateFor(GlobalConfig.currentUser) != HelloState.Off;
        IsShown = GlobalConfig.currentUser is not null && (IsOn || await Hello.IsAvailableAsync());
    }

    private bool CanTurnOn() => !string.IsNullOrEmpty(Password);

    [RelayCommand(CanExecute = nameof(CanTurnOn))]
    private async Task TurnOn()
    {
        Message = null;
        if (GlobalConfig.currentUser is not { } account || Password is not { Length: > 0 } password) return;
        Password = null;
        string? problem = null;
        var check = CheckPassword;
        try
        {
            problem = await Hello.TurnOnAsync(account, password, (u, p) => Loader.Heavy(() => check(u, p)));
        }
        finally
        {
            await Load();
        }

        if (problem is not null)
        {
            Message = problem;
            return;
        }

        if (!HelloUnlock.TryAudit(account, HelloUnlock.MethodName, "Off", "On"))
        {
            Hello.TurnOff(account.UserId!.Value);
            await Load();
            Message = "The audit trail could not be written, so Windows Hello stays off. Try again.";
            return;
        }

        notify("Windows Hello is on for this computer");
    }

    [RelayCommand]
    private async Task TurnOff()
    {
        if (GlobalConfig.currentUser is not { UserId: { } id } account) return;
        Message = Hello.TurnOff(id) ? null : "The choice could not be saved on this computer.";
        await Load();
        if (HasMessage) return;
        HelloUnlock.TryAudit(account, HelloUnlock.MethodName, "On", "Off");
        notify("Windows Hello is off for this computer");
    }
}
