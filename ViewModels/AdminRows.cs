using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A count shown in the Admin page's system panel.</summary>
public sealed record SystemCount(string Label, string Value);

/// <summary>A site in the account editor's checklist (which sites a client account can view).</summary>
public partial class SiteChoice : ObservableObject
{
    public SiteChoice(Sites site, bool selected)
    {
        SiteId = site.SiteID ?? 0;
        Name = (site.Name ?? "Unnamed site") + (site.IsArchived ? " (archived)" : "");
        Detail = string.Join(" · ", new[] { site.FacilityName, site.City, site.State }.Where(x => !string.IsNullOrWhiteSpace(x)));
        _isSelected = selected;
    }

    public int SiteId { get; }
    public string Name { get; }
    public string Detail { get; }

    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// A modality and its standard test interval on Administration › Practice (ADM-08): a picked interval is saved at once; a
/// custom one is saved when its months field is left or Enter is pressed. Both offer Undo.
/// </summary>
public partial class ModalityIntervalRow : ObservableObject
{
    private readonly Func<ModalityIntervalRow, int, int, bool> _changed;
    private bool _loading;
    private int _months;

    /// <param name="changed">Saves (row, old months, new months); false when the save failed.</param>
    public ModalityIntervalRow(string modality, int months, int unitCount, Func<ModalityIntervalRow, int, int, bool> changed)
    {
        _changed = changed;
        _months = months;
        Modality = modality;
        UnitCount = unitCount;
        _options = TestSchedule.ModalityChoices(months);
        _loading = true;
        Choice = Options.FirstOrDefault(o => o.Months == months);
        _loading = false;
    }

    public string Modality { get; }

    /// <summary>The saved interval in months (0 = not scheduled).</summary>
    public int Months => _months;

    /// <summary>In-service units of the modality that follow this interval (no interval of their own).</summary>
    public int UnitCount { get; }

    /// <summary>"14 units" / "No units".</summary>
    public string UnitCountText => UnitCount == 0 ? "No units" : UnitCount.Plural("unit");

    [ObservableProperty] private IReadOnlyList<IntervalChoice> _options;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustom))]
    private IntervalChoice? _choice;

    /// <summary>"Custom…" is chosen: the months field is shown, and nothing is saved until it is filled in.</summary>
    public bool IsCustom => Choice?.IsCustom == true;

    /// <summary>The months typed for a custom interval (updated when the field is left or Enter is pressed, which saves it).</summary>
    [ObservableProperty] private string? _customMonths;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomProblem))]
    private string? _customProblem;

    public bool HasCustomProblem => CustomProblem != null;

    partial void OnChoiceChanged(IntervalChoice? value)
    {
        CustomProblem = null;
        if (_loading || value is null || value.IsCustom || value.Months is not { } months || months == _months) return;
        if (_changed(this, _months, months)) _months = months;
    }

    partial void OnCustomMonthsChanged(string? value)
    {
        if (!_loading && !string.IsNullOrWhiteSpace(value)) ApplyCustom();
    }

    /// <summary>Saves the typed custom interval and shows it as the row's choice.</summary>
    [RelayCommand]
    private void ApplyCustom()
    {
        if (string.IsNullOrWhiteSpace(CustomMonths)) return;   // already saved (the field empties), or nothing typed yet
        if (!TestSchedule.TryParseCustom(CustomMonths, out var months))
        {
            CustomProblem = TestSchedule.CustomProblem;
            return;
        }

        if (months != _months && !_changed(this, _months, months)) return;
        _months = months;
        _loading = true;
        Options = TestSchedule.ModalityChoices(months);
        Choice = Options.First(o => o.Months == months);
        CustomMonths = null;
        _loading = false;
    }
}
