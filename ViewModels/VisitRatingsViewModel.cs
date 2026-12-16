using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One visit rating as the list shows it.</summary>
public sealed record VisitRatingRow(string Title, string Comment, string StarsText, string Tone);

/// <summary>
/// Visit Ratings (Q48): what the contacts of a site (or of every site) said about the visits, and the sums per physicist. An administrator sees
/// every physicist's sum, a physicist only their own (<see cref="VisitRatings.ByPhysicist"/>); a client account can't open this.
/// </summary>
public sealed partial class VisitRatingsViewModel : ViewModelBase
{
    /// <summary>The list shows the newest ratings.</summary>
    public const int Shown = 100;

    private readonly DialogManager _dialog;

    /// <param name="groupSites">The sites of the dashboard's chosen site group; null: every site.</param>
    public VisitRatingsViewModel(DialogManager dialog, User? viewer, int? siteId, string? siteName, IReadOnlySet<int>? groupSites = null, string? group = null)
    {
        _dialog = dialog;
        var staff = viewer is not null && !ClientAccess.IsClient(viewer);
        var sites = siteId is null ? EquipmentManager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name ?? "Site") : null;
        Lead = $"What the contacts of {(siteId is not null ? siteName ?? "this site" : group is null ? "your sites" : $"the sites in {group}")} said about the visits.";
        Sums = staff ? VisitRatings.ByPhysicist(viewer, groupSites) : [];
        SumsLabel = (viewer?.IsAdministrator == true ? "PER PHYSICIST, " : "YOUR VISITS, ") + (groupSites is null ? "EVERY SITE" : "THIS SITE GROUP");
        Ratings = staff
            ? VisitRatings.Visible(viewer, siteId).Where(r => groupSites is null || groupSites.Contains(r.SiteId)).Take(Shown).Select(r => new VisitRatingRow(
                string.Join(" · ", new[] { sites?.GetValueOrDefault(r.SiteId), $"Visit of {r.VisitDate.ToIsoDay()}", r.RatedByName ?? "the site" }.OfType<string>()),
                r.Comment.NullIfBlank() ?? "No comment", r.StarsText, r.Stars <= 2 ? "Warn" : "Ok")).ToList()
            : [];
    }

    public string Lead { get; }
    public string SumsLabel { get; }
    public IReadOnlyList<PhysicistRating> Sums { get; }
    public bool HasSums => Sums.Count > 0;
    public IReadOnlyList<VisitRatingRow> Ratings { get; }
    public bool HasRatings => Ratings.Count > 0;

    [RelayCommand]
    private void Close() => _dialog.Close(this);

    public static void Open(DialogManager dialog, int? siteId = null, string? siteName = null, IReadOnlySet<int>? groupSites = null, string? group = null)
    {
        UnitTabDialogs.Ensure<VisitRatingsView, VisitRatingsViewModel>(dialog);
        dialog.CreateDialog(new VisitRatingsViewModel(dialog, GlobalConfig.currentUser, siteId, siteName, groupSites, group)).Dismissible().Show();
    }
}
