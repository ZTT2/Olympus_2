using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › Text size and window › Field mode (SET.18): one switch for a laptop on site (larger targets, the Flat style, the
/// offline packs of tomorrow's sites), with what it does chosen below it. Kept for this computer; applied and saved at once, with
/// Undo and a line in the change history.
/// </summary>
public partial class SettingsViewModel
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(FieldModeStatus))]
    private bool _fieldModeOn;

    [ObservableProperty] private bool _fieldModeLargeTargets = true;
    [ObservableProperty] private bool _fieldModeFlatStyle = true;
    [ObservableProperty] private bool _fieldModePrefetch = true;

    /// <summary>What the last prefetch did ("2 sites ready offline"), or what field mode does.</summary>
    [ObservableProperty] private string? _fieldModePrefetchText;

    /// <summary>Prepares tomorrow's offline packs; tests give their own.</summary>
    internal Func<Models.User, DateTime, Task<string>> PrefetchTomorrow { get; set; } = PrefetchTomorrowSites;

    public string FieldModeStatus => FieldModeOn ? "On: for a laptop on site." : "Off.";

    private void LoadFieldMode()
    {
        _loadingComputerOptions = true;
        var f = UiScaleService.Settings.FieldMode ?? new FieldModeOptions();
        (FieldModeOn, FieldModeLargeTargets, FieldModeFlatStyle, FieldModePrefetch) = (f.On, f.LargeTargets, f.FlatStyle, f.PrefetchTomorrow);
        _loadingComputerOptions = false;
    }

    partial void OnFieldModeOnChanged(bool value)
    {
        FieldModeChanged("Field mode", value);
        if (value && FieldModePrefetch && !_loadingComputerOptions) _ = RunPrefetch();
    }

    partial void OnFieldModeLargeTargetsChanged(bool value) => FieldModeChanged("Field mode: larger targets", value);
    partial void OnFieldModeFlatStyleChanged(bool value) => FieldModeChanged("Field mode: Flat style", value);
    partial void OnFieldModePrefetchChanged(bool value) => FieldModeChanged("Field mode: prepare tomorrow's sites", value);

    private FieldModeOptions FieldModeChoice => new()
    {
        On = FieldModeOn, LargeTargets = FieldModeLargeTargets, FlatStyle = FieldModeFlatStyle, PrefetchTomorrow = FieldModePrefetch
    };

    private void FieldModeChanged(string what, bool value)
    {
        if (_loadingComputerOptions) return;
        var options = FieldModeChoice;
        UiScaleService.Settings.FieldMode = options.Copy();
        UiScaleService.Save();
        FieldMode.Apply(options);
        RecordChange(DisplaySection, what, OnOff(!value), OnOff(value));
        OfferUndo($"{what}: {OnOff(value)}", () => SetFieldMode(what, !value));
    }

    private void SetFieldMode(string what, bool value)
    {
        switch (what)
        {
            case "Field mode": FieldModeOn = value; break;
            case "Field mode: larger targets": FieldModeLargeTargets = value; break;
            case "Field mode: Flat style": FieldModeFlatStyle = value; break;
            case "Field mode: prepare tomorrow's sites": FieldModePrefetch = value; break;
        }
    }

    private async Task RunPrefetch()
    {
        if (GlobalConfig.currentUser is not { } user) return;
        FieldModePrefetchText = "Preparing tomorrow's sites for offline use…";
        FieldModePrefetchText = await PrefetchTomorrow(user, DateTime.Today.AddDays(1));
    }

    private static async Task<string> PrefetchTomorrowSites(Models.User user, DateTime day)
    {
        try
        {
            var results = await FieldMode.PrefetchAsync(user, day);
            if (results.Count == 0) return "No sites on your tasks for tomorrow.";
            var ready = results.Count(r => r.Result.IsReady);
            return ready == results.Count
                ? $"{ready} {(ready == 1 ? "site" : "sites")} ready offline: {string.Join(", ", results.Select(r => r.Site))}."
                : $"{ready} of {results.Count} sites ready offline; the others have gaps (see each site's offline pack).";
        }
        catch (InvalidOperationException e)
        {
            LogService.Warn("Field mode could not prepare tomorrow's sites", e);
            return "Tomorrow's sites could not be prepared.";
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Field mode could not read tomorrow's tasks", e);
            return "Tomorrow's sites could not be prepared.";
        }
    }
}
