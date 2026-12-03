using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Sync;

/// <summary>What <see cref="SyncSignIn.TryAsync"/> did.</summary>
/// <param name="PasswordStored">The service accepted the password and it is now this account's local one: sign in locally again.</param>
/// <param name="Problem">Why the service did not accept it (wrong password, a forced change, unreachable); null when not tried.</param>
public sealed record OnlineSignInResult(bool PasswordStored, string? Problem);

/// <summary>
/// Online sign-in on a joined installation (3b decision 2A, OLY-19 §10.3): an account pulled from the service has an unusable local
/// password (passwords never sync), and one changed on another computer still has the old one here. When the local check fails on
/// a joined, connected installation for an account that exists here, the password is checked with the service: that signs the
/// account in to the service (its own device and token on this computer, as Connect does) and stores the password as the local
/// one, so the next sign-in, offline too, is local. Unknown usernames are never sent: the account must have synced here first.
/// </summary>
public static class SyncSignIn
{
    public static async Task<OnlineSignInResult> TryAsync(string username, string password, CancellationToken cancel = default)
    {
        var cs = GlobalConfig.ConnectionString;
        if (!AppSyncSetup.IsJoined(cs) || SyncSettings.ServerAddress(cs) is not { } address) return new(false, null);
        if (UserManager.GetUsers().Find(u => u.Username == username) is not { } user) return new(false, null);
        var tokens = AppSyncSetup.TokensFor(username);
        if (tokens is null || AppSyncSetup.ContextFor(user, cs, GlobalConfig.assetsRoot, tokens, requireToken: false, address: address) is not { } context)
            return new(false, null);

        var problem = await SyncJoining.CallAsync(() => new SyncClient(context).SignInAsync(username, password, SyncSettings.DeviceName(cs), cancel));
        if (problem is not null) return new(false, problem);
        if (!UserManager.StoreServerVerifiedPassword(username, password, cs)) return new(false, null);
        LogService.Info("Sync: an account's password was checked with the sync service and stored here");
        return new(true, null);
    }
}
