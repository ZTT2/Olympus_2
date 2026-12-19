using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Security › Audit trail (ADM-05): every recorded change, newest first, read in pages of
/// <see cref="PageSize"/> off the UI thread. The standard filter bar searches the whole trail (debounced) with chips for the
/// user, the record kind and a date range; Load Older reads the next page further back; Open (Enter) on a site or unit entry
/// opens that record in the Site Workspace.
/// </summary>
public sealed partial class AdminAuditTrailViewModel : ObservableObject, IDisposable
{
    public const int PageSize = 200;
    public const string UserKey = "User", RecordKey = "Record", PeriodKey = "Period";
    public const string LastDay = "Last 24 hours", LastWeek = "Last 7 days", LastMonth = "Last 30 days", LastYear = "Last 12 months";

    private readonly LoadState _loading;
    private readonly Action<string, string, bool> _notify;
    private int _generation;

    public AdminAuditTrailViewModel(LoadState loading, Action<string, string, bool>? notify = null)
    {
        _loading = loading;
        _notify = notify ?? ((_, _, _) => { });
        Filters.Changed += OnFiltersChanged;
    }

    // ------------------------------------------------------------- ADM.01: export the filtered trail

    /// <summary>"Audit trail 2026-12-11.csv".</summary>
    internal static string ExportFileName(DateTime today) => $"Audit trail {today.ToIsoDay()}.csv";

    /// <summary>The CSV of every entry the current filters keep (not only the pages read so far), read off the UI thread.</summary>
    internal Task<string> BuildCsvAsync()
    {
        var query = Filters.Query;
        var since = Since(query.ValueOf(PeriodKey), DateTime.UtcNow);
        return Task.Run(() => CsvWriter.AuditTrail(AuditTrail.Filtered(query.ValueOf(UserKey), query.ValueOf(RecordKey), since, query.Terms)));
    }

    /// <summary>Export CSV…: saves the filtered trail (user, record, field, old and new value, time) for auditors.</summary>
    [RelayCommand]
    private async Task ExportCsv(Avalonia.Controls.Control? anchor)
    {
        try
        {
            var saved = await ExportService.SaveAsync(anchor, "Export the audit trail", ExportFileName(DateTime.Today), ExportService.CsvFile,
                async () => System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(await BuildCsvAsync())).ToArray());
            if (saved is not null) _notify("Audit trail", $"Saved {saved}", true);
        }
        catch (IOException e) { ExportFailed(e); }
        catch (UnauthorizedAccessException e) { ExportFailed(e); }
        catch (Microsoft.Data.Sqlite.SqliteException e) { ExportFailed(e); }
        catch (InvalidOperationException e) { ExportFailed(e); }
    }

    private void ExportFailed(Exception e)
    {
        LogService.Error("Could not export the audit trail", e);
        _notify("Audit trail", UserMessages.For(e, "Could not export the audit trail."), false);
    }

    /// <summary>B5.23 Verify audit chain: checks every hash off the UI thread and says where the chain first breaks.</summary>
    [RelayCommand]
    private async Task VerifyChain()
    {
        try
        {
            var result = await Task.Run(() =>
            {
                AuditChain.SealPending();   // entries that arrived by sync; Verify itself writes nothing
                return AuditChain.Verify();
            });
            _notify("Audit chain", result.Summary, result.IsWhole);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Error("Could not verify the audit chain", e);
            _notify("Audit chain", UserMessages.For(e, "Could not verify the audit chain."), false);
        }
    }

    public FilterBarState Filters { get; } = new();

    public BulkObservableCollection<AuditEntry> Entries { get; } = new();

    /// <summary>The first page has not been read yet: skeleton rows instead of the table.</summary>
    [ObservableProperty] private bool _showsSkeleton = true;

    /// <summary>The last page read was full, so older entries may exist: Load Older is offered.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(LoadOlderCommand))]
    private bool _hasMore;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    private AuditEntry? _selected;

    /// <summary>"200 changes shown · more older ones" / "14 changes".</summary>
    public string CountText => HasMore ? $"{Entries.Count.Plural("change")} shown · Load Older for more" : Entries.Count.Plural("change");

    public bool HasNoEntries => !ShowsSkeleton && Entries.Count == 0;

    /// <summary>Reads the chips' choices and the newest page (the tab's first open, F5).</summary>
    public async Task LoadAsync()
    {
        await _loading.RunHeavy("the audit trail's names", AuditTrail.Names, names =>
        {
            SetChoices(UserKey, "User", names.Users);
            SetChoices(RecordKey, "Record", names.Entities);
            if (Filters.Chip(PeriodKey) is null) Filters.AddChoice(PeriodKey, "Date", new[] { LastDay, LastWeek, LastMonth, LastYear });
        });
        await ReadPageAsync(older: false);
    }

    // A choice chip's options are fixed when it is made: a new user or record kind replaces the chip, keeping its value when it still applies.
    private void SetChoices(string key, string label, IReadOnlyList<string> options)
    {
        var old = Filters.Chip(key);
        if (old is not null && old.Options.SequenceEqual(options)) return;
        if (old is not null) Filters.Remove(old);
        if (options.Count == 0) return;
        var chip = Filters.AddChoice(key, label, options);
        if (old?.Value is { } value && options.Contains(value)) chip.Value = value;
    }

    private void OnFiltersChanged(object? sender, EventArgs e) => _ = ReadPageAsync(older: false);

    [RelayCommand(CanExecute = nameof(HasMore))]
    private Task LoadOlder() => ReadPageAsync(older: true);

    /// <summary>The cut-off of the Date chip's value, in UTC, or null for any date.</summary>
    internal static DateTime? Since(string? period, DateTime nowUtc) => period switch
    {
        LastDay => nowUtc.AddDays(-1),
        LastWeek => nowUtc.AddDays(-7),
        LastMonth => nowUtc.AddDays(-30),
        LastYear => nowUtc.AddYears(-1),
        _ => null
    };

    private Task ReadPageAsync(bool older)
    {
        var generation = ++_generation;
        var query = Filters.Query;
        var before = older ? Entries.LastOrDefault()?.Id : null;
        var since = Since(query.ValueOf(PeriodKey), DateTime.UtcNow);
        return _loading.RunHeavy("the audit trail",
            () => AuditTrail.Page(before, PageSize, query.ValueOf(UserKey), query.ValueOf(RecordKey), since, query.Terms),
            page =>
            {
                if (generation != _generation) return;   // the filters changed meanwhile: a newer read is coming
                Entries.ReplaceAll(older ? Entries.Concat(page).ToList() : page);
                HasMore = page.Count == PageSize;
                ShowsSkeleton = false;
                OnPropertyChanged(nameof(CountText));
                OnPropertyChanged(nameof(HasNoEntries));
            });
    }

    /// <summary>A site or unit entry opens its record in the Site Workspace; other records have no page of their own to open.</summary>
    public bool CanOpen(AuditEntry? entry) =>
        SiteWorkspaceNavigator.IsAvailable && entry is { Entity: "Site" or "Unit" } && int.TryParse(entry.EntityId, out _);

    private bool CanOpenSelected => CanOpen(Selected);

    [RelayCommand(CanExecute = nameof(CanOpenSelected))]
    private void Open()
    {
        if (Selected is not { } entry || !int.TryParse(entry.EntityId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) return;
        if (entry.Entity == "Site")
        {
            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Site(id) with { ReturnLabel = "Administration · Audit trail" });
            return;
        }

        var siteId = Db.Query("SELECT SiteID FROM Units WHERE ID = $id", r => r.Int(0), ("$id", id)).FirstOrDefault();
        if (siteId is { } site)
            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Unit(site, id) with { ReturnLabel = "Administration · Audit trail" });
    }

    public void Dispose() => Filters.Dispose();
}
