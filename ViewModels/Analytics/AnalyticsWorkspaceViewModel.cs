using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Models.Analytics;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Analytics;

/// <summary>One panel's chip (shown or hidden) and its built card.</summary>
public sealed partial class AnalyticsPanelSlot : ObservableObject
{
    private readonly Action _changed;

    internal AnalyticsPanelSlot(IAnalyticsPanel panel, bool isShown, Action changed)
    {
        Panel = panel;
        _isShown = isShown;
        _changed = changed;
    }

    public IAnalyticsPanel Panel { get; }

    public string Title => Panel.Title;

    /// <summary>The chip is on: the card is shown.</summary>
    [ObservableProperty] private bool _isShown;

    partial void OnIsShownChanged(bool value) => _changed();

    [ObservableProperty] private AnalyticsCard? _card;

    /// <summary>The card's bars, each with its share of the longest (for the bar's length).</summary>
    public IReadOnlyList<AnalyticsBarRow> Rows => Card is null ? [] : AnalyticsBarRow.From(Card.Bars);

    partial void OnCardChanged(AnalyticsCard? value) => OnPropertyChanged(nameof(Rows));
}

/// <summary>One bar as drawn: its label, text, a one-part <see cref="MiniBar"/> and the longest value it is drawn against.</summary>
public sealed record AnalyticsBarRow(string Label, string ValueText, IReadOnlyList<BarPart> Parts, double Maximum, string? Tip)
{
    public static IReadOnlyList<AnalyticsBarRow> From(IReadOnlyList<AnalyticsBar> bars)
    {
        var max = bars.Count == 0 ? 0 : bars.Max(b => b.Value);
        return bars.Select(b => new AnalyticsBarRow(b.Label, b.ValueText, [new BarPart(Math.Max(0, b.Value), b.Tone)], max, b.Tip ?? $"{b.Label}: {b.ValueText}")).ToList();
    }
}

/// <summary>
/// An analytics workspace (shared block #18): a page's <see cref="IAnalyticsPanel"/>s as chips (which are shown) and cards. The page
/// calls <see cref="Refresh"/> when its data changes; only shown panels are built. Which panels are shown is kept with the page's
/// saved view through <see cref="Capture"/> and <see cref="Apply"/>.
/// </summary>
public sealed class AnalyticsWorkspaceViewModel : ObservableObject
{
    public AnalyticsWorkspaceViewModel(IEnumerable<IAnalyticsPanel> panels)
    {
        foreach (var panel in panels) Slots.Add(new AnalyticsPanelSlot(panel, true, Refresh));
    }

    /// <summary>Every panel, in the page's order.</summary>
    public ObservableCollection<AnalyticsPanelSlot> Slots { get; } = new();

    /// <summary>The shown panels' cards.</summary>
    public IEnumerable<AnalyticsPanelSlot> ShownSlots => Slots.Where(s => s.IsShown);

    public bool HasNoneShown => Slots.All(s => !s.IsShown);

    /// <summary>Builds the shown panels' cards again (a panel that throws shows its error instead of breaking the others).</summary>
    public void Refresh()
    {
        foreach (var slot in Slots.Where(s => s.IsShown))
        {
            try
            {
                slot.Card = slot.Panel.Build();
            }
            catch (Exception e)
            {
                LogService.Error($"Analytics panel {slot.Panel.Key} failed", e);
                slot.Card = new AnalyticsCard(slot.Title, string.Empty, [], EmptyText: "Could not work this out.");
            }
        }
        OnPropertyChanged(nameof(ShownSlots));
        OnPropertyChanged(nameof(HasNoneShown));
    }

    /// <summary>The keys of the shown panels, for a saved view.</summary>
    public string Capture() => string.Join(",", Slots.Where(s => s.IsShown).Select(s => s.Panel.Key));

    /// <summary>Shows exactly the panels <see cref="Capture"/> named (unknown keys are ignored).</summary>
    public void Apply(string? keys)
    {
        if (keys is null) return;
        var set = keys.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
        foreach (var slot in Slots) slot.IsShown = set.Contains(slot.Panel.Key);
    }
}
