using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Use Windows Hello on the lock screen (Q33): it lifts the lock of a session that a password opened here for the same account.</summary>
public sealed partial class IdleLockViewModel
{
    private HelloUnlock Hello => _hello ?? HelloUnlock.Current;

    /// <summary>The button shows: the person turned Windows Hello on and gave the password in this session not too long ago.</summary>
    public bool CanUseHello => IsLocked && Hello.StateFor(_user()) == HelloState.On;

    [RelayCommand]
    private async Task UnlockWithHello()
    {
        if (!IsLocked || IsSigningOut || _user() is not { } account) return;
        Message = null;
        var answer = await Hello.ConfirmAsync(account, "Unlock Olympus");
        // Signed out, unlocked or changed to another account while Windows asked.
        if (!IsLocked || IsSigningOut || _user()?.UserId != account.UserId) return;
        OnPropertyChanged(nameof(CanUseHello));
        if (answer != HelloResult.Confirmed)
        {
            Message = answer == HelloResult.Cancelled ? "Windows Hello did not confirm. Try again, or enter your password." : "Windows Hello is not ready. Enter your password.";
            return;
        }

        if (!AccountMayContinue(account)) return;
        // Without the audit entry the lock stays: the password still works.
        if (!HelloUnlock.TryAudit(account, "Idle lock", "Locked", $"Unlocked with {HelloUnlock.MethodName}"))
        {
            Message = UnavailableMessage;
            return;
        }

        LogService.Info($"Idle lock: unlocked with Windows Hello by {account.Username}");
        Lock.Unlock();
    }
}
