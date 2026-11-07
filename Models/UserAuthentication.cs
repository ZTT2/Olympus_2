using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>What happened when someone tried to sign in.</summary>
public enum SignInResult
{
    /// <summary>Wrong username or password (or the database could not be read).</summary>
    Failed,

    /// <summary>Signed in: <see cref="GlobalConfig.currentUser"/> is the account.</summary>
    Succeeded,

    /// <summary>
    /// The password was right, but the account's reset flag is set: nobody is signed in until a new password
    /// is chosen (<see cref="UserAuthentication.CompletePasswordChange"/>).
    /// </summary>
    PasswordChangeRequired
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
        account = null;
        try
        {
            account = new UserManager().Authenticate(username, password);
        }
        catch (SqliteException e)
        {
            Console.WriteLine(e.Message);
            return SignInResult.Failed;
        }

        if (account is null) return SignInResult.Failed;
        if (account.PasswordResetRequired) return SignInResult.PasswordChangeRequired;
        GlobalConfig.currentUser = account;
        return SignInResult.Succeeded;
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
        var manager = new UserManager();
        manager.ChangePassword(account.UserId, currentPassword, newPassword);
        var user = manager.RecordSignIn(account.UserId)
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
