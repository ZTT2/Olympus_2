using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels;

/// <summary>
/// Who has the skill (Q97): with a unit chosen, the people the team skills matrix names for its modality, each with the reason. The editor only suggests; it blocks nothing,
/// and a person who is not in the matrix can still be chosen. No matrix, or no one for this modality: no line, as before.
/// </summary>
public partial class TaskEditorViewModel
{
    [ObservableProperty] private string _skillSuggestion = string.Empty;

    public bool HasSkillSuggestion => SkillSuggestion.Length > 0;

    partial void OnSkillSuggestionChanged(string value) => OnPropertyChanged(nameof(HasSkillSuggestion));

    /// <summary>Reads the matrix for the modality of the chosen unit and shows who is qualified (one line each); empty when the matrix has nobody for it.</summary>
    private void RefreshSkillSuggestion()
    {
        SkillSuggestion = string.Empty;
        if (Olympus_2.Data.GlobalConfig.currentUser is not { } viewer || !(viewer.IsAdministrator || viewer.AccessLevel == AccessLevels.Physicist)) return;   // staff only
        if (SelectedUnit?.Id is not { } unitId || _units.FirstOrDefault(u => u.id == unitId)?.Modality is not { Length: > 0 } modality || !TeamSkills.HasMatrix()) return;
        var names = Users.Where(u => u.UserId is not null).ToDictionary(u => u.UserId!.Value, u => u.DisplayName);
        var suggestions = TeamSkills.Suggest(TeamSkills.All(), names, modality, null, DateTime.Today);
        SkillSuggestion = suggestions.Count == 0 ? string.Empty
            : "Suggested: " + string.Join("; ", suggestions.Select(s => $"{s.Name} ({s.Why})"));
    }
}
