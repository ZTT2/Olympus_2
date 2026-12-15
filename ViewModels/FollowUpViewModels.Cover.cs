namespace Olympus_2.ViewModels;

// Cover for a colleague (Q16): the follow-ups of the covered colleagues' units carry a mark, and a chip shows only those.
public partial class FollowUpsViewModel
{
    public const string CoverChip = "WorkCover";

    /// <summary>The chip is there only while the account covers for somebody.</summary>
    private void ShowCoverChip(bool covers)
    {
        var chip = Filters.Chip(CoverChip);
        if (covers && chip is null) Filters.AddToggle(CoverChip, "Cover");
        else if (!covers && chip is not null) Filters.Remove(chip);
    }
}
