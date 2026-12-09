namespace Olympus_2.ViewModels;

/// <summary>
/// CBT-06: while Add's side sheet is open on the page view, a dashed line at the end of the page reads "New text lands here" (the
/// item is added at the end of the page shown). Not for an addendum, which lands under its block.
/// </summary>
public sealed partial class CbtViewModel
{
    public bool ShowLandsHere => ShowPage && !IsSearching && Sheet.Editor is { IsNew: true, IsAddendum: false };

    public string LandsHereText => Sheet.Editor is { } editor ? $"New {editor.KindLabel.ToLowerInvariant()} lands here" : string.Empty;

    private void NotifyLandsHere()
    {
        OnPropertyChanged(nameof(ShowLandsHere));
        OnPropertyChanged(nameof(LandsHereText));
    }
}
