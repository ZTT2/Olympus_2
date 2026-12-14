using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Signing in with a sync server from the sign-in screen (Zack, 2026-12-13): on a new computer, a person signs in with their own
/// sync account and server address, and the computer joins that service (as Administration › Multi-user Sync › Join does), with
/// no local administrator. Safe by design:
/// <list type="bullet">
/// <item>Offered only on a new database (<see cref="IsOffered"/>): no server address, never joined, and only the untouched default
/// administrator. A computer with its own records joins only through an administrator in Administration › Multi-user Sync.</item>
/// <item>The address must be <c>https://</c> (<see cref="SyncSettings.Normalise"/>); the certificate is checked as for every sync call.</item>
/// <item>The service checks the password before anything here changes, and it is never founded from here: an empty service has no
/// account record for the person, so the join fails and the new database is put back as it was.</item>
/// <item>Nothing on the service changes but this computer's own device sign-in: the service's settings stay its administrators'.</item>
/// </list>
/// </summary>
public static class SyncServerSignIn
{
    /// <summary>The live sync service (D339), filled in on the sign-in screen.</summary>
    public const string DefaultServer = "https://sync.olympusmedicalphysics.com";

    /// <summary>
    /// True when this computer can join a sync service from the sign-in screen: no server address saved, the database has never
    /// joined one, and its only account is the default administrator that nobody has signed in with yet. False when anything
    /// can't be read now (a locked or busy database).
    /// </summary>
    public static bool IsOffered(string connectionString)
    {
        try
        {
            if (DatabaseEncryption.IsLocked || SyncSettings.ServerAddress(connectionString) is not null) return false;
            using var connection = Db.Open(connectionString);
            if (SyncStore.IsJoined(connection)) return false;
            var accounts = Db.ScalarLong(connection, "SELECT COUNT(*) FROM Users");
            var untouchedAdmin = Db.ScalarLong(connection,
                "SELECT COUNT(*) FROM Users WHERE Username = $u COLLATE NOCASE AND PasswordResetFlag = 1",
                ("$u", EquipmentManager.DefaultAdminUsername));
            return accounts == 1 && untouchedAdmin == 1;
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException or System.IO.IOException)
        {
            LogService.Warn("Sync: could not check whether this computer can join from the sign-in screen", e);
            return false;
        }
    }

    /// <summary>
    /// Joins the service at <paramref name="typedAddress"/> as <paramref name="username"/>: the database is replaced by the
    /// service's records and the person's service password becomes their password here, so a normal sign-in follows. Call on the
    /// UI thread (as <see cref="SyncJoining.JoinAsync"/>). Returns null when it worked, else the sentence to show; on a failure
    /// nothing here has changed.
    /// </summary>
    public static async Task<string?> JoinAsync(string? typedAddress, string username, string password, CancellationToken cancel)
    {
        var cs = GlobalConfig.ConnectionString;
        if (!IsOffered(cs)) return "This computer already has its own records. An administrator joins it to a sync server in Administration › Multi-user Sync.";
        if (SyncSettings.Normalise(typedAddress, out var address) is { } why) return why;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password)) return "Enter your username and password.";

        // The address is saved only into the joined database: on any failure this one stays as it was, without an address.
        string? problem;
        try
        {
            // Stands in for the person until the service's records (with their account) are here; never saved.
            var person = new User { UserId = 0, Username = username.Trim(), AccessLevel = AccessLevels.Physicist };
            problem = await SyncJoining.JoinAsync(person, password, cancel, address);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogService.Error("Sync: joining from the sign-in screen failed", e);
            problem = "Could not join the sync server. Try again in a moment.";
        }
        catch (OperationCanceledException)
        {
            problem = "Sign-in stopped: the sync server did not answer. Try again in a moment.";
        }

        if (problem is null)
        {
            LogService.Info($"Sync: this computer joined {address!.Host} from the sign-in screen as {username.Trim()}");
            return null;
        }

        return problem;

    }
}
