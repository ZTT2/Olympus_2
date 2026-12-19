using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One signed report in the Reissue Signed Reports dialog, ticked to reissue it.</summary>
public sealed partial class ReissueRow(ReissueCandidate candidate) : ObservableObject
{
    public ReissueCandidate Candidate { get; } = candidate;
    public string Title => $"{Candidate.Site} · {Candidate.Unit}";
    public string Detail => Candidate.Detail;

    [ObservableProperty] private bool _isChosen = true;
}

/// <summary>
/// Reissue Signed Reports… (B3.11, a template's ⋯ on the Report Templates page): the signed reports made with an older published version of
/// the template, all ticked, a version filter, the reason each report shows, and Save the reports as they are now (a ZIP) first. Reissue
/// moves each ticked report to the newest published version as an amendment (<see cref="ReportReissue"/>); nothing else of a report changes.
/// </summary>
public sealed partial class ReissueReportsViewModel : ViewModelBase
{
    public const string AllVersions = "All older versions";

    private readonly DialogManager _dialog;
    private readonly IReadOnlyList<ReissueRow> _all;
    private CancellationTokenSource? _cancel;

    public ReissueReportsViewModel(DialogManager dialog, ReportTemplate template, ReportTemplateVersion? target, IReadOnlyList<ReissueCandidate> candidates)
    {
        _dialog = dialog;
        Template = template;
        Target = target;
        _all = candidates.Select(c => new ReissueRow(c)).ToList();
        foreach (var row in _all) row.PropertyChanged += (_, _) => Counted();
        VersionChoices = new[] { AllVersions }.Concat(candidates.Select(c => c.FromVersionNumber).Distinct().OrderBy(n => n).Select(n => $"Version {n}")).ToList();
        _versionChoice = AllVersions;
        Rows = new ObservableCollection<ReissueRow>(_all);
    }

    public ReportTemplate Template { get; }
    public ReportTemplateVersion? Target { get; }

    public string DialogTitle => "Reissue Signed Reports";

    public string Lead => Target is { VersionNumber: { } n }
        ? $"{Template.Name}: signed reports made with an older version are drawn again with version {n} and the current letterhead. Readings, results, pass/fail and signatures do not change; each report becomes a new version with your reason."
        : $"{Template.Name} has no published version to reissue with.";

    public IReadOnlyList<string> VersionChoices { get; }

    /// <summary>Which older version's reports are listed ("All older versions" or "Version 3").</summary>
    [ObservableProperty] private string _versionChoice;

    partial void OnVersionChoiceChanged(string value)
    {
        Rows.Clear();
        foreach (var row in _all.Where(r => value == AllVersions || $"Version {r.Candidate.FromVersionNumber}" == value)) Rows.Add(row);
        Counted();
    }

    public ObservableCollection<ReissueRow> Rows { get; }
    public bool HasRows => _all.Count > 0;

    /// <summary>The ticked reports the filter shows.</summary>
    public IReadOnlyList<ReissueRow> Chosen => Rows.Where(r => r.IsChosen).ToList();

    public string CountText => $"{Chosen.Count} of {Rows.Count.Plural("report")} ticked";

    public string PrimaryText => $"Reissue {Chosen.Count.Plural("Report")}";

    [ObservableProperty] private string? _reason;

    /// <summary>Save the reports as they are now (a ZIP) before they are reissued; on by default.</summary>
    [ObservableProperty] private bool _saveOriginals = true;

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ReissueCommand))]
    private bool _isWorking;

    [ObservableProperty] private string? _progressText;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>What the page says after the dialog closed.</summary>
    public string? ResultText { get; private set; }

    /// <summary>Tick or untick every listed report.</summary>
    [RelayCommand]
    private void ChooseAll(bool chosen)
    {
        foreach (var row in Rows) row.IsChosen = chosen;
    }

    private void Counted()
    {
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(PrimaryText));
        ReissueCommand.NotifyCanExecuteChanged();
    }

    /// <summary>How each report is drawn as it is now (kept with its test), and how the optional ZIP of them is made and saved; tests replace them.</summary>
    internal Func<SignedReport, CancellationToken, Task<byte[]>> MakePdf { get; set; } = SignedReportArchive.IssuedCopyAsync;

    internal Func<IReadOnlyList<SignedReport>, IReadOnlyDictionary<int, byte[]>, IProgress<string>, CancellationToken, Task<byte[]>> MakeZip { get; set; } =
        async (reports, pdfs, progress, ct) => (await SignedReportArchive.BuildAsync(reports, progress, ct,
            (report, _) => pdfs.TryGetValue(report.Session.Id ?? 0, out var pdf) ? Task.FromResult(pdf) : throw new InvalidOperationException("Not made."))).Zip;

    internal Func<Control?, string, byte[], Task<string?>> SaveZip { get; set; } = (anchor, name, zip) =>
        ExportService.SaveAsync(anchor, "Save the reports as they are now", name, ExportService.ZipFile, () => Task.FromResult(zip));

    internal Func<IReadOnlyList<int>, int, string, IReadOnlyDictionary<int, byte[]>, List<ReissueOutcome>> Apply { get; set; } =
        (ids, target, reason, issued) => ReportReissue.Reissue(ids, target, reason, DateTime.UtcNow, issued);

    private bool CanReissue() => !IsWorking && Target is not null && Chosen.Count > 0;

    [RelayCommand(CanExecute = nameof(CanReissue))]
    private async Task Reissue(Control? anchor)
    {
        ValidationMessage = ReportReissue.Problem(Reason);
        if (ValidationMessage is not null || Target is not { } target) return;
        var chosen = Chosen.Select(r => r.Candidate).ToList();
        IsWorking = true;
        _cancel = new CancellationTokenSource();
        try
        {
            // Every report as it is now: each is kept with its test when it is reissued (a report that can't be drawn is left as it is).
            var reports = OriginalsOf(chosen);
            var issued = new Dictionary<int, byte[]>();
            for (var i = 0; i < reports.Count; i++)
            {
                if (_cancel.IsCancellationRequested) return;
                ProgressText = $"Keeping report {i + 1} of {reports.Count} as issued…";
                try
                {
                    if (reports[i].Session.Id is { } sessionId) issued[sessionId] = await MakePdf(reports[i], _cancel.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (InvalidOperationException e)
                {
                    NotDrawn(e);
                }
                catch (System.IO.IOException e)
                {
                    NotDrawn(e);
                }
                catch (ArgumentException e)
                {
                    NotDrawn(e);
                }
            }

            string? kept = null;
            if (SaveOriginals)
            {
                var stop = false;
                ValidationMessage = await AttemptAsync(async () =>
                {
                    byte[] zip;
                    try
                    {
                        zip = await MakeZip(reports, issued, new Progress<string>(t => ProgressText = t), _cancel.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        stop = true;
                        return;
                    }

                    kept = await SaveZip(anchor, $"{GlobalConfig.SafeFileName(Template.Name, "Template")}_before reissue_{DateTime.Today.ToIsoDay()}.zip", zip);
                    stop = kept is null;   // the Save dialog was cancelled: nothing is reissued
                }, "Could not save the reports as they are now; nothing was reissued.");
                if (ValidationMessage is not null || stop) return;
            }

            ProgressText = $"Reissuing {chosen.Count.Plural("report")}…";
            List<ReissueOutcome>? outcomes = null;
            var ids = chosen.Select(c => c.SessionId).ToList();
            var reason = Reason!.Trim();
            ValidationMessage = await AttemptAsync(async () => outcomes = await Task.Run(() => Apply(ids, target.Id, reason, issued)), "Could not reissue the reports.");
            if (ValidationMessage is not null || outcomes is null) return;
            var done = outcomes.Count(o => o.Reissued);
            var refused = outcomes.Where(o => !o.Reissued).ToList();
            ResultText = $"{done.Plural("report")} reissued with version {target.VersionNumber}" + (kept is null ? "." : $"; the earlier ones are in {kept}.") +
                         (refused.Count == 0 ? string.Empty : $" {refused.Count.Plural("report")} left as they were: {refused[0].Problem}");
            _dialog.Close(this, new CloseDialogOptions { Success = true });
        }
        finally
        {
            IsWorking = false;
            ProgressText = null;
            _cancel?.Dispose();
            _cancel = null;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        _cancel?.Cancel();
        _dialog.Close(this);
    }

    private static void NotDrawn(Exception e) => Services.LogService.Warn("Reissue: a report could not be drawn as issued; it is left as it is.", e);

    /// <summary>The chosen reports as the archive makes them (each with its site, unit and stored session).</summary>
    private static List<SignedReport> OriginalsOf(IEnumerable<ReissueCandidate> chosen)
    {
        var units = EquipmentManager.GetAllUnits().Where(u => u.id is not null).ToDictionary(u => u.id!.Value);
        var sites = EquipmentManager.GetAllSites().Where(s => s.SiteID is not null).ToDictionary(s => s.SiteID!.Value);
        var reports = new List<SignedReport>();
        foreach (var c in chosen)
            if (units.TryGetValue(c.UnitId, out var unit) && unit.SiteID is { } siteId && sites.TryGetValue(siteId, out var site)
                && TestManager.GetSession(c.SessionId) is { } session)
                reports.Add(new SignedReport(site, unit, session));
        return reports;
    }
}
