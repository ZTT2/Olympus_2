using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;

namespace Olympus_2.Services.Sync;

/// <summary>
/// Opening an image series whose files are on the sync service but not on this computer yet (D-5, D201): the viewer calls
/// <see cref="RunAsync"/> first, which downloads them as the signed-in account (a client account only gets a series it may
/// see: the service checks). Offline, or with this account not connected, the series is <i>Not available offline</i>.
/// </summary>
public static class SeriesDownload
{
    public const string NotAvailableOffline =
        "Not available offline: this series' images are on the sync service and download when this computer is online and connected.";

    public const string SomeFilesFailed = "Some of this series' images could not be downloaded; they are shown as missing.";

    /// <summary>True when some of the series' files wait on the sync service (or failed and may be tried again).</summary>
    public static bool Needed(ImageSeries series)
    {
        if (series.NotDownloaded) return true;
        try
        {
            return SyncFiles.SeriesState(GlobalConfig.ConnectionString, series.Uid) is SyncFiles.NotDownloaded or SyncFiles.Missing;
        }
        catch (SqliteException e)
        {
            LogService.Warn("Could not read whether an image series is downloaded", e);
            return false;
        }
    }

    /// <summary>
    /// Downloads the series' files; <paramref name="progress"/> gets the fraction done (0 to 1). Null when every file is here,
    /// else the sentence to show (offline, or some files failed).
    /// </summary>
    public static async Task<string?> RunAsync(ImageSeries series, IProgress<double>? progress, CancellationToken cancel = default)
    {
        var context = AppSyncSetup.ContextFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot);
        if (context is null) return NotAvailableOffline;
        try
        {
            await Task.Run(() => SyncFiles.DownloadSeriesAsync(context, series.Uid, progress, cancel), cancel).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or TimeoutException or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            LogService.Warn("Could not download an image series", e);
            return NotAvailableOffline;
        }
        catch (SyncRefusedException e)
        {
            LogService.Info($"Image series download refused ({e.Code})");
            return e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            LogService.Warn("Could not save a downloaded image series", e);
            return SomeFilesFailed;
        }

        return SyncFiles.SeriesState(GlobalConfig.ConnectionString, series.Uid) is null or SyncFiles.Present ? null : SomeFilesFailed;
    }
}
