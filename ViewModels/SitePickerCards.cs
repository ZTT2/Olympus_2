using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The site picker's cards of a page (Equipment Manager and Client Report Viewer, Shielding): the cards, the states of
/// the drop-down and the state chosen in it, the summary line and the card photos. The page keeps its own filter text,
/// access rules and card content: it passes a card builder in and asks for a <see cref="Rebuild"/> whenever its sites
/// or its filter text change. The photos come from <see cref="PhotoLoader"/>'s cache (keyed by path, file time and
/// size, so a photo overwritten on disk shows on the next rebuild); this class keeps no photos of its own.
/// </summary>
internal sealed class SitePickerCards
{
    /// <summary>Width the card photos are decoded to (the photo strip is about 400 px wide).</summary>
    internal const int PhotoWidth = 640;

    private readonly Func<Sites, IImage?, SiteCard> _buildCard;
    private readonly Action<string> _changed;
    private readonly CardPhotoLoads _photos;

    /// <summary>The stored photo path of each card's site, by site id (for the photos that arrive later).</summary>
    private readonly Dictionary<int, string?> _photoPaths = new();

    /// <param name="buildCard">Builds the page's card for a site, with the photo already decoded (null: the placeholder until it arrives).</param>
    /// <param name="changed">Told the name of <see cref="States"/>, <see cref="SelectedState"/> or <see cref="SummaryText"/> when it changes.</param>
    public SitePickerCards(Func<Sites, IImage?, SiteCard> buildCard, Action<string> changed)
    {
        _buildCard = buildCard;
        _changed = changed;
        _photos = new CardPhotoLoads(PhotoWidth, ApplyPhoto);
    }

    /// <summary>The cards: the sites shown after the filter text and the state, in name order.</summary>
    public BulkObservableCollection<SiteCard> Cards { get; } = new();

    /// <summary>The states that have sites the page may show (the picker's drop-down adds "All states").</summary>
    public IReadOnlyList<string> States { get; private set; } = Array.Empty<string>();

    /// <summary>The state the picker shows; null for every state.</summary>
    public string? SelectedState { get; private set; }

    /// <summary>The site groups of the drop-down; the page gives it the tree (<see cref="SiteGroupChoice.Use"/>) and shows the box.</summary>
    public SiteGroupChoice Groups { get; } = new();

    /// <summary>What the picker shows: "state · facility · N sites", the state and facility only when all cards share them.</summary>
    public string SummaryText { get; private set; } = string.Empty;

    /// <summary>Chooses the state (blank for every state); false when it was already chosen. The page then rebuilds.</summary>
    public bool SetState(string? value)
    {
        var state = string.IsNullOrWhiteSpace(value) ? null : value;
        if (state == SelectedState) return false;
        SelectedState = state;
        _changed(nameof(SelectedState));
        return true;
    }

    /// <summary>True when the site is in the chosen state (always, for every state).</summary>
    public bool IsInState(Sites s) =>
        SelectedState is null || string.Equals(s.State?.Trim(), SelectedState, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>
    /// Rebuilds the states, the cards, the summary and the photo loads from the page's sites and its filter text, and
    /// returns the sites shown. A chosen state no site has any more (after a reload) is dropped, so the drop-down's
    /// "All states" and the cards agree.
    /// </summary>
    /// <param name="listed">The sites that get a card (Show site groups first: those of the level); null for every site shown.</param>
    public IReadOnlyList<Sites> Rebuild(IReadOnlyList<Sites> sites, Func<Sites, bool> matchesText, IReadOnlySet<int>? listed = null)
    {
        var states = sites.Select(s => s.State?.Trim()).Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
        // Only a real change replaces the list: the drop-down is rebuilt from it, and not while the user is choosing.
        if (!states.SequenceEqual(States))
        {
            States = states;
            _changed(nameof(States));
        }

        if (SelectedState is not null && !states.Contains(SelectedState, StringComparer.CurrentCultureIgnoreCase))
        {
            SelectedState = null;
            _changed(nameof(SelectedState));
        }

        var shown = sites.Where(s => matchesText(s) && IsInState(s) && Groups.Keep(s.SiteID)).ToList();
        _photoPaths.Clear();
        var cards = new List<SiteCard>();
        foreach (var s in shown.Where(s => s.SiteID is { } id && listed?.Contains(id) != false).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            _photoPaths[s.SiteID!.Value] = s.PhotoPath;
            cards.Add(_buildCard(s, _photos.Cached(s.PhotoPath)));
        }

        Cards.ReplaceAll(cards);

        string? Shared(Func<Sites, string?> field)
        {
            var values = shown.Select(s => field(s)?.Trim()).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
            return values.Count == 1 && !string.IsNullOrWhiteSpace(values[0]) ? values[0] : null;
        }

        var summary = shown.Count == 0
            ? string.Empty
            : string.Join(" · ", new[] { Shared(s => s.State), Shared(s => s.FacilityName), shown.Count.Plural("site") }
                .Where(p => p is not null));
        if (summary != SummaryText)
        {
            SummaryText = summary;
            _changed(nameof(SummaryText));
        }

        _photos.Load(cards.Select(c => (_photoPaths[c.Id], c.Photo is not null)));
        return shown;
    }

    /// <summary>A photo has arrived: every card of a site with that stored path (shown with its placeholder until now) gets it.</summary>
    private void ApplyPhoto(string path, Bitmap photo)
    {
        for (var i = 0; i < Cards.Count; i++)
            if (_photoPaths.TryGetValue(Cards[i].Id, out var p) && string.Equals(p, path, StringComparison.OrdinalIgnoreCase))
                Cards[i] = Cards[i] with { Photo = photo };
    }
}
