using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models;

/// <summary>What happened when someone tried to sign in.</summary>
public enum SignInResult
{
    /// <summary>Wrong username or password.</summary>
    Failed,

    /// <summary>Signed in: <see cref="GlobalConfig.currentUser"/> is the account.</summary>
    Succeeded,

    /// <summary>
    /// The password was right, but the account's reset flag is set: nobody is signed in until a new password
    /// is chosen (<see cref="UserAuthentication.CompletePasswordChange"/>).
    /// </summary>
    PasswordChangeRequired,

    /// <summary>The credentials may be right, but the database is busy or locked: try again.</summary>
    Unavailable
}

public static class UserAuthentication
{
    /// <summary>
    /// Checks the credentials. On <see cref="SignInResult.Succeeded"/> the account is signed in;
    /// on <see cref="SignInResult.PasswordChangeRequired"/> <paramref name="account"/> is the account that
    /// must choose a new password first, and nobody is signed in yet.
    /// </summary>
    public static SignInResult SignIn(string? username, string? password, out User? account)
    {
        var result = CheckPassword(username, password, out account);
        if (result != SignInResult.Succeeded) return result;
        if (!CompleteSignIn(account!))
        {
            account = null;
            return SignInResult.Unavailable;
        }

        account = GlobalConfig.currentUser;
        return result;
    }

    /// <summary>
    /// The password check alone: the same result as <see cref="SignIn"/>, but nobody is signed in and the
    /// last sign-in is not recorded, so it is safe to run off the UI thread. Call <see cref="CompleteSignIn"/>
    /// on the UI thread when the result is <see cref="SignInResult.Succeeded"/>.
    /// </summary>
    public static SignInResult CheckPassword(string? username, string? password, out User? account)
    {
        account = null;
        try
        {
            account = UserManager.Authenticate(username, password, recordSignIn: false);
        }
        catch (SqliteException e)
        {
            Services.LogService.Error("The sign-in password check failed", e);
            return SignInResult.Unavailable;
        }

        if (account is null) return SignInResult.Failed;
        if (account.PasswordResetRequired) return SignInResult.PasswordChangeRequired;
        return SignInResult.Succeeded;
    }

    /// <summary>
    /// Signs the account in: records the sign-in, then makes it the current user. Returns false, with nobody
    /// signed in, when the sign-in cannot be recorded (a busy or locked database): <see cref="SignInResult.Unavailable"/>.
    /// </summary>
    public static bool CompleteSignIn(User account)
    {
        try
        {
            GlobalConfig.currentUser = UserManager.RecordSignIn(account.UserId) ?? account;
            return true;
        }
        catch (SqliteException e)
        {
            LogService.Error("Could not record the sign-in", e);
            return false;
        }
    }

    /// <summary>
    /// Signs in when the credentials are right and no password change is pending.
    /// <paramref name="type"/> is the app state (kept for existing callers).
    /// </summary>
    public static bool TryLogin(string username, string password, string type) =>
        SignIn(username, password, out _) == SignInResult.Succeeded;

    /// <summary>
    /// Finishes a sign-in held by <see cref="SignInResult.PasswordChangeRequired"/>: saves the new password
    /// (clearing the reset flag), records the sign-in and makes the account the current user.
    /// Throws <see cref="ArgumentException"/> or <see cref="InvalidOperationException"/> with a message to show.
    /// </summary>
    public static User CompletePasswordChange(User account, string currentPassword, string newPassword)
    {
        UserManager.ChangePassword(account.UserId, currentPassword, newPassword);
        var user = UserManager.RecordSignIn(account.UserId)
                   ?? throw new InvalidOperationException("The account no longer exists.");
        GlobalConfig.currentUser = user;
        return user;
    }

    /// <summary>Signs out: there is no current user until someone signs in again.</summary>
    public static void Logout() => GlobalConfig.currentUser = null;

    /// <summary>Raised when the signed-in account's details were changed (Settings or Admin page).</summary>
    public static event EventHandler? CurrentUserUpdated;

    public static void NotifyCurrentUserUpdated() => CurrentUserUpdated?.Invoke(null, EventArgs.Empty);
}
