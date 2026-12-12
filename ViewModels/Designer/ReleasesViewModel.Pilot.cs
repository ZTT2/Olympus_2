using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

/// <summary>One user in the pilot group picker: ticked when the user is pinned to the release.</summary>
public sealed partial class PilotUserRow : ObservableObject
{
    internal PilotUserRow(int userId, string name, string? pinnedElsewhere, bool isChecked)
    {
        UserId = userId;
        Name = name;
        Note = pinnedElsewhere is null ? string.Empty : $"now pinned to '{pinnedElsewhere}'";
        _isChecked = isChecked;
    }

    internal int UserId { get; }

    /// <summary>The user's name.</summary>
    public string Name { get; }

    /// <summary>"now pinned to 'Spring'" for a user pinned to another release; empty otherwise.</summary>
    public string Note { get; }

    /// <summary>True when the user is in the pilot group.</summary>
    [ObservableProperty] private bool _isChecked;
}

// SUI.14: pilot a published release with chosen users (release pins), then Promote To Default in one step, which also ends the pilot.
public sealed partial class ReleasesViewModel
{
    /// <summary>True while the pilot group panel shows.</summary>
    [ObservableProperty] private bool _isPiloting;

    /// <summary>The users to pick from.</summary>
    public ObservableCollection<PilotUserRow> PilotUsers { get; } = new();

    /// <summary>"3 users pilot this release." or "No one pilots this release yet."</summary>
    public string PilotSummary
    {
        get
        {
            var n = PilotUsers.Count(u => u.IsChecked);
            return n == 0 ? "No one pilots this release yet." : $"{n.Plural("user")} {(n == 1 ? "pilots" : "pilot")} this release.";
        }
    }

    /// <summary>Pilot…: shows the users with a tick for each one pinned to the selected published release.</summary>
    [RelayCommand]
    private void TogglePilot()
    {
        IsPiloting = !IsPiloting;
        if (IsPiloting) LoadPilotUsers();
    }

    private void LoadPilotUsers()
    {
        PilotUsers.Clear();
        if (SelectedRelease?.Release is not { State: SuiteStates.Published } release) return;
        Run(() =>
        {
            var pins = ReleaseManager.GetPins().ToDictionary(p => p.UserId, p => p.ReleaseId);
            var names = ReleaseManager.GetReleases().ToDictionary(r => r.Id, r => r.Name);
            foreach (var user in UserManager.GetUsers().Where(u => u.UserId is not null && u.AccessLevel != AccessLevels.Client).OrderBy(u => u.DisplayName))
            {
                var id = user.UserId!.Value;
                var pinned = pins.TryGetValue(id, out var r) ? r : (int?)null;
                var row = new PilotUserRow(id, user.DisplayName, pinned is { } other && other != release.Id ? names.GetValueOrDefault(other) : null, pinned == release.Id);
                row.PropertyChanged += (_, _) => OnPropertyChanged(nameof(PilotSummary));
                PilotUsers.Add(row);
            }
        }, "The users could not be read.");
        OnPropertyChanged(nameof(PilotSummary));
    }

    /// <summary>Save Pilot Group: pins the ticked users to the release and removes the pin of the others pinned to it.</summary>
    [RelayCommand]
    private void SavePilot()
    {
        if (SelectedRelease?.Release is not { State: SuiteStates.Published } release) return;
        var ids = PilotUsers.Where(u => u.IsChecked).Select(u => u.UserId).ToList();
        if (!Run(() => ReleaseManager.SetPilotGroup(release.Id, ids), "The pilot group could not be saved.")) return;
        StatusMessage = ids.Count == 0 ? $"No one pilots '{release.Name}' now." : $"{ids.Count.Plural("user")} now {(ids.Count == 1 ? "uses" : "use")} '{release.Name}'.";
        LoadPilotUsers();
    }

    /// <summary>Promote To Default: the release becomes the practice default and its pilot users follow the default again (one step).</summary>
    [RelayCommand]
    private void PromotePilot()
    {
        if (SelectedRelease is not { } row || !CanSetDefault) return;
        var id = row.Release.Id;
        PracticeDefaultResult? result = null;
        if (!Run(() => result = ReleaseManager.SetPracticeDefault(id, false, endPilot: true), "The release could not be promoted.")) return;
        if (result!.Changed)
        {
            StatusMessage = $"'{row.Release.Name}' is now the practice default; its pilot ended.";
            IsPiloting = false;
            Reselect(id);
            return;
        }
        var gaps = string.Join(" and ", result.Gaps.Select(g => $"{g.Modality} ({g.ActiveUnitCount.Plural("unit")})"));
        ConfirmationText = $"This release has no suite for {gaps}. New tests for those units will be disabled. Promote it to the practice default anyway?";
        ConfirmLabel = "Promote Anyway";
        _confirmAction = () =>
        {
            if (!Run(() => result = ReleaseManager.SetPracticeDefault(id, true, endPilot: true), "The release could not be promoted.")) return;
            StatusMessage = $"'{row.Release.Name}' is now the practice default; its pilot ended.";
            IsPiloting = false;
            Reselect(id);
        };
    }
}
