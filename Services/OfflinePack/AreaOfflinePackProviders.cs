using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;
using Olympus_2.Models.Documents;

namespace Olympus_2.Services.OfflinePack;

/// <summary>
/// The field pack's part of an offline pack (RES.17, shared block #24): the documents of the reference models of the site's units,
/// downloaded now when some are not on this computer, so their manuals and specifications open on site. A web link has nothing to
/// download; a file linked on a network share is not counted (it is not synced).
/// </summary>
public sealed class FieldPackOfflinePackProvider : IOfflinePackProvider
{
    public string Key => "resources.fieldpack";
    public string Title => "Reference documents";
    public int Order => 30;

    public async Task<OfflinePackPart> PrepareAsync(OfflinePackScope scope, IProgress<string>? progress, CancellationToken cancel)
    {
        var files = await Task.Run(() => FilesOf(scope), cancel).ConfigureAwait(false);
        return await OfflinePackFiles.PrepareAsync(Key, Title, files, d => d.FileMissing, d => d.Title ?? d.FileName, progress, cancel)
            .ConfigureAwait(false);
    }

    private static List<ResourceItem> FilesOf(OfflinePackScope scope)
    {
        var wanted = scope.UnitIds.ToHashSet();
        var units = EquipmentManager.GetUnitsOfSite(scope.SiteId).Where(u => u.id is { } id && wanted.Contains(id));
        return FieldPack.Plan(units, ReferenceDataManager.GetReferenceModels(), ReferenceDataManager.GetResources()).Files
            .Where(d => !d.IsNetworkLink).ToList();
    }
}

/// <summary>
/// The CBT part of an offline pack (CBT.18, shared block #24): the files of the CBT sections kept on this computer
/// (<see cref="CbtKeep"/>), whatever site the pack is for, downloaded now when some are missing.
/// </summary>
public sealed class CbtOfflinePackProvider : IOfflinePackProvider
{
    public string Key => "cbt.kept";
    public string Title => "CBT sections kept on this computer";
    public int Order => 40;

    public Task<OfflinePackPart> PrepareAsync(OfflinePackScope scope, IProgress<string>? progress, CancellationToken cancel) => PrepareAsync(progress, cancel);

    /// <summary>Downloads the kept sections' missing files (also what Keep on This Computer starts at once).</summary>
    public async Task<OfflinePackPart> PrepareAsync(IProgress<string>? progress, CancellationToken cancel)
    {
        var files = await Task.Run(() => CbtKeep.KeptFiles(CbtLibrary.GetAll(), CbtKeep.Ids()), cancel).ConfigureAwait(false);
        return await OfflinePackFiles.PrepareAsync(Key, Title, files, n => n.FileMissing, n => n.Title, progress, cancel).ConfigureAwait(false);
    }
}

/// <summary>The shared step of the providers above: count the files, fetch the missing ones once, count again.</summary>
public static class OfflinePackFiles
{
    public static async Task<OfflinePackPart> PrepareAsync<T>(string key, string title, IReadOnlyList<T> files, Func<T, bool> missing,
        Func<T, string> name, IProgress<string>? progress, CancellationToken cancel)
    {
        string? fetchProblem = null;
        if (files.Any(missing))
        {
            progress?.Report($"Downloading {title.ToLowerInvariant()}");
            fetchProblem = await OfflineFiles.FetchMissingAsync(cancel).ConfigureAwait(false);
        }
        var stillMissing = files.Where(missing).Select(name).ToList();
        var problems = new List<string>();
        if (stillMissing.Count > 0)
        {
            if (fetchProblem is not null) problems.Add(fetchProblem);
            problems.Add($"Not on this computer: {string.Join(", ", stillMissing.Take(5))}{(stillMissing.Count > 5 ? " …" : "")}");
        }
        return new OfflinePackPart(key, title, files.Count - stillMissing.Count, stillMissing.Count, problems.Distinct().ToList());
    }
}
