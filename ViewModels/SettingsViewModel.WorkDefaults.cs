using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Work defaults (SET.09, your account, synced): the usual start time of a new task or visit, the mileage rate of the
/// Mileage Export and the favourite equipment kit of the testing dialog's Use Kit. Staff accounts only; saved with Save Work Defaults.
/// </summary>
public partial class SettingsViewModel
{
    public const string WorkDefaultsSection = "work-defaults";

    /// <summary>The kit choice that means no favourite.</summary>
    public const string NoKit = "No favourite";

    /// <summary>Work defaults show for a signed-in staff account.</summary>
    public bool CanUseWorkDefaults => CanFollowAccount;

    private WorkDefaults _savedWork = WorkDefaults.None;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WorkDefaultsProblem), nameof(HasWorkDefaultsChanges))]
    private string? _usualStartTime;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(WorkDefaultsProblem), nameof(HasWorkDefaultsChanges))]
    private string? _mileageRate;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasWorkDefaultsChanges))]
    private string _favouriteKit = NoKit;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasWorkDefaultsChanges))]
    private bool _autoStartTestTimer;

    /// <summary>The kit names to choose from, "No favourite" first.</summary>
    public BulkObservableCollection<string> KitChoices { get; } = new();

    /// <summary>Why the work defaults can't be saved, or null.</summary>
    public string? WorkDefaultsProblem => ReadWorkDefaults(out _);

    public bool HasWorkDefaultsChanges => ReadWorkDefaults(out var typed) is null && typed != _savedWork;

    private string? ReadWorkDefaults(out WorkDefaults typed)
    {
        typed = _savedWork;
        if (!WorkDefaults.TryParseTime(UsualStartTime, out var start)) return "Type the usual start time as hours and minutes, for example 08:30.";
        double? rate = null;
        if (!string.IsNullOrWhiteSpace(MileageRate))
        {
            if (!double.TryParse(MileageRate.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var r)
                && !double.TryParse(MileageRate.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out r)) return "Type the mileage rate as a number, for example 0.67.";
            if (r is < 0 or > 100) return "The mileage rate is an amount per mile from 0 to 100.";
            rate = r;
        }
        typed = new WorkDefaults
        {
            StartTime = start,
            MileageRate = rate,
            FavouriteKit = FavouriteKit == NoKit ? null : FavouriteKit,
            AutoStartTestTimer = AutoStartTestTimer
        };
        return null;
    }

    private void LoadWorkDefaults()
    {
        if (!CanUseWorkDefaults) return;
        var kits = new List<string>();
        Attempt(() =>
        {
            _savedWork = AccountPreferences.Work();
            kits = InstrumentKits.GetAll().Select(k => k.Name).Distinct().ToList();
        }, "Could not read your work defaults.");
        if (_savedWork.FavouriteKit is { } favourite && !kits.Contains(favourite)) kits.Add(favourite);
        KitChoices.ReplaceAll(new[] { NoKit }.Concat(kits));
        PutWorkDefaults(_savedWork);
    }

    private void PutWorkDefaults(WorkDefaults work)
    {
        UsualStartTime = WorkDefaults.TimeText(work.StartTime);
        MileageRate = work.MileageRate?.ToString("0.###", CultureInfo.CurrentCulture);
        FavouriteKit = work.FavouriteKit ?? NoKit;
        AutoStartTestTimer = work.AutoStartTestTimer;
    }

    [RelayCommand]
    private void SaveWorkDefaults()
    {
        if (ReadWorkDefaults(out var typed) is { } problem)
        {
            Notify(problem, success: false);
            return;
        }
        var before = _savedWork;
        if (!Try("Settings", () => AccountPreferences.SaveWork(typed), "Work defaults saved", "Your work defaults could not be saved.")) return;
        _savedWork = typed;
        PutWorkDefaults(typed);
        OnPropertyChanged(nameof(HasWorkDefaultsChanges));
        RecordChange(WorkDefaultsSection, "Work defaults", Describe(before), Describe(typed));
    }

    private static string Describe(WorkDefaults w) =>
        w.IsEmpty ? "None" : string.Join(", ", new[]
        {
            w.StartTime is null ? null : "start " + WorkDefaults.TimeText(w.StartTime),
            w.MileageRate is { } r ? $"{r.ToString("0.###", CultureInfo.CurrentCulture)} per mile" : null,
            w.FavouriteKit,
            w.AutoStartTestTimer ? "auto-start test timer" : null
        }.Where(s => s is not null));
}
