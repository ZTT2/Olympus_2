using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Models.Cbt;

/// <summary>How many of a kept CBT section's files are on this computer (CBT.18).</summary>
public readonly record struct CbtKeepState(int Files, int Missing)
{
    /// <summary>Every file of the section is here (a section without files is ready too).</summary>
    public bool IsReady => Missing == 0;

    public int Present => Files - Missing;
}

/// <summary>
/// CBT sections kept on this computer (CBT.18; glossary: Keep on this computer): the sections whose files the offline pack downloads in
/// advance (shared block #24, <see cref="Services.OfflinePack.CbtOfflinePackProvider"/>), so they open without a connection on a
/// visit. A choice of this computer, not of an account and never synced: AppSettings key <see cref="SettingKey"/> holds the section
/// IDs joined with ",". A kept section shows a Ready pill once all its files (its blocks', addenda's and attachments', at any depth)
/// are here.
/// </summary>
public static class CbtKeep
{
    public const string SettingKey = "Cbt.KeepOnComputer";

    /// <summary>The kept section IDs; empty when none (or no settings table).</summary>
    public static HashSet<int> Ids()
    {
        try
        {
            return Parse(AppSettings.Get(SettingKey));
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the CBT sections kept on this computer", e);
            return [];
        }
    }

    /// <summary>Keeps a section on this computer or stops keeping it.</summary>
    public static void Set(int sectionId, bool keep)
    {
        var ids = Ids();
        if (keep ? !ids.Add(sectionId) : !ids.Remove(sectionId)) return;
        using var connection = Db.Open();
        AppSettings.Set(connection, SettingKey, Format(ids));
    }

    internal static HashSet<int> Parse(string? text) =>
        (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(t => int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0)
        .Where(id => id > 0).ToHashSet();

    internal static string Format(IEnumerable<int> ids) =>
        string.Join(",", ids.OrderBy(i => i).Select(i => i.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The items with a file under a section, at any depth (pure).</summary>
    public static List<CbtNode> FilesUnder(IReadOnlyList<CbtNode> all, int sectionId) =>
        CbtLibrary.Subtree(all, sectionId).Where(n => n.Id != sectionId && CbtKinds.HasFile(n.Kind) && !string.IsNullOrWhiteSpace(n.FilePath)).ToList();

    /// <summary>A section's files and how many are not here (pure but for the file checks).</summary>
    public static CbtKeepState StateOf(IReadOnlyList<CbtNode> all, int sectionId)
    {
        var files = FilesUnder(all, sectionId);
        return new CbtKeepState(files.Count, files.Count(f => f.FileMissing));
    }

    /// <summary>Every file of every kept section that still exists (each once).</summary>
    public static List<CbtNode> KeptFiles(IReadOnlyList<CbtNode> all, IReadOnlySet<int> kept) =>
        kept.Where(id => all.Any(n => n.Id == id && n.IsSection))
            .SelectMany(id => FilesUnder(all, id)).DistinctBy(n => n.Id).ToList();
}
