using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Password (SET-07): the rules tick while you type (at least 5 characters, no space at either end, different from the
/// current one), "Passwords match" under Confirm, a problem shown under the box it belongs to, and a show/hide eye per box. Change
/// Password is in the section's footer bar (SET-03), which shows while a box has text.
/// </summary>
public partial class SettingsViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewDiffersFromCurrent), nameof(IsPasswordDirty), nameof(CanChangePassword))]
    private string? _currentPassword;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewPasswordLongEnough), nameof(NewPasswordTrimmed), nameof(NewDiffersFromCurrent),
        nameof(PasswordsMatch), nameof(ConfirmMismatchText), nameof(IsPasswordDirty), nameof(CanChangePassword))]
    private string? _newPassword;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordsMatch), nameof(ConfirmMismatchText), nameof(IsPasswordDirty), nameof(CanChangePassword))]
    private string? _confirmPassword;

    /// <summary>The account must choose a new password (a default or temporary one): the page's warn banner.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordRequiredNotice))]
    private bool _passwordChangeRequired;

    /// <summary>The banner's sentence; null (hidden) unless the password must be changed.</summary>
    public string? PasswordRequiredNotice => PasswordChangeRequired
        ? "Choose a new password: your account is using a default or temporary password."
        : null;

    /// <summary>Show the passwords as typed (the eye on each box).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordMask))]
    private bool _showPasswords;

    /// <summary>The boxes' mask character: none while the passwords are shown.</summary>
    public char PasswordMask => ShowPasswords ? '\0' : '•';

    public bool NewPasswordLongEnough => NewPassword is { Length: >= 5 };
    public bool NewPasswordTrimmed => !string.IsNullOrEmpty(NewPassword) && NewPassword.Trim() == NewPassword;
    public bool NewDiffersFromCurrent => !string.IsNullOrEmpty(NewPassword) && NewPassword != CurrentPassword;
    public bool PasswordsMatch => !string.IsNullOrEmpty(ConfirmPassword) && ConfirmPassword == NewPassword;

    /// <summary>Under Confirm: said once something is typed there and it does not match yet.</summary>
    public string? ConfirmMismatchText =>
        !string.IsNullOrEmpty(ConfirmPassword) && !PasswordsMatch ? "Does not match the new password yet." : null;

    /// <summary>A box has text: the footer bar shows (and leaving asks).</summary>
    public bool IsPasswordDirty =>
        !string.IsNullOrEmpty(CurrentPassword) || !string.IsNullOrEmpty(NewPassword) || !string.IsNullOrEmpty(ConfirmPassword);

    /// <summary>Every rule is met and the current password is filled in.</summary>
    public bool CanChangePassword => !string.IsNullOrEmpty(CurrentPassword) && UserManager.PasswordProblem(NewPassword) is null
                                     && NewDiffersFromCurrent && PasswordsMatch;

    /// <summary>A problem with the current password (shown under that box), such as a wrong password.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPasswordMessage))]
    private string? _passwordMessage;

    public bool HasPasswordMessage => !string.IsNullOrWhiteSpace(PasswordMessage);

    partial void OnCurrentPasswordChanged(string? value) => PasswordMessage = null;

    [RelayCommand]
    private void ChangePassword()
    {
        PasswordMessage = null;
        if (string.IsNullOrEmpty(CurrentPassword))
        {
            PasswordMessage = "Enter your current password.";
            return;
        }

        if (UserManager.PasswordProblem(NewPassword) is { } problem)
        {
            PasswordMessage = problem;
            return;
        }

        if (NewPassword != ConfirmPassword)
        {
            PasswordMessage = "The new passwords don't match.";
            return;
        }

        var message = Attempt(
            () => UserManager.ChangePassword(GlobalConfig.currentUser?.UserId, CurrentPassword, NewPassword!),
            "Could not change the password.");
        if (message is not null)
        {
            PasswordMessage = message;
            return;
        }

        CurrentPassword = NewPassword = ConfirmPassword = null;
        PasswordChangeRequired = false;
        if (GlobalConfig.currentUser is { } current) current.PasswordResetRequired = false;
        ClearUnlockPinAfterPasswordChange();
        Notify("Password changed");
    }

    /// <summary>Empties the three boxes (the footer's Discard).</summary>
    private void DiscardPassword()
    {
        CurrentPassword = NewPassword = ConfirmPassword = null;
        PasswordMessage = null;
    }
}
