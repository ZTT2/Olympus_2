using Avalonia.Headless.XUnit;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
///     The QC page as a cross-site lens (QC-01, QC-03, QC-10): one row per unit at every site, worst first, the filter chips with
///     their counts, the Awaiting review tab, a row's hand-off to the Site Workspace's QC tab and the QC tab itself (QC-02).
/// </summary>
public class QcLensTests
{
    private sealed record Seeded(TestDatabase Db, Units Failing, Units Fine, Units Bare, Units North, int FailingCheck, int Waiting);

    /// <summary>
    ///     Test Hospital: a unit out of limit today (and a technologist's record awaiting review), a unit recorded in limit, a unit
    ///     with no checklist; North Clinic: one unit with no checklist.
    /// </summary>
    private static Seeded Seed()
    {
        var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, failing) = db.AddSiteAndUnit();
        var fine = new Units
        {
            SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "SN-CT", Room = "CT 1", Department = "Radiology"
        };
        var bare = new Units
        {
            SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Optima", SerialNumber = "SN-CT2", Room = "CT 2", Department = "Radiology"
        };
        Assert.True(EquipmentManager.AddUnit(fine));
        Assert.True(EquipmentManager.AddUnit(bare));
        var (_, north) = db.AddSiteAndUnit("North Clinic", "SN-N1");
        GlobalConfig.currentUser = new User { UserId = 97, Username = "phys.lens", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

        QcCheck Daily(Units unit) => new()
        {
            UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, LowLimit = 1, HighLimit = 2, Units = "cGy",
            CreatedDate = DateTime.Today.AddDays(-10), WorkingDays = QcWorkingDays.EveryDay
        };
        var failingCheck = QualityControl.AddCheck(Daily(failing));
        var fineCheck = QualityControl.AddCheck(Daily(fine));
        for (var d = 1; d <= 5; d++)
        {
            QualityControl.Record(failingCheck, DateTime.Today.AddDays(-d), 1.5, "Tech");
            QualityControl.Record(fineCheck, DateTime.Today.AddDays(-d), 1.5, "Tech");
        }

        QualityControl.Record(fineCheck, DateTime.Today, 1.5, "Tech");
        var waiting = QualityControl.Record(failingCheck, DateTime.Today, 3, "Sam Tech").Id;
        Db.Execute("UPDATE QcRecords SET ReviewState = $a WHERE ID = $id", ("$a", ClientWrites.AwaitingReview), ("$id", waiting));
        return new Seeded(db, failing, fine, bare, north, failingCheck, waiting);
    }

    [Fact]
    public void The_lens_reads_every_units_qc_and_the_records_awaiting_review_in_one_go()
    {
        var s = Seed();
        using (s.Db)
        {
            try
            {
                var read = QcLensData.Read(DateTime.Today);

                Assert.Equal(4, read.Units.Count);
                var failing = read.Units.Single(u => u.Unit.id == s.Failing.id);
                Assert.Equal((1, 1, 1), (failing.Checks, failing.OutOfLimit, failing.AwaitingReview));
                Assert.Equal(DateTime.Today, failing.LastRecorded);
                var fine = read.Units.Single(u => u.Unit.id == s.Fine.id);
                Assert.Equal((0, 0, 0, 0), (fine.Due, fine.Missed, fine.OutOfLimit, fine.AwaitingReview));
                Assert.Equal("North Clinic", read.Units.Single(u => u.Unit.id == s.North.id).SiteName);

                var item = Assert.Single(read.AwaitingReview);
                Assert.Equal(s.Waiting, item.Record.Id);
                Assert.Equal("Output constancy", item.CheckName);
                Assert.Equal("1 to 2 cGy", item.LimitText);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public async Task The_page_opens_on_the_list_worst_first_and_the_chips_filter_it()
    {
        var s = Seed();
        using (s.Db)
        {
            try
            {
                var page = new QualityControlViewModel();
                var lens = page.Lens!;
                await lens.ApplyFilters();

                Assert.True(page.IsLensOpen);
                Assert.Equal("All sites", lens.ScopeText);
                Assert.Equal(QcLensRow.OutOfLimitWord, lens.Rows[0].StatusWord);
                Assert.Equal(s.Failing.id, lens.Rows[0].UnitId);
                Assert.Equal(QcLensRow.UpToDateWord, lens.Rows[1].StatusWord);
                Assert.All(lens.Rows.Skip(2), r => Assert.Equal(QcLensRow.NoChecklistWord, r.StatusWord));
                Assert.Equal(1, lens.Filters.Chip(QcLensViewModel.OutOfLimitKey)!.Count);
                Assert.Equal(2, lens.Filters.Chip(QcLensViewModel.NoChecklistKey)!.Count);
                Assert.Equal(1, lens.ReviewCount);

                lens.Filters.Chip(QcLensViewModel.NoChecklistKey)!.IsActive = true;
                await lens.ApplyFilters();
                Assert.Equal(new[] { s.Bare.id, s.North.id }.Order(), lens.Rows.Select(r => (int?)r.UnitId).Order());

                lens.Filters.Chip(QcLensViewModel.OutOfLimitKey)!.IsActive = true;   // chips add up: either state
                await lens.ApplyFilters();
                Assert.Equal(3, lens.Rows.Count);

                lens.Filters.ClearAll();
                lens.Filters.Chip(QcLensViewModel.SiteKey)!.Value = "North Clinic";
                await lens.ApplyFilters();
                Assert.Equal("North Clinic", lens.ScopeText);
                Assert.Equal(s.North.id, Assert.Single(lens.Rows).UnitId);
                Assert.Empty(lens.ReviewRows);   // the Site chip filters the Awaiting review tab too
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public async Task A_row_opens_the_units_qc_in_the_site_workspace_or_here_without_the_hub()
    {
        var s = Seed();
        using (s.Db)
        {
            var previous = SiteWorkspaceNavigator.OpenHandler;
            try
            {
                var page = new QualityControlViewModel();
                var lens = page.Lens!;
                await lens.ApplyFilters();
                lens.SelectedRow = lens.Rows.Single(r => r.UnitId == s.Failing.id);

                SiteWorkspaceRequest? asked = null;
                SiteWorkspaceNavigator.OpenHandler = r => asked = r;
                lens.OpenCommand.Execute(null);
                Assert.Equal(SiteWorkspaceRequest.Unit(s.Failing.SiteID!.Value, s.Failing.id!.Value, WorkspaceTabKind.Qc) with { ReturnLabel = "QC · 1 unit needs attention" }, asked);
                Assert.True(page.IsLensOpen);

                SiteWorkspaceNavigator.OpenHandler = null;   // no hub (tests, a technologist): the floor plan here, the unit open
                lens.OpenCommand.Execute(null);
                Assert.False(page.IsLensOpen);
                Assert.Equal(s.Failing.SiteID, page.SelectedSite?.SiteID);
                Assert.Equal(s.Failing.id, page.SelectedUnitChoice?.Unit?.Unit.id);
            }
            finally
            {
                SiteWorkspaceNavigator.OpenHandler = previous;
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public async Task Ticked_records_awaiting_review_are_marked_reviewed_at_once()
    {
        var s = Seed();
        using (s.Db)
        {
            try
            {
                var page = new QualityControlViewModel();
                var lens = page.Lens!;
                await lens.ApplyFilters();
                var row = Assert.Single(lens.ReviewRows);
                Assert.Equal(QcLensRow.OutOfLimitWord, row.ResultWord);
                Assert.Equal("Sam Tech", row.EnteredBy);
                Assert.False(lens.HasChecked);

                lens.ToggleAllReviewCommand.Execute(null);
                Assert.Equal("1 selected", lens.CheckedText);
                lens.MarkReviewedCommand.Execute(null);
                await lens.ApplyFilters();

                Assert.Empty(lens.ReviewRows);
                Assert.Equal(0, QualityControl.AwaitingReviewCount(null));
                Assert.Equal(QualityControl.Reviewed, QualityControl.History(s.FailingCheck).Single(r => r.Id == s.Waiting).ReviewState);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_site_workspace_qc_tab_hosts_the_sites_qc_with_the_unit_open()
    {
        var s = Seed();
        using (s.Db)
        {
            CalendarTaskRepository.EnsureTables();
            try
            {
                var hub = new SiteWorkspaceViewModel();
                hub.Show(s.Failing.SiteID!.Value, s.Failing.id, WorkspaceTabKind.Qc);

                Assert.Equal(WorkspaceTabKind.Qc, hub.SelectedTab?.Kind);
                Assert.False(hub.IsList);
                var qc = Assert.IsType<QualityControlViewModel>(hub.QcContent);
                Assert.True(qc.IsHosted);
                Assert.Null(qc.Lens);
                Assert.Null(qc.BandBackCommand);
                Assert.True(qc.IsSiteOpen);
                Assert.Single(qc.Sites);
                Assert.Equal(s.Failing.id, qc.SelectedUnitChoice?.Unit?.Unit.id);

                hub.GoTo(WorkspaceTabKind.Overview);
                Assert.Null(hub.QcContent);   // the view leaves the tree with its tab
                hub.GoTo(WorkspaceTabKind.Qc);
                Assert.Same(qc, hub.QcContent);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    /// <summary>Regression: a unit's QC tab showed the QC of every unit of the site; it shows the selected unit only.</summary>
    [AvaloniaFact]
    public void A_units_qc_tab_shows_that_unit_only_and_the_sites_shows_every_unit()
    {
        var s = Seed();
        using (s.Db)
        {
            CalendarTaskRepository.EnsureTables();
            try
            {
                var siteId = s.Failing.SiteID!.Value;
                var hub = new SiteWorkspaceViewModel();
                hub.Show(siteId, s.Failing.id, WorkspaceTabKind.Qc);

                var qc = Assert.IsType<QualityControlViewModel>(hub.QcContent);
                Assert.Equal(s.Failing.id, Assert.Single(qc.Units).Unit.id);
                Assert.Equal(s.Failing.id, Assert.Single(qc.GridUnits).Unit.Unit.id);
                Assert.Equal(s.Failing.id, Assert.Single(qc.FloorGroups.SelectMany(g => g.Rows).SelectMany(r => r.Tiles)).UnitId);

                hub.Show(siteId, s.Fine.id, WorkspaceTabKind.Qc);   // another unit of the same site
                Assert.Same(qc, hub.QcContent);
                Assert.Equal(s.Fine.id, Assert.Single(qc.Units).Unit.id);
                Assert.Equal(s.Fine.id, qc.SelectedUnitChoice?.Unit?.Unit.id);

                hub.Show(siteId, null, WorkspaceTabKind.Qc);   // the site's record: every unit
                Assert.Equal(3, qc.Units.Count);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }
}
