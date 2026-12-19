using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;
using Olympus_2.Views;
using Olympus_2.Data;
using ShadUI;

namespace Olympus_2.ViewModels;

// The QC page as a cross-site lens (QC-01, QC-03, QC-10): the list of every unit's QC takes the place of the site cards, and a row
// opens the unit in the Site Workspace's QC tab (QC-02). The same view model, made for one site (ForSite), is what that tab hosts:
// the floor plan, the overview, the day grid and the check details of one site, without the list, the All Sites button or the
// site switcher. Without the hub (a technologist, tests) a row opens the site's floor plan on this page.
public partial class QualityControlViewModel : IQcLensHost, IKeptPage
{
    /// <summary>The site the Site Workspace's QC tab shows; null on the QC page itself.</summary>
    private readonly int? _hostedSiteId;

    /// <summary>The unit to open in the details bar once the site's units are read (a hand-off, Show Floor Plan Here).</summary>
    private int? _openUnitAfterLoad;

    private QcLensViewModel? _lens;

    /// <summary>The site's QC for the Site Workspace's QC tab (QC-02): that site only, opened on <paramref name="unitId"/> when given.</summary>
    public static QualityControlViewModel ForSite(int siteId, int? unitId) => new(siteId, unitId);

    /// <summary>Shown inside the Site Workspace's QC tab: no cross-site list, no All Sites, no site switcher.</summary>
    public bool IsHosted => _hostedSiteId is not null;

    /// <summary>The site this view model is for, when hosted.</summary>
    public int? HostedSiteId => _hostedSiteId;

    /// <summary>The band's back button: All Sites (the list) on the page, none in the hub.</summary>
    public IRelayCommand? BandBackCommand => IsHosted ? null : ShowSitePickerCommand;

    /// <summary>The cross-site list (QC-01); null in the hub's QC tab.</summary>
    public QcLensViewModel? Lens => IsHosted ? null : _lens ??= new QcLensViewModel(this);

    /// <summary>The list takes the page (where the site cards were).</summary>
    public bool IsLensOpen => !IsHosted && IsSitePickerOpen;

    partial void OnIsSitePickerOpenChanged(bool value) => OnPropertyChanged(nameof(IsLensOpen));

    /// <summary>
    /// The unit the hosted tab is for (the hub's record is a unit): the floor plan, overview and grid show that unit only.
    /// Null on the QC page and when the hub's record is the site.
    /// </summary>
    private int? _hostedUnitId;

    /// <summary>The unit the hosted tab shows on its own; null shows every unit of the site.</summary>
    public int? HostedUnitId => _hostedUnitId;

    /// <summary>The site read cut down to the hosted unit (the whole read on the page or for a site record).</summary>
    private QcSiteData ScopedToHostedUnit(QcSiteData loaded) => _hostedUnitId is { } unitId
        ? loaded with
        {
            Units = loaded.Units.Where(u => u.Unit.id == unitId).ToList(),
            Records = loaded.Records.Where(r => r.UnitId == unitId).ToList()
        }
        : loaded;

    /// <summary>Shows a unit in the hosted tab (the hub selected another unit of the same site) on its own; null shows every unit.</summary>
    public void ShowUnit(int? unitId)
    {
        if (!IsHosted)
        {
            if (unitId is null) ShowAllUnits();
            else
            {
                _openUnitAfterLoad = unitId;
                OpenPendingUnit();
            }

            return;
        }

        if (_hostedUnitId == unitId) return;
        _hostedUnitId = unitId;
        _openUnitAfterLoad = unitId;
        OnPropertyChanged(nameof(HostedUnitId));
        LoadUnits();   // read again for the new scope: the overview and floor plan count this unit only
    }

    /// <summary>Opens the unit asked for once its site's units are shown.</summary>
    private void OpenPendingUnit()
    {
        if (_openUnitAfterLoad is not { } unitId || UnitChoices.FirstOrDefault(c => c.Unit?.Unit.id == unitId) is not { } choice) return;
        _openUnitAfterLoad = null;
        SelectedUnitChoice = choice;
    }

    /// <summary>Reads every unit's QC and the records awaiting review for the list (one read; QC-09).</summary>
    [RelayCommand]
    private void LoadLens()
    {
        if (IsHosted) return;
        _ = Loading.RunHeavy("the QC list", () => QcLensData.Read(DateTime.Today, VisibleSiteIds()), read =>
        {
            // The site cards' tallies come from the same read (QC-09: no second standing read for them).
            _siteTallies = read.Units.GroupBy(u => u.SiteId).ToDictionary(g => g.Key, g => new QcSiteTally(g.Count(), g.Count(u => u.Checks > 0),
                g.Sum(u => u.Due), g.Sum(u => u.Missed), g.Sum(u => u.OutOfLimit)));
            RebuildSiteCards();
            _ = Lens!.Show(read);
        });
    }

    // ------------------------------------------------------------------ IQcLensHost

    bool IQcLensHost.CanReview => CanEdit;

    void IQcLensHost.OpenUnit(QcLensRow row)
    {
        if (CanEdit && SiteWorkspaceNavigator.IsAvailable)
        {
            var attention = Lens?.AllRows.Count(r => r.Severity <= 1) ?? 0;
            SiteWorkspaceNavigator.Open(SiteWorkspaceRequest.Unit(row.SiteId, row.UnitId, WorkspaceTabKind.Qc) with
            {
                ReturnLabel = attention switch { 0 => "QC", 1 => "QC · 1 unit needs attention", _ => $"QC · {attention} units need attention" }
            });
            return;
        }

        ShowHere(row.SiteId, row.UnitId);
    }

    void IQcLensHost.ShowHere(int siteId, int? unitId) => ShowHere(siteId, unitId);

    void IQcLensHost.ScheduleWeeklyDigest(int? siteId, string? siteName, string? groupKey)
    {
        if (ScheduleExportViewModel.OpenForReport(Dialog, ExportSource.QcWeeklyDigest, siteId, siteName, groupKey) is { } problem) NotifyUser("Schedule this report", problem, false);
    }

    private void ShowHere(int siteId, int? unitId)
    {
        if (Sites.FirstOrDefault(s => s.SiteID == siteId) is not { } site) return;
        _openUnitAfterLoad = unitId;
        var same = SelectedSite?.SiteID == siteId;
        SelectedSite = site;
        IsSitePickerOpen = false;
        if (same) LoadUnits();   // the same site: read it again, then open the unit
    }

    void IQcLensHost.MarkReviewed(IReadOnlyList<QcReviewRow> rows)
    {
        if (!CanEdit || rows.Count == 0) return;
        var ids = rows.Select(r => r.RecordId).ToList();
        if (Try("QC", () => QualityControl.ReviewAll(ids, QualityControl.Reviewed, null, DateTime.Now),
                rows.Count == 1 ? "Record reviewed" : $"{rows.Count.Plural("record")} reviewed", "Could not review the records."))
            LoadLens();
    }

    void IQcLensHost.Reject(IReadOnlyList<QcReviewRow> rows)
    {
        if (!CanEdit || rows.Count == 0) return;
        if (!_decisionDialogRegistered)
        {
            Dialog.Register<DecisionNoteView, DecisionNoteViewModel>();
            _decisionDialogRegistered = true;
        }

        var ids = rows.Select(r => r.RecordId).ToList();
        var what = rows.Count == 1
            ? $"{rows[0].UnitText} · {rows[0].CheckName} · {rows[0].WhenText} · {rows[0].ValueText} · {rows[0].EnteredBy}"
            : $"{rows.Count.Plural("record")} from {rows.Select(r => r.UnitText).Distinct().Count().Plural("unit")}";
        Dialog.CreateDialog(new DecisionNoteViewModel(Dialog, rows.Count == 1 ? "Reject QC Record" : "Reject QC Records",
                "The technologist's values stay in the history, marked Rejected, with this note.", what, "Reject",
                "Could not reject the records.", note => QualityControl.ReviewAll(ids, QualityControl.Rejected, note, DateTime.Now)))
            .WithSuccessCallback(_ =>
            {
                NotifyUser("QC", rows.Count == 1 ? "Record rejected" : $"{rows.Count.Plural("record")} rejected");
                LoadLens();
            })
            .Dismissible()
            .Show();
    }

    void IQcLensHost.Reload() => LoadSites();

    /// <summary>QC.12: last week's digest of one site, the sites of a group or every site, saved as a PDF (one page per site).</summary>
    void IQcLensHost.SaveWeeklyDigest(int? siteId, IReadOnlySet<int>? groupSites, string? groupName) => _ = TryAsync("Weekly QC digest", async () =>
    {
        var week = Olympus_2.Models.Qc.QcWeeklyDigest.LastWeek(DateTime.Today);
        var digests = await Loader.Heavy(() => Olympus_2.Models.Qc.QcWeeklyDigest.Read(week, DateTime.Today, siteId, groupSites));
        if (digests.Count == 0)
        {
            NotifyUser("Weekly QC digest", "No site has QC checks for last week.", false);
            return;
        }

        var name = digests.Count == 1 ? digests[0].SiteName : groupName ?? "All sites";
        var saved = await ExportService.SaveAsync(null, "Save the weekly QC digest", QcDigestPdfService.FileName(name, week), ExportService.PdfFile,
            () => System.Threading.Tasks.Task.Run(() => QcDigestPdfService.GeneratePdf(digests)));
        if (saved is not null) NotifyUser("Weekly QC digest", $"{digests.Count.Plural("site")} saved: {saved}");
    }, failure: "Could not make the weekly QC digest.");

    /// <summary>Back on the page: the list (and the open site) read again; filters, selection and ticks stay.</summary>
    public void RefreshOnReturn()
    {
        LoadSites();
        if (IsSiteOpen) LoadUnits();
    }
}
