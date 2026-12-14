using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>
/// The login screen. It has two steps: signing in, and, for an account whose password must be changed
/// (new accounts, administrator resets, the default administrator), choosing a new password. The
/// app does not open until that is done.
/// </summary>
public partial class LoginViewModel : PageViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoginParameters))]
    private string _usernameText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LoginParameters))]
    private string _passwordText = string.Empty;

    public string[] LoginParameters => new[] { UsernameText, PasswordText };

    /// <summary>
    /// True while a password is being checked: the sign-in check, or saving a new password (which checks the current
    /// one again). The sign-in check runs off the UI thread, so Sign In really is disabled while it runs. Saving a new
    /// password (<see cref="TryCompletePasswordChange"/>) runs synchronously on the UI thread, so there the flag only
    /// blocks re-entrant calls: a second click cannot arrive while the save runs. Save and Sign In's IsEnabled binding is
    /// there so the guard takes effect if that save is ever moved off the UI thread.
    /// </summary>
    [ObservableProperty] private bool _isCheckingPassword;

    // ------------------------------------------------------------- password change step

    /// <summary>The account whose password was accepted but must be changed before it can sign in.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPasswordChangeRequired), nameof(IsSigningIn), nameof(ShowsExit), nameof(Title), nameof(Description))]
    private User? _pendingAccount;

    public bool IsPasswordChangeRequired => PendingAccount is not null;
    public bool IsSigningIn => PendingAccount is null;

    public string Title => IsPasswordChangeRequired ? "Choose a new password" : "Welcome to Olympus";

    public string Description => PendingAccount is { } account
        ? $"{account.DisplayName}, your password was set by an administrator or is the default. Choose a new password to continue."
        : SignsInWithServer
            ? "Sign in with your Olympus sync account. This computer then gets your organisation's shared records."
            : "Sign in with your Olympus credentials.";

    public string PasswordRules => "At least 5 characters, without spaces at the start or end, and different from your current password.";

    [ObservableProperty] private string? _newPassword;
    [ObservableProperty] private string? _confirmNewPassword;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPasswordChangeMessage))]
    private string? _passwordChangeMessage;

    public bool HasPasswordChangeMessage => !string.IsNullOrWhiteSpace(PasswordChangeMessage);

    /// <summary>Moves to the "choose a new password" step for an account whose password was just accepted.</summary>
    public void BeginPasswordChange(User account)
    {
        NewPassword = ConfirmNewPassword = null;
        PasswordChangeMessage = null;
        PendingAccount = account;
    }

    /// <summary>
    /// Saves the new password and signs the account in. Returns the signed-in account, or null with
    /// <see cref="PasswordChangeMessage"/> saying what to fix. This runs synchronously on the UI thread (the window
    /// does not respond until the save finishes), so <see cref="IsCheckingPassword"/> only blocks re-entrant calls; see
    /// its remarks.
    /// </summary>
    public User? TryCompletePasswordChange()
    {
        if (PendingAccount is not { } account || IsCheckingPassword) return null;
        PasswordChangeMessage = null;

        if (UserManager.PasswordProblem(NewPassword) is { } problem)
        {
            PasswordChangeMessage = problem;
            return null;
        }

        if (NewPassword != ConfirmNewPassword)
        {
            PasswordChangeMessage = "The new passwords don't match.";
            return null;
        }

        IsCheckingPassword = true;
        try
        {
            // The password typed at sign-in is checked again, so the change can't be made for another account.
            var user = UserAuthentication.CompletePasswordChange(account, PasswordText, NewPassword!);
            Clear();
            return user;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            PasswordChangeMessage = e.Message;
        }
        catch (SqliteException e)
        {
            Services.LogService.Error("The new password could not be saved", e);
            PasswordChangeMessage = "The new password could not be saved. Please try again.";
        }
        finally
        {
            IsCheckingPassword = false;
        }

        return null;
    }

    /// <summary>Back to the sign-in step; nobody is signed in.</summary>
    [RelayCommand]
    private void CancelPasswordChange() => Clear();

    private void Clear()
    {
        PendingAccount = null;
        PasswordText = string.Empty;
        NewPassword = ConfirmNewPassword = null;
        PasswordChangeMessage = null;
    }
}
