using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;
using Olympus_2.Views;

namespace Olympus_2.ViewModels;

// Artifact records linked to a follow-up (plan B ruling R1: link to existing follow-ups only).
public partial class FollowUpsViewModel
{
    /// <summary>Artifact records linked to the selected follow-up.</summary>
    public BulkObservableCollection<ImageSeries> LinkedArtifacts { get; } = new();

    /// <summary>The selected follow-up's unit's artifact records that aren't linked to a follow-up yet.</summary>
    public BulkObservableCollection<ImageSeries> ArtifactCandidates { get; } = new();

    [ObservableProperty] private ImageSeries? _selectedArtifactCandidate;

    public bool HasLinkedArtifacts => LinkedArtifacts.Count > 0;
    public bool HasArtifactCandidates => ArtifactCandidates.Count > 0;
    public bool CanLinkArtifact => CanEdit && HasArtifactCandidates;

    /// <summary>
    /// Linked series per follow-up id, for the units given: one read for every unit, through the units' visibility filter
    /// and without the missing-files probe (WP-23, A17-23).
    /// </summary>
    private static Dictionary<int, int> ArtifactCounts(IEnumerable<int> unitIds) =>
        ImageSeriesManager.ForUnitsWithoutFileCheck(unitIds)
            .Where(s => s.TestIssueId is not null)
            .GroupBy(s => s.TestIssueId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

    // The follow-up the two lists above were last loaded for. A load for another follow-up clears them first, so a
    // failed load never leaves one follow-up's artifact records under another; a reload for the same one keeps its rows.
    private int? _artifactsIssueId;

    private void LoadArtifacts()
    {
        var row = Selected;
        if (row?.Issue.Id != _artifactsIssueId)
        {
            _artifactsIssueId = row?.Issue.Id;
            LinkedArtifacts.Clear();
            ArtifactCandidates.Clear();
            SelectedArtifactCandidate = null;
            RaiseArtifactStates();
        }

        if (row is null)
        {
            Loading.Forget("the artifact records");
            return;
        }

        var issueId = row.Issue.Id;
        var unitId = row.Issue.UnitId;
        _ = Loading.Run("the artifact records", () =>
            (Linked: ImageSeriesManager.ForIssue(issueId),
             Candidates: ImageSeriesManager.ForUnit(unitId).Where(s => s.Kind == SeriesKinds.Artifact && s.TestIssueId is null).ToList()),
            loaded =>
            {
                LinkedArtifacts.ReplaceAll(loaded.Linked);
                ArtifactCandidates.ReplaceAll(loaded.Candidates);
                SelectedArtifactCandidate = ArtifactCandidates.FirstOrDefault();
                RaiseArtifactStates();
            });
    }

    private void RaiseArtifactStates()
    {
        OnPropertyChanged(nameof(HasLinkedArtifacts));
        OnPropertyChanged(nameof(HasArtifactCandidates));
        OnPropertyChanged(nameof(CanLinkArtifact));
    }

    /// <summary>*Link artifact record…*: links the chosen artifact record of the unit to the selected follow-up (audited).</summary>
    [RelayCommand]
    private void LinkArtifact()
    {
        if (!CanEdit || Selected is not { } row || SelectedArtifactCandidate is not { } series) return;
        if (!Try("Follow-ups", () => ImageSeriesManager.LinkIssue(series.Id, row.Issue.Id), "Artifact record linked to the follow-up.",
                "Could not link the artifact record.")) return;
        Reload(keepEdits: true);
    }

    [RelayCommand]
    private void UnlinkArtifact(ImageSeries? series)
    {
        if (!CanEdit || series is null) return;
        if (!Try("Follow-ups", () => ImageSeriesManager.LinkIssue(series.Id, null), "Artifact record unlinked.",
                "Could not unlink the artifact record.")) return;
        Reload(keepEdits: true);
    }

    [RelayCommand]
    private Task OpenArtifact(ImageSeries? series) => series is null ? Task.CompletedTask : DicomViewerWindow.OpenAsync(series);
}
