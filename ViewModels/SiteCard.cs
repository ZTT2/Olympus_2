using Avalonia.Media;

namespace Olympus_2.ViewModels;

/// <summary>The state a site card's chip shows (never colour only: the chip carries an icon and a word).</summary>
public enum ChipKind
{
    None,
    Pass,
    Warning,
    Error
}

/// <summary>
/// One card of the site picker (<see cref="Olympus_2.Views.SitePicker"/>): the site's photo, name and address, the
/// page's count for the site and an optional status chip. The page builds the cards from the sites it may show,
/// already filtered; the card only displays them.
/// </summary>
/// <param name="Id">The site id; the open command receives the card and opens this site.</param>
/// <param name="Address">Street, city, state and ZIP, as far as they are known.</param>
/// <param name="Photo">The site photo, or null for the placeholder.</param>
/// <param name="CountText">The page's count for the site ("5 units", "3 designs").</param>
/// <param name="ChipText">The chip's word ("1 overdue", "All up to date"); null for no chip.</param>
/// <param name="NotSynced">The site changed on this computer and is not on the sync service yet (the Not synced badge).</param>
public sealed record SiteCard(
    int Id,
    string Name,
    string Address,
    string? State,
    string? Facility,
    string? Shortcode,
    IImage? Photo,
    string CountText,
    string? ChipText,
    ChipKind ChipKind,
    bool NotSynced = false)
{
    /// <summary>The site groups the site is in, on a hit of the filter text (Show site groups first); null for no line.</summary>
    public string? GroupPath { get; init; }

    public bool HasPhoto => Photo is not null;
    public bool HasNoPhoto => Photo is null;
    public bool HasAddress => !string.IsNullOrWhiteSpace(Address);
    public bool HasChip => ChipKind != ChipKind.None && !string.IsNullOrWhiteSpace(ChipText);
    public bool IsPass => HasChip && ChipKind == ChipKind.Pass;
    public bool IsWarning => HasChip && ChipKind == ChipKind.Warning;
    public bool IsError => HasChip && ChipKind == ChipKind.Error;
}
