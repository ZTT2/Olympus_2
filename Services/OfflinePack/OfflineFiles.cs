using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services.Sync;

namespace Olympus_2.Services.OfflinePack;

/// <summary>
/// Fetches the files of synced records that are not on this computer yet (shared block #24): what an offline pack provider calls when
/// some of its files are missing. A file download of the sync service (<see cref="SyncFiles.DownloadAsync"/>) as the signed-in account;
/// null when it ran, else the sentence to show (offline, not connected, refused).
/// </summary>
public static class OfflineFiles
{
    public const string NotConnected = "Not connected to the sync service: the missing files download with the next sync.";

    /// <summary>Lets tests replace the download (null: the real one).</summary>
    internal static Func<CancellationToken, Task<string?>>? Override { get; set; }

    public static async Task<string?> FetchMissingAsync(CancellationToken cancel)
    {
        if (Override is { } fake) return await fake(cancel).ConfigureAwait(false);
        var context = AppSyncSetup.ContextFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot);
        if (context is null) return NotConnected;
        try
        {
            await Task.Run(() => SyncFiles.DownloadAsync(context, new SyncClient(context), cancel), cancel).ConfigureAwait(false);
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or TimeoutException or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            LogService.Warn("Offline pack: could not download the missing files", e);
            return "Could not reach the sync service: the missing files download when this computer is online.";
        }
        catch (SyncRefusedException e)
        {
            LogService.Info($"Offline pack: file download refused ({e.Code})");
            return e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            LogService.Warn("Offline pack: could not save a downloaded file", e);
            return "Some files could not be saved on this computer.";
        }
    }
}
