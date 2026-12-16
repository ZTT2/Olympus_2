using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Models.Help;

/// <summary>One thing that changed: what it is, what it does for the reader, and the page where it is.</summary>
public sealed record WhatsNewItem(string Title, string Text, ApplicationPageNames Page);

/// <summary>What one version changed. <see cref="Fixes"/> are short sentences behind Details.</summary>
public sealed record WhatsNewVersion(Version Version, IReadOnlyList<WhatsNewItem> Items, IReadOnlyList<string> Fixes);

/// <summary>
/// What's New (Q24, glossary: what's new): the changes of each version in plain words, from <c>WhatsNew/whats-new.json</c> in the app.
/// A version adds its entry in the same change that raises the version number. Never for client accounts, and an account sees
/// only the changes of pages it may open.
/// </summary>
public static class WhatsNew
{
    public const string ResourceName = "WhatsNew.whats-new.json";

    private static readonly Lazy<IReadOnlyList<WhatsNewVersion>> Loaded = new(Read);

    /// <summary>Every version with an entry, newest first.</summary>
    public static IReadOnlyList<WhatsNewVersion> All => Loaded.Value;

    /// <summary>
    /// What <paramref name="user"/> sees after an update from <paramref name="seen"/> (null: every entry) to <paramref name="current"/>.
    /// Nothing for a client, and no version without something the account can open.
    /// </summary>
    public static List<WhatsNewVersion> For(User? user, Version? seen, Version current)
    {
        if (user is null || !IsFor(user)) return [];
        var pages = SearchActions.Pages.Where(p => p.CanOpen(user)).Select(p => p.Page).ToHashSet();
        return All.Where(v => v.Version <= current && (seen is null || v.Version > seen))
            .Select(v => v with { Items = v.Items.Where(i => pages.Contains(i.Page)).ToList() })
            .Where(v => v.Items.Count > 0).ToList();
    }

    /// <summary>Administrators, physicists and trainees; never a client.</summary>
    public static bool IsFor(User user) => !ClientAccess.IsClient(user);

    private sealed record StoredItem(string Page, string Title, string Text);

    private sealed record StoredVersion(string Version, List<StoredItem> Items, List<string>? Fixes);

    private static IReadOnlyList<WhatsNewVersion> Read()
    {
        using var stream = typeof(WhatsNew).Assembly.GetManifestResourceStream(ResourceName) ?? throw new FileNotFoundException(ResourceName);
        var stored = JsonSerializer.Deserialize<List<StoredVersion>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        return stored.Select(v => new WhatsNewVersion(Version.Parse(v.Version),
                v.Items.Select(i => new WhatsNewItem(i.Title, i.Text, Enum.Parse<ApplicationPageNames>(i.Page))).ToList(), v.Fixes ?? []))
            .OrderByDescending(v => v.Version).ToList();
    }
}
