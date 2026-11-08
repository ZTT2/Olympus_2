using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Models.Imaging;
using Olympus_2.Views;

namespace Olympus_2.ViewModels;

// Artifact records linked to a follow-up (plan B ruling R1: link to existing follow-ups only).
public partial class FollowUpsViewModel
{
    /// <summary>Artifact records linked to the selected follow-up.</summary>
    public ObservableCollection<ImageSeries> LinkedArtifacts { get; } = new();

    /// <summary>The selected follow-up's unit's artifact records that aren't linked to a follow-up yet.</summary>
    public ObservableCollection<ImageSeries> ArtifactCandidates { get; } = new();

    [ObservableProperty] private ImageSeries? _selectedArtifactCandidate;

    public bool HasLinkedArtifacts => LinkedArtifacts.Count > 0;
    public bool HasArtifactCandidates => ArtifactCandidates.Count > 0;
    public bool CanLinkArtifact => CanEdit && HasArtifactCandidates;

    /// <summary>Linked artifact records per follow-up id, for the units given.</summary>
    private static Dictionary<int, int> ArtifactCounts(IEnumerable<int> unitIds)
    {
        var counts = new Dictionary<int, int>();
        foreach (var unitId in unitIds.Distinct())
        foreach (var s in ImageSeriesManager.ForUnit(unitId))
            if (s.TestIssueId is { } issueId) counts[issueId] = counts.GetValueOrDefault(issueId) + 1;
        return counts;
    }

    private void LoadArtifacts()
    {
        LinkedArtifacts.Clear();
        ArtifactCandidates.Clear();
        if (Selected is { } row)
        {
            try
            {
                foreach (var s in ImageSeriesManager.ForIssue(row.Issue.Id)) LinkedArtifacts.Add(s);
                foreach (var s in ImageSeriesManager.ForUnit(row.Issue.UnitId).Where(s => s.Kind == SeriesKinds.Artifact && s.TestIssueId is null))
                    ArtifactCandidates.Add(s);
            }
            catch (SqliteException e)
            {
                Notify($"Could not load the artifact records: {e.Message}", false);
            }
        }
        SelectedArtifactCandidate = ArtifactCandidates.FirstOrDefault();
        OnPropertyChanged(nameof(HasLinkedArtifacts));
        OnPropertyChanged(nameof(HasArtifactCandidates));
        OnPropertyChanged(nameof(CanLinkArtifact));
    }

    /// <summary>*Link artifact record…*: links the chosen artifact record of the unit to the selected follow-up (audited).</summary>
    [RelayCommand]
    private void LinkArtifact()
    {
        if (!CanEdit || Selected is not { } row || SelectedArtifactCandidate is not { } series) return;
        try
        {
            ImageSeriesManager.LinkIssue(series.Id, row.Issue.Id);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException)
        {
            Notify(e.Message, false);
            return;
        }
        Notify("Artifact record linked to the follow-up.");
        Refresh();
    }

    [RelayCommand]
    private void UnlinkArtifact(ImageSeries? series)
    {
        if (!CanEdit || series is null) return;
        try
        {
            ImageSeriesManager.LinkIssue(series.Id, null);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or SqliteException)
        {
            Notify(e.Message, false);
            return;
        }
        Notify("Artifact record unlinked.");
        Refresh();
    }

    [RelayCommand]
    private Task OpenArtifact(ImageSeries? series) => series is null ? Task.CompletedTask : DicomViewerWindow.OpenAsync(series);
}
