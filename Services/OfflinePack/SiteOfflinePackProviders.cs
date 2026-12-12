using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Sync;

namespace Olympus_2.Services.OfflinePack;

/// <summary>
/// The Site Workspace's own offline pack providers (shared block #24): a sync run first (so the site's records are current), then
/// the site's files (site documents, attached unit reports, floor map drawings) and the units' image series, downloaded now so
/// they open without a connection on site.
/// </summary>
public static class SiteOfflinePackProviders
{
    public static void RegisterDefaults()
    {
        OfflinePacks.Register(new SyncRunProvider());
        OfflinePacks.Register(new SiteFilesProvider());
        OfflinePacks.Register(new ImageSeriesProvider());
    }

    /// <summary>Sends this computer's changes and fetches everyone else's (a sync run), when this computer syncs.</summary>
    private sealed class SyncRunProvider : IOfflinePackProvider
    {
        public string Key => "sync.run";
        public string Title => "Latest data";
        public int Order => 0;

        public async Task<OfflinePackPart> PrepareAsync(OfflinePackScope scope, IProgress<string>? progress, CancellationToken cancel)
        {
            if (AppSyncSetup.ScheduledContextFor(GlobalConfig.currentUser, GlobalConfig.ConnectionString, GlobalConfig.assetsRoot) is null)
                return new OfflinePackPart(Key, Title, 1, 0, Array.Empty<string>());   // a computer that does not sync has everything already
            var result = await AppSync.Scheduler.RunOnceAsync(cancel).ConfigureAwait(false);
            if (result is null) return new OfflinePackPart(Key, Title, 0, 1, new[] { "Could not reach the sync service: the data is as of the last sync." });
            return result.Succeeded
                ? new OfflinePackPart(Key, Title, 1, 0, Array.Empty<string>())
                : new OfflinePackPart(Key, Title, 0, 1, new[] { $"The sync run did not finish: {result.Error}" });
        }
    }

    /// <summary>The site's files on this computer: site documents, attached unit reports and floor map drawings.</summary>
    private sealed class SiteFilesProvider : IOfflinePackProvider
    {
        public string Key => "site.files";
        public string Title => "Site files";
        public int Order => 10;

        public Task<OfflinePackPart> PrepareAsync(OfflinePackScope scope, IProgress<string>? progress, CancellationToken cancel) => Task.Run(() =>
        {
            var files = new List<(string Name, bool Here)>();
            files.AddRange(SiteDocumentManager.ForSite(scope.SiteId).Where(d => !string.IsNullOrWhiteSpace(d.FilePath))
                .Select(d => (d.Title ?? "Document", d.ResolvedFile is not null)));
            files.AddRange(UnitReportManager.GetReportsForSite(scope.SiteId).Where(r => !string.IsNullOrWhiteSpace(r.FilePath))
                .Select(r => (r.Title ?? "Report", r.ResolvedFile is not null)));
            files.AddRange(FloorMapManager.ForSite(scope.SiteId).Maps.Where(m => !string.IsNullOrWhiteSpace(m.FilePath))
                .Select(m => ("Floor map " + m.Floor, m.ResolvedFile is not null)));
            var missing = files.Where(f => !f.Here).Select(f => f.Name).ToList();
            return new OfflinePackPart(Key, Title, files.Count - missing.Count, missing.Count,
                missing.Count == 0 ? Array.Empty<string>() : new[] { $"Not on this computer: {string.Join(", ", missing.Take(5))}{(missing.Count > 5 ? " …" : "")}" });
        }, cancel);
    }

    /// <summary>The units' image series, downloaded from the sync service when some of their files are not here.</summary>
    private sealed class ImageSeriesProvider : IOfflinePackProvider
    {
        public string Key => "site.images";
        public string Title => "Image series";
        public int Order => 20;

        public async Task<OfflinePackPart> PrepareAsync(OfflinePackScope scope, IProgress<string>? progress, CancellationToken cancel)
        {
            var series = scope.UnitIds.SelectMany(ImageSeriesManager.ForUnit).ToList();
            var ready = 0;
            var problems = new List<string>();
            foreach (var s in series)
            {
                cancel.ThrowIfCancellationRequested();
                if (!SeriesDownload.Needed(s))
                {
                    ready++;
                    continue;
                }

                progress?.Report($"Downloading {s.SeriesDescription ?? "an image series"}");
                if (await SeriesDownload.RunAsync(s, null, cancel).ConfigureAwait(false) is { } problem) problems.Add(problem);
                else ready++;
            }

            return new OfflinePackPart(Key, Title, ready, series.Count - ready, problems.Distinct().ToList());
        }
    }
}
