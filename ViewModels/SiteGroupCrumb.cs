using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One step of the path above a list that shows site groups first (<c>Views/Shared/SiteGroupTrail</c>); <see cref="Open"/> is null for the level on screen.</summary>
public sealed record SiteGroupCrumb(string Name, bool IsFirst, IRelayCommand? Open)
{
    /// <summary>The group's key, for its picture; null for the top.</summary>
    public string? Key { get; init; }

    public bool IsLink => Open is not null;
    public bool IsCurrent => Open is null;
    public bool ShowsSeparator => !IsFirst;
    public string AccessibleName => IsLink ? $"Go up to {Name}" : $"{Name}, shown now";

    public static IReadOnlyList<SiteGroupCrumb> Of(SiteGroupLevel level, Action<string?> open) =>
        level.Path.Select((step, i) => new SiteGroupCrumb(step.Name, i == 0, i == level.Path.Count - 1 ? null : new RelayCommand(() => open(step.Key))) { Key = step.Key }).ToList();
}

/// <summary>A site group's card on the site cards page: how many sites it holds and what needs attention in them.</summary>
public sealed record SiteGroupCard(string Key, string Name, string Above, string CountText, string? ChipText, ChipKind ChipKind, IRelayCommand Open)
{
    public bool HasAbove => Above.Length > 0;
    public bool IsPass => ChipKind == ChipKind.Pass;
    public bool IsError => ChipKind == ChipKind.Error;
    public string AccessibleName => string.Join(", ", new[] { "Open " + Name, Above, CountText, ChipText }.Where(p => !string.IsNullOrEmpty(p)));
}
