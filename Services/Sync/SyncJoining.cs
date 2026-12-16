using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.Simulation;

namespace Olympus_2.Services.Sync;

/// <summary>
/// The first sync of a connected installation (OLY-19 §14, 3b W3): the founding upload when the service is empty, or joining a
/// service that already has records. Joining (decision 3A) replaces the database in this data folder, keeping the old one as a
/// "before joining" backup; the password is checked with the service before anything changes, and a join whose sign-in or first
/// pull fails puts the old database back. Either way everyone is signed out at the end (the accounts are the service's now).
/// </summary>
public static class SyncJoining
{
    /// <summary>True when the service already holds records (so this installation joins), false when it is empty (founding).</summary>
    public static async Task<bool> ServiceHasRecordsAsync(SyncContext context, CancellationToken cancel) =>
        (await new SyncClient(context).HelloAsync(cancel)).Seq > 0;

    /// <summary>
    /// The founding upload (§14.1, D166): this installation's records become the service's. Refused by the engine when the
    /// service already has records that this installation did not send. Returns the run's result.
    /// </summary>
    public static Task<SyncRunResult> FoundingUploadAsync(SyncContext context, CancellationToken cancel) =>
        Task.Run(() => SyncEngine.FoundingUploadAsync(context, cancel), cancel);

    /// <summary>
    /// Joins the service this installation is connected to as <paramref name="user"/> with <paramref name="password"/>. Call on the
    /// UI thread (the database swap and the restore raise the app's restore events there). Returns null when it worked (everyone is
    /// signed out), else the sentence to show; on a failure after the swap the old database is back.
    /// </summary>
    public static async Task<string?> JoinAsync(User user, string password, CancellationToken cancel, Uri? serverAddress = null)
    {
        Interlocked.Increment(ref _joins);
        try
        {
            return await JoinCoreAsync(user, password, cancel, serverAddress);
        }
        finally
        {
            Interlocked.Decrement(ref _joins);
        }
    }

    private static int _joins;

    /// <summary>
    /// A join is going on. Until it ends the database can hold only part of the service's records, so no scheduled run starts
    /// (<see cref="AppSync"/>) and nobody is signed out because their account is not there.
    /// </summary>
    public static bool IsJoining => Volatile.Read(ref _joins) > 0;

    private static async Task<string?> JoinCoreAsync(User user, string password, CancellationToken cancel, Uri? serverAddress)
    {
        if (user.Username is not { Length: > 0 } username) return "Sign in to Olympus first.";
        if (SimulationJobs.Jobs.Count > 0) return "A simulation is running. Wait for it to finish or cancel it, then join.";
        var cs = GlobalConfig.ConnectionString;
        var assets = GlobalConfig.assetsRoot;
        if ((serverAddress ?? SyncSettings.ServerAddress(cs)) is not { } address) return "Connect to the sync service first.";
        var deviceName = SyncSettings.DeviceName(cs);
        var tokens = AppSyncSetup.TokensFor(username);
        if (tokens is null) return "This computer's key store is not ready.";

        await Task.Run(AppSync.CancelRun, cancel);

        // 1. The password, checked with the service before anything here changes. The new device's token is held in memory until
        //    the swap has worked.
        var fresh = new MemoryTokenStore();
        if (AppSyncSetup.ContextFor(user, cs, assets, fresh, requireToken: false, address: address) is not { } check)
            return "Sync can't be set up while the database is locked.";
        if (await CallAsync(() => new SyncClient(check).SignInAsync(username, password, deviceName, cancel)) is { } refused) return refused;

        // 2. The device this computer registered at Connect is replaced by the new one.
        if (tokens.HasToken && AppSyncSetup.ContextFor(user, cs, assets, tokens, address: address) is { } old)
            await TryLogoutAsync(old);

        // 3. The swap: the old database is kept as "before joining".
        BackupInfo before;
        try
        {
            before = BackupService.ReplaceWithJoiningDatabase(DateTime.Now);
        }
        catch (JoinSwapException e)
        {
            LogService.Error("Sync: the database could not be replaced for joining", e);
            var said = PutBack(e.Before, "This computer's database could not be replaced.");
            await TryLogoutAsync(check);
            return said;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Nothing was replaced: the rights, background work that refused, or the copy could not be made.
            LogService.Error("Sync: joining stopped before the database was replaced", e);
            await TryLogoutAsync(check);
            return e is InvalidOperationException or UnauthorizedAccessException ? e.Message : "The copy of this computer's database could not be made. Nothing was changed.";
        }

        // 4. Sign-in kept, the first full pull, then this account's local password (2A), all on the new database.
        var problem = await FinishJoinAsync(user, username, password, cs, assets, address, deviceName, tokens, fresh.RefreshToken!, cancel);
        if (problem is null)
        {
            LogService.Info($"Sync: joined {address.Host} (previous database saved as {before.FileName})");
            BackupService.FinishReplacement(before);
            return null;
        }

        // The database first: a dead network or a key store that refuses must not delay or stop it.
        LogService.Warn($"Sync: joining failed ({problem}); putting back {before.FileName}");
        var answer = PutBack(before, problem);
        await TryLogoutAsync(AppSyncSetup.ContextFor(user, cs, assets, tokens, address: address) ?? check);
        ForgetToken(tokens);
        return answer;
    }

    /// <summary>
    /// At the start after a crash in the middle of a join: the database from before it goes back
    /// (<see cref="DatabaseEncryption.PutBackInterruptedJoin"/>), then the token of the join goes. Null when it worked.
    /// </summary>
    /// <param name="other">See <see cref="DatabaseEncryption.PutBackInterruptedJoin"/>.</param>
    /// <param name="typed">The same.</param>
    public static string? PutBackInterrupted(DateTime now, BackupInfo? other = null, string? typed = null)
    {
        var startedBy = DatabaseEncryption.InterruptedJoin?.Note.StartedBy;
        if (DatabaseEncryption.PutBackInterruptedJoin(now, other, typed) is { } problem) return problem;
        if (AppSyncSetup.TokensFor(startedBy) is { } tokens) ForgetToken(tokens);
        return null;
    }

    private static readonly TimeSpan LogoutLimit = TimeSpan.FromSeconds(10);

    /// <summary>Signs the device of a join out at the service, best effort: it never throws and never waits long.</summary>
    private static async Task TryLogoutAsync(SyncContext context)
    {
        try
        {
            using var limit = new CancellationTokenSource(LogoutLimit);
            await new SyncClient(context).LogoutAsync(limit.Token);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn("Sync: the device could not be signed out at the service", e);
        }
    }

    private static void ForgetToken(DeviceTokenStore tokens)
    {
        try
        {
            tokens.Save(null);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Warn("Sync: the token of the failed join could not be deleted", e);
        }
    }

    /// <summary>The old database goes back in place, whoever is signed in by now. Returns the sentence to show.</summary>
    private static string PutBack(BackupInfo before, string problem)
    {
        try
        {
            BackupService.PutBackBeforeJoining(before, DateTime.Now);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            LogService.Error("Sync: the database from before joining could not be put back", e);
            return $"Joining failed ({problem}), and the previous database could not be put back automatically. " +
                   $"Close Olympus and start it again: it then offers to put back \"{before.FileName}\".";
        }
        return $"Joining failed: {problem} The database is back as it was; connect again to retry.";
    }

    private static async Task<string?> FinishJoinAsync(User user, string username, string password, string cs, string assets, Uri address,
        string deviceName, DeviceTokenStore tokens, string refreshToken, CancellationToken cancel)
    {
        try
        {
            SyncSettings.Save(cs, address, deviceName);
            tokens.Save(refreshToken);
            if (AppSyncSetup.ContextFor(user, cs, assets, tokens, address: address) is not { } context)
                return "The new database could not be opened.";
            var result = await Task.Run(() => SyncEngine.RunAsync(context, cancel), cancel);
            if (!result.Succeeded) return result.Error ?? "The first sync did not finish.";
            using (var connection = Db.Open(cs))
                if (SyncStore.IsJoinPending(connection)) return "The first sync did not fetch everything.";
            if (!UserManager.StoreServerVerifiedPassword(username, password, cs))
                return $"The sync service has no Olympus account record for {username}. Connect from the computer that set up the service first.";
            return null;
        }
        catch (OperationCanceledException)
        {
            return "The first sync was stopped.";
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // Nothing may leave here as an exception: the caller then would not put the old database back.
            LogService.Error("Sync: joining failed on the new database", e);
            return e is Microsoft.Data.Sqlite.SqliteException ? "The new database could not be written." : "The first sync did not finish.";
        }
    }

    /// <summary>Calls the service: null when it worked, else the sentence to show (refusal, unreachable, timeout).</summary>
    internal static async Task<string?> CallAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (SyncRefusedException e)
        {
            LogService.Info($"Sync: refused ({e.Code})");
            return e.Message;
        }
        catch (HttpRequestException e)
        {
            LogService.Warn("Sync: the service could not be reached", e);
            return "The sync service could not be reached. Check the address and that this computer is online.";
        }
        catch (TaskCanceledException e)
        {
            LogService.Warn("Sync: the service did not answer in time", e);
            return "The sync service did not answer in time.";
        }
    }
}
