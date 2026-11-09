using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>An issue with the unit and site it concerns, for the Follow-ups list.</summary>
public sealed class IssueRow
{
    public IssueRow(TestIssue issue, Units? unit, string? siteName, int artifactCount = 0)
    {
        Issue = issue;
        Unit = unit;
        SiteName = siteName;
        ArtifactCount = artifactCount;
    }

    /// <summary>Artifact records (image series) linked to this follow-up.</summary>
    public int ArtifactCount { get; }

    public TestIssue Issue { get; }
    public Units? Unit { get; }
    public string? SiteName { get; }
    public string UnitText => Unit is null ? "(deleted unit)" : $"{ExportService.UnitLabel(Unit)} · {Unit.Modality}";
    public string Opened => Issue.OpenedDate.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string Notified => Issue.NotifiedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";
    public bool IsCritical => Issue.Severity == TestIssues.Critical;
    public bool IsMajor => Issue.Severity == TestIssues.Major;
    public bool IsMinor => !IsCritical && !IsMajor;
    public string SeverityBadgeClass => IsCritical ? "Fail" : IsMajor ? "Warning" : "Neutral";
    public string Status => Issue.IsOpen ? (Issue.RetestSessionId is null ? "Open" : "Open · retested") : "Resolved";
    /// <summary>Status as a <c>StatusBadge</c>: Resolved = Pass, still open = Neutral.</summary>
    public string StatusBadgeClass => Issue.IsOpen ? StatusBadgeCell.Neutral : StatusBadgeCell.Pass;
    public int DaysOpen => (int)((Issue.ResolvedDate ?? DateTime.UtcNow) - Issue.OpenedDate).TotalDays;
}

/// <summary>
/// Follow-ups (physicist applications): every failed result from a completed test, until it is fixed. Record the
/// severity, when the site was told and who is responsible, then resolve it with what was done. Retests link here.
/// </summary>
public partial class FollowUpsViewModel : PageViewModel
{
    [ObservableProperty] private ToastManager _toast;

    public FollowUpsViewModel()
    {
        Toast = new ToastManager();
        var statusColumn = new TemplateColumn<IssueRow>("Status",
            new FuncDataTemplate<IssueRow>((row, _) => StatusBadgeCell.Create(row?.Status, row?.StatusBadgeClass)), null!, null,
            new TemplateColumnOptions<IssueRow>
            {
                CanUserResizeColumn = true,
                CanUserSortColumn = true,
                CompareAscending = (left, right) => string.Compare(left?.Status, right?.Status, StringComparison.CurrentCultureIgnoreCase),
                CompareDescending = (left, right) => string.Compare(right?.Status, left?.Status, StringComparison.CurrentCultureIgnoreCase)
            });
        var source = new FlatTreeDataGridSource<IssueRow>(Items)
            .WithTextColumn("Site", r => r.SiteName, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Unit", r => r.UnitText, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Failed test", r => r.Issue.TestName, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTemplateColumn<IssueRow>("Severity", new FuncDataTemplate<IssueRow>((row, _) => SeverityCell(row)))
            .WithTextColumn("Opened", r => r.Opened, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Days", r => r.DaysOpen, o => { o.CanUserResize = true; o.IsReadOnly = true; })
            .WithTextColumn("Site told", r => r.Notified, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            .WithTextColumn("Responsible", r => r.Issue.Responsible, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; })
            ;
        source.Columns.Add(statusColumn);
        Source = source
            .WithTextColumn("Images", r => r.ArtifactCount, o => { o.CanUserResize = true; o.IsReadOnly = true; o.CanUserSortColumn = true; });
        Source.RowSelection!.SelectionChanged += (_, _) => Selected = Source.RowSelection?.SelectedItem;
        Refresh();
    }

    /// <summary>Severity as a <c>StatusBadge</c>: Critical = Fail, Major = Warning, Minor = Neutral.</summary>
    private static Control SeverityCell(IssueRow? row) => StatusBadgeCell.Create(row?.Issue.Severity, row?.SeverityBadgeClass);

    /// <summary>Every loaded follow-up; <see cref="Items"/> holds the ones that match the filter.</summary>
    private List<IssueRow> _all = new();

    public ObservableCollection<IssueRow> Items { get; } = new();

    /// <summary>No follow-ups loaded at all (drives the empty state).</summary>
    public bool HasNoItems => _all.Count == 0;

    /// <summary>A filter is typed in.</summary>
    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    /// <summary>The filter hides every loaded follow-up.</summary>
    public bool NoMatches => IsFiltering && _all.Count > 0 && Items.Count == 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsFiltering))]
    private string _filterText = string.Empty;
    partial void OnFilterTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void ClearFilter() => FilterText = string.Empty;
    public FlatTreeDataGridSource<IssueRow> Source { get; }
    public IReadOnlyList<string> Severities => TestIssues.Severities;
    public bool CanEdit => HomeViewModel.CanOpenPhysicistApplications;

    [ObservableProperty] private bool _showResolved;
    partial void OnShowResolvedChanged(bool value) => Refresh();

    [ObservableProperty] private string _summary = string.Empty;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelected), nameof(CanChange))]
    private IssueRow? _selected;

    public bool HasSelected => Selected is not null;
    public bool CanChange => CanEdit && Selected?.Issue.IsOpen == true;

    [ObservableProperty] private string _severity = TestIssues.Major;
    [ObservableProperty] private string? _responsible;
    [ObservableProperty] private string? _notifiedText;
    [ObservableProperty] private string? _resolution;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    partial void OnSelectedChanged(IssueRow? value)
    {
        ValidationMessage = null;
        Severity = value?.Issue.Severity ?? TestIssues.Major;
        Responsible = value?.Issue.Responsible;
        NotifiedText = value?.Issue.NotifiedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Resolution = value?.Issue.Resolution;
        LoadArtifacts();
    }

    [RelayCommand]
    public void Refresh()
    {
        var keep = Selected?.Issue.Id;
        var loaded = new List<IssueRow>();
        try
        {
            var manager = new EquipmentManager();
            var units = manager.GetUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
            var sites = manager.GetSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value, s => s.Name);
            var issues = TestIssues.Get(includeResolved: ShowResolved);
            var artifacts = ArtifactCounts(issues.Select(i => i.UnitId));
            foreach (var issue in issues)
            {
                units.TryGetValue(issue.UnitId, out var unit);
                var site = unit?.SiteID is { } sid && sites.TryGetValue(sid, out var n) ? n : null;
                loaded.Add(new IssueRow(issue, unit, site, artifacts.GetValueOrDefault(issue.Id)));
            }
        }
        catch (Exception e)
        {
            Notify($"Could not load the follow-ups: {e.Message}", false);
        }

        _all = loaded;
        var open = _all.Count(i => i.Issue.IsOpen);
        var critical = _all.Count(i => i.Issue.IsOpen && i.Issue.Severity == TestIssues.Critical);
        var untold = _all.Count(i => i.Issue.IsOpen && i.Issue.NotifiedDate is null);
        Summary = $"{open} open · {critical} critical · {untold} not yet reported to the site";
        ApplyFilter(keep);
    }

    private void ApplyFilter() => ApplyFilter(Selected?.Issue.Id);

    /// <summary>Shows the loaded follow-ups that match the filter, keeping the follow-up <paramref name="keep"/> selected if it is still shown.</summary>
    private void ApplyFilter(int? keep)
    {
        var text = FilterText.Trim();
        Items.Clear();
        foreach (var row in _all)
            if (text.Length == 0 || Matches(row, text))
                Items.Add(row);

        Selected = null;
        for (var i = 0; i < Source.Rows.Count; i++)
            if (Source.Rows[i].Model is IssueRow { } row && row.Issue.Id == keep)
            {
                Source.RowSelection!.SelectedIndex = new IndexPath(i);
                break;
            }
        if (keep is not null && Selected is null) Selected = Items.FirstOrDefault(i => i.Issue.Id == keep);
        OnPropertyChanged(nameof(HasNoItems));
        OnPropertyChanged(nameof(NoMatches));
    }

    private static bool Matches(IssueRow row, string text) =>
        Contains(row.SiteName, text) || Contains(row.UnitText, text) || Contains(row.Issue.TestName, text)
        || Contains(row.Issue.Responsible, text) || Contains(row.Issue.Severity, text);

    private static bool Contains(string? value, string text) => value?.Contains(text, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Saves severity, responsibility and the date the site was told.</summary>
    [RelayCommand]
    private void SaveDetails()
    {
        if (!CanChange || Selected is not { } row) return;
        ValidationMessage = null;
        if (!InstrumentEditorViewModel.ParseDate(NotifiedText, out var notified))
        {
            ValidationMessage = "Enter the date the site was told as yyyy-mm-dd (or leave it empty).";
            return;
        }

        try
        {
            TestIssues.Update(row.Issue.Id, Severity, Responsible, notified);
            Notify("Follow-up saved");
            Refresh();
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            ValidationMessage = e.Message;
        }
    }

    /// <summary>"Told the site today": the most common update, in one click.</summary>
    [RelayCommand]
    private void NotifiedToday()
    {
        NotifiedText = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        SaveDetails();
    }

    [RelayCommand]
    private void Resolve()
    {
        if (!CanChange || Selected is not { } row) return;
        ValidationMessage = null;
        if (string.IsNullOrWhiteSpace(Resolution))
        {
            ValidationMessage = "Describe how the fault was fixed (for example: 'Collimator recalibrated by service; retest passed').";
            return;
        }

        if (!InstrumentEditorViewModel.ParseDate(NotifiedText, out var notified))
        {
            ValidationMessage = "Enter the date the site was told as yyyy-mm-dd (or leave it empty).";
            return;
        }

        try
        {
            // Resolve saves the details too, so nothing typed above is lost.
            TestIssues.Update(row.Issue.Id, Severity, Responsible, notified);
            TestIssues.Resolve(row.Issue.Id, Resolution, DateTime.UtcNow);
            Notify("Follow-up resolved");
            Refresh();
        }
        catch (Exception e) when (e is SqliteException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            ValidationMessage = e.Message;
        }
    }

    private void Notify(string message, bool success = true)
    {
        var toast = Toast.CreateToast("Follow-ups").WithContent(message).DismissOnClick();
        if (success) toast.ShowSuccess();
        else toast.Show();
    }
}

/// <summary>The audit trail (Admin): every recorded change, newest first, with a filter.</summary>
public partial class AuditLogViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private List<AuditEntry> _all = new();

    public AuditLogViewModel(DialogManager dialog)
    {
        _dialog = dialog;
        try
        {
            _all = AuditTrail.Recent(2000);
        }
        catch (SqliteException e)
        {
            Message = $"Could not read the audit trail: {e.Message}";
        }

        ApplyFilter();
    }

    public ObservableCollection<AuditEntry> Entries { get; } = new();
    public bool HasNoEntries => Entries.Count == 0;

    [ObservableProperty] private string? _filterText;
    partial void OnFilterTextChanged(string? value) => ApplyFilter();

    [ObservableProperty] private string? _message;

    public string CountText => $"{Entries.Count} of the latest {_all.Count} changes";

    private void ApplyFilter()
    {
        Entries.Clear();
        var words = (FilterText ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var e in _all)
        {
            var text = $"{e.UserName} {e.Entity} {e.EntityId} {e.Action} {e.Field} {e.OldValue} {e.NewValue}";
            if (words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase))) Entries.Add(e);
        }

        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(HasNoEntries));
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this);
}
