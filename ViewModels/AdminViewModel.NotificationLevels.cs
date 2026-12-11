using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.ViewModels;

// Administration › Practice › Dose Notification Levels (the notification-levels decision): one list of levels per exam type, empty by default.
public partial class AdminViewModel
{
    /// <summary>Each exam type's notification levels, in <see cref="Models.Dosimetry.DoseReport.ExamTypes"/> order.</summary>
    public BulkObservableCollection<NotificationLevelsRow> NotificationLevels { get; } = new();

    /// <summary>Saves a row's levels with Undo (ADM-08); false (and the row keeps its text) when the save failed.</summary>
    private bool SaveNotificationLevels(NotificationLevelsRow row, IReadOnlyList<double> was, IReadOnlyList<double> levels)
    {
        string Shown(IReadOnlyList<double> l) => l.Count == 0 ? "none" : $"{DoseNotificationLevels.Display(l)} {row.Unit}";
        return DoWithUndo("Dose notification levels", $"{row.ExamType} levels: {Shown(was)} → {Shown(levels)}",
            () => DoseNotificationLevels.Set(row.ExamType, levels),
            () => DoseNotificationLevels.Set(row.ExamType, was),
            () => _ = PracticeContent.ReloadAsync(), "Could not save the notification levels.");
    }

    // ------------------------------------------------------------- a site's own levels (DOS.11)

    private IReadOnlyDictionary<int, IReadOnlyDictionary<string, IReadOnlyList<double>>> _siteLevels =
        new Dictionary<int, IReadOnlyDictionary<string, IReadOnlyList<double>>>();

    /// <summary>The sites a site's own levels can be set for.</summary>
    public BulkObservableCollection<Sites> LevelSites { get; } = new();

    /// <summary>The site whose own levels are shown; its rows replace the practice's for that site's reports.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasLevelSite))]
    private Sites? _selectedLevelSite;

    public bool HasLevelSite => SelectedLevelSite is not null;

    /// <summary>The chosen site's own levels per exam type (empty: the practice's levels apply).</summary>
    public BulkObservableCollection<NotificationLevelsRow> SiteNotificationLevels { get; } = new();

    /// <summary>"Sites with their own levels: North Clinic (CT)".</summary>
    [ObservableProperty] private string _siteLevelsSummary = string.Empty;

    partial void OnSelectedLevelSiteChanged(Sites? value) => BuildSiteLevelRows();

    private void ApplySiteLevels(AdminPracticeData data)
    {
        _siteLevels = data.SiteLevels;
        var keep = SelectedLevelSite?.SiteID;
        LevelSites.ReplaceAll(data.LevelSites);
        SelectedLevelSite = LevelSites.FirstOrDefault(s => s.SiteID == keep);
        BuildSiteLevelRows();
        var names = LevelSites.Where(s => s.SiteID is { } id && _siteLevels.TryGetValue(id, out var l) && l.Count > 0)
            .Select(s => $"{s.Name} ({string.Join(", ", _siteLevels[s.SiteID!.Value].Keys)})").ToList();
        SiteLevelsSummary = names.Count == 0 ? "No site has its own levels: the practice's levels apply everywhere."
            : "Sites with their own levels: " + string.Join("; ", names) + ".";
    }

    private void BuildSiteLevelRows()
    {
        if (SelectedLevelSite?.SiteID is not { } siteId)
        {
            SiteNotificationLevels.ReplaceAll(Array.Empty<NotificationLevelsRow>());
            return;
        }

        var own = _siteLevels.TryGetValue(siteId, out var l) ? l : new Dictionary<string, IReadOnlyList<double>>();
        SiteNotificationLevels.ReplaceAll(DoseNotificationLevels.Quantities.Select(q =>
            new NotificationLevelsRow(q, own.TryGetValue(q.ExamType, out var levels) ? levels : Array.Empty<double>(),
                (row, was, now) => SaveSiteNotificationLevels(siteId, row, was, now))));
    }

    /// <summary>Saves a site's own levels for an exam type with Undo; empty removes them (the practice's apply again).</summary>
    private bool SaveSiteNotificationLevels(int siteId, NotificationLevelsRow row, IReadOnlyList<double> was, IReadOnlyList<double> levels)
    {
        var site = LevelSites.FirstOrDefault(s => s.SiteID == siteId)?.Name ?? "Site";
        string Shown(IReadOnlyList<double> l) => l.Count == 0 ? "practice levels" : $"{DoseNotificationLevels.Display(l)} {row.Unit}";
        return DoWithUndo("Dose notification levels", $"{site}, {row.ExamType}: {Shown(was)} → {Shown(levels)}",
            () => DoseNotificationLevels.SetForSite(siteId, row.ExamType, levels),
            () => DoseNotificationLevels.SetForSite(siteId, row.ExamType, was),
            () => _ = PracticeContent.ReloadAsync(), "Could not save the site's notification levels.");
    }
}

/// <summary>
/// An exam type and its dose notification levels on the Administration page: typed as "1; 3; 5" in the level quantity's
/// unit and saved when the field is left or Enter is pressed (ADM-08; an empty field removes them).
/// </summary>
public partial class NotificationLevelsRow : ObservableObject
{
    private readonly Func<NotificationLevelsRow, IReadOnlyList<double>, IReadOnlyList<double>, bool> _save;
    private IReadOnlyList<double> _savedLevels;
    private string _saved;

    public NotificationLevelsRow(DoseLevelQuantity quantity, IReadOnlyList<double> levels,
        Func<NotificationLevelsRow, IReadOnlyList<double>, IReadOnlyList<double>, bool> save)
    {
        Quantity = quantity;
        _save = save;
        _savedLevels = levels;
        _saved = _text = DoseNotificationLevels.Display(levels);
    }

    public DoseLevelQuantity Quantity { get; }
    public string ExamType => Quantity.ExamType;
    public string Unit => Quantity.Unit;

    /// <summary>"Estimated skin dose (Gy)": what the levels are compared with.</summary>
    public string QuantityLabel => Quantity.Label;

    /// <summary>The field's text; the view updates it when the field is left or Enter is pressed, which saves it.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsChanged))] [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private string _text;

    /// <summary>The field differs from what is saved.</summary>
    public bool IsChanged => !string.Equals((Text ?? string.Empty).Trim(), _saved, StringComparison.Ordinal);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => Problem is not null;

    partial void OnTextChanged(string value)
    {
        Problem = null;
        if (IsChanged) Apply();
    }

    /// <summary>Saves the typed levels; a typing problem shows under the field and nothing is saved.</summary>
    [RelayCommand(CanExecute = nameof(IsChanged))]
    private void Apply()
    {
        if (!IsChanged) return;
        if (DoseNotificationLevels.ParseTyped(Text, out var problem) is not { } levels)
        {
            Problem = problem;
            return;
        }

        if (!_save(this, _savedLevels, levels)) return;
        _savedLevels = levels;
        _saved = DoseNotificationLevels.Display(levels);
        Text = _saved;
        OnPropertyChanged(nameof(IsChanged));
        ApplyCommand.NotifyCanExecuteChanged();
    }
}
