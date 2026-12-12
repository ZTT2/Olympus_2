using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// Suggest scan setting and linked test (DCM.08): from the header, the phantom and protocol give each series' scan setting and the
// unit's open test session closest to the acquisition date; Use suggestion fills both in one click.
public sealed partial class SaveSeriesViewModel
{
    private readonly Dictionary<SaveSeriesRow, string> _suggestedSettings = new();
    private int? _suggestedSession;

    /// <summary>The unit's open (Draft) test sessions (tests set their own).</summary>
    public Func<int, IReadOnlyList<OpenSessionChoice>> OpenSessions { get; set; } = unitId =>
        TestManager.GetSessions(unitId).Where(s => s.Status == TestSession.Draft && s.Id is not null)
            .Select(s => new OpenSessionChoice(s.Id!.Value, s.TestDate)).ToList();

    /// <summary>"From the image header: scan setting ACR – Adult Head · test 2026-12-12 · CT Annual (Draft)."; empty when there is nothing to suggest.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestion))]
    private string _suggestionText = string.Empty;

    public bool HasSuggestion => SuggestionText.Length > 0;

    /// <summary>Works out the suggestion for the unit chosen: only what differs from what the dialog already shows.</summary>
    private void UpdateSuggestion()
    {
        _suggestedSettings.Clear();
        _suggestedSession = null;
        if (SelectedUnit?.id is not { } unitId)
        {
            SuggestionText = string.Empty;
            return;
        }
        var options = ScanSettingOptions.ToList();
        foreach (var row in Rows)
            if (SaveSeriesSuggestion.ScanSetting(row.Series.Modality, row.Series.Description, row.Series.StudyDescription, options) is { } setting
                && !string.Equals(setting, row.ScanSetting?.Trim(), StringComparison.Ordinal))
                _suggestedSettings[row] = setting;
        if (CanChooseSession && SelectedSession?.Id is null
            && SaveSeriesSuggestion.Session(OpenSessions(unitId), Rows.Select(r => r.Series.StudyDate).FirstOrDefault(d => d is not null)) is { } open
            && Sessions.FirstOrDefault(s => s.Id == open.Id) is not null)
            _suggestedSession = open.Id;

        var parts = new List<string>();
        var settings = _suggestedSettings.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (settings.Count > 0) parts.Add((settings.Count == 1 ? "scan setting " : "scan settings ") + string.Join(", ", settings));
        if (_suggestedSession is { } id && Sessions.FirstOrDefault(s => s.Id == id) is { } session) parts.Add("test " + session.Text);
        SuggestionText = parts.Count == 0 ? string.Empty : "From the image header: " + string.Join(" · ", parts) + ".";
    }

    /// <summary>Use suggestion: fills the suggested scan settings and links the suggested open test.</summary>
    [RelayCommand]
    private void UseSuggestion()
    {
        foreach (var (row, setting) in _suggestedSettings) row.ScanSetting = setting;
        if (_suggestedSession is { } id && Sessions.FirstOrDefault(s => s.Id == id) is { } session)
        {
            IsTestSeries = true;
            SelectedSession = session;
        }
        DismissSuggestion();
    }

    [RelayCommand]
    private void DismissSuggestion()
    {
        _suggestedSettings.Clear();
        _suggestedSession = null;
        SuggestionText = string.Empty;
    }
}
