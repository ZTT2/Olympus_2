using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Qc;

namespace Olympus_2.ViewModels;

/// <summary>The check editor's working days (N5, WP-16): seven day toggles, Monday first, shown for a daily check.</summary>
public partial class QcCheckEditorViewModel
{
    private IReadOnlyList<ListChoiceChip>? _workingDayChips;

    /// <summary>
    /// One toggle per day, Mon … Sun, ticked for a daily check's working days. A weekly check (stored as every day) starts
    /// at Monday to Friday, so turning it daily gets N5's default. The toggles are left alone while the frequency changes,
    /// so a daily → weekly → daily round trip in one edit keeps the days the user ticked.
    /// </summary>
    public IReadOnlyList<ListChoiceChip> WorkingDayChips => _workingDayChips ??= QcWorkingDays.Week
        .Select(day => new ListChoiceChip(QcWorkingDays.ShortName(day), QcWorkingDays.Includes(InitialWorkingDays, day), () =>
        {
            WorkingDaysError = null;
            IsDirty = true;
        }))
        .ToList();

    private int InitialWorkingDays => _check.Frequency == QcCheck.Daily ? _check.WorkingDays : QcWorkingDays.MondayToFriday;

    /// <summary>The working days are asked for a daily check only; a weekly check is due each week.</summary>
    public bool IsDaily => Frequency == QcCheck.Daily;

    /// <summary>"Choose at least one working day." under the toggles; cleared when one changes.</summary>
    [ObservableProperty] private string? _workingDaysError;

    /// <summary>The ticked days as a <see cref="QcWorkingDays"/> mask.</summary>
    public int SelectedWorkingDays => QcWorkingDays.Of(QcWorkingDays.Week.Where((_, i) => WorkingDayChips[i].IsOn));

    partial void OnFrequencyChanged(string value)
    {
        OnPropertyChanged(nameof(IsDaily));
        WorkingDaysError = null;
    }
}
