using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Messages;

/// <summary>
/// The context rail beside an open conversation (MSG.01, staff only, a view option): the site, the unit the conversation is about
/// with its QC trend, open follow-ups and service calls (shared block 10), the site's next visit and last report, so a physicist
/// answers without leaving the page, and what changed on the site and its units in the last 30 days (shared change feed, block 26).
/// </summary>
public sealed partial class MessagesViewModel
{
    /// <summary>Reads the rail's facts (tests replace it).</summary>
    internal Func<int, int?, DateTime, ConversationContextSummary> ReadContext { get; set; } = ConversationContext.Read;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasContext), nameof(ShowsContextRail))]
    private ConversationContextSummary? _context;

    public bool HasContext => Context is not null;

    /// <summary>The rail is on for this account (Context rail in the conversation's header turns it off and on).</summary>
    public bool ContextRailOn => !_marks.HidesContextRail;

    public bool ShowsContextRail => IsStaff && ContextRailOn && HasSelection && HasContext;

    public string ContextSiteName => Selected?.SiteName ?? "";

    /// <summary>"GE Optima CT660 (SN-1) · CT", or null when the conversation is about no one unit.</summary>
    public string? ContextUnitText => Context?.UnitId is { } id && _sources?.Units.TryGetValue(id, out var unit) == true
        ? $"{ExportService.UnitLabel(unit)} · {unit.Modality}" : null;

    public bool HasContextUnit => Context?.Unit is not null;

    public string? ContextServiceStatus => Context?.UnitId is { } id && _sources?.Units.TryGetValue(id, out var unit) == true
        ? unit.ServiceStatus.NullIfBlank() : null;

    public bool HasContextServiceStatus => ContextServiceStatus is not null;

    public string ContextQcText => Context?.Unit is { } u ? $"QC: {u.QcTrendText}" + (u.QcOutOfLimit30Days > 0 ? $" · {u.QcOutOfLimit30Days} out of limit in 30 days" : "") : "";

    public IReadOnlyList<string> ContextUnitLines => Context?.Unit is not { } u ? []
        : u.OpenFollowUps.Select(f => $"Follow-up: {f.TestName} · {f.Severity} · open {Math.Max(0, (int)(_now().Date - f.Opened.Date).TotalDays)} d")
            .Concat(u.OpenServiceCalls.Select(c => "Service call open since " + c.OpenedDate.ToIsoDay()))
            .Append(u.NextVisit is { } next ? "Unit's next visit: " + next.ToIsoDay() : "Unit has no visit planned")
            .Append(u.LastSignedTest is { } last ? "Last signed test: " + last.ToIsoDay() : "No signed test yet")
            .ToList();

    private int _contextRun;

    /// <summary>Reads the rail for the open row (staff, rail on) off the UI thread; a read overtaken by another row is dropped.</summary>
    private void LoadContext()
    {
        Context = null;
        NotifyContext();
        if (!IsStaff || !ContextRailOn || Selected is not { } row) return;
        var run = ++_contextRun;
        var siteId = row.Entry.SiteId;
        var unitId = MessageTriage.UnitOf(row.Entry);
        var today = _now();
        var read = ReadContext;
        _ = LoadContextAsync(run, () => read(siteId, unitId, today));
    }

    private async Task LoadContextAsync(int run, Func<ConversationContextSummary> read)
    {
        try
        {
            var context = await Loader.Heavy(read);
            if (run != _contextRun) return;
            Context = context;
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("The context rail could not be read.", e);
        }
        NotifyContext();
    }

    private void NotifyContext()
    {
        foreach (var name in new[]
                 {
                     nameof(ShowsContextRail), nameof(ContextSiteName), nameof(ContextUnitText), nameof(HasContextUnit), nameof(ContextServiceStatus),
                     nameof(HasContextServiceStatus), nameof(ContextQcText), nameof(ContextUnitLines), nameof(ContextRailOn)
                 })
            OnPropertyChanged(name);
    }

    /// <summary>Context rail on or off (kept for the account on this computer).</summary>
    [RelayCommand]
    private void ToggleContextRail()
    {
        _marks.HidesContextRail = !_marks.HidesContextRail;
        StoreMarks();
        LoadContext();
    }
}
