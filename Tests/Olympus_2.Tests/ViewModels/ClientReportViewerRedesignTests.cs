using System;
using System.Linq;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Client Report Viewer's wave 7 behaviour (CRV-01..10): the only site opens at once, site tabs, dose reports read when their
/// tab opens, the units' filter chips, unit tabs read when opened, the Overview summary and the request side sheet.
/// </summary>
public class ClientReportViewerRedesignTests
{
    private static User AddAccount(string username, int level)
    {
        var signedIn = GlobalConfig.currentUser;
        GlobalConfig.currentUser = null;
        try
        {
            var id = UserManager.AddUser(new User { Username = username, FirstName = username, AccessLevel = level }, "test-pass");
            return UserManager.GetUser(id)!;
        }
        finally
        {
            GlobalConfig.currentUser = signedIn;
        }
    }

    private static (int SiteId, Units Unit) ClientWithOneSite(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var client = AddAccount("client", AccessLevels.Client);
        ClientAccess.SetSites(client.UserId, new[] { site.SiteID!.Value });
        GlobalConfig.currentUser = client;
        return (site.SiteID!.Value, unit);
    }

    [AvaloniaFact]
    public void The_only_site_opens_at_once_with_the_client_header_actions()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (siteId, unit) = ClientWithOneSite(db);
            var page = new ClientReportViewerViewModel();

            Assert.True(page.IsSiteOpen);                                     // CRV-02
            Assert.Equal(siteId, page.SwitcherSite?.SiteID);
            Assert.Same(page.RequestVisitCommand, page.HeaderVisitCommand);   // CRV-01
            Assert.False(page.HasSeveralSites);
            Assert.False(page.CanRequestRetest);

            page.SelectUnit(unit.id);
            Assert.True(page.CanRequestRetest);
            Assert.Equal($"Request a retest of {Units.MakeModelLabel(unit)}", page.RequestRetestText);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_physicist_sees_no_request_actions()
    {
        using var db = TestDatabase.Create();
        try
        {
            db.AddSiteAndUnit("North Clinic", "SN-N");
            GlobalConfig.currentUser = AddAccount("phys", AccessLevels.Physicist);
            var page = new ClientReportViewerViewModel();
            Assert.Null(page.HeaderVisitCommand);
            Assert.False(page.CanRequestRetest);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Dose_reports_are_read_only_when_their_tab_opens()
    {
        using var db = TestDatabase.Create();
        try
        {
            ClientWithOneSite(db);
            var page = new ClientReportViewerViewModel();
            Assert.Equal(ClientReportViewerViewModel.UnitsSiteTab, page.SiteTabIndex);
            Assert.False(page.DoseReportsRead);
            Assert.Null(page.DoseReportCount);                                // never 0 before it is known

            page.SiteTabIndex = ClientReportViewerViewModel.DoseReportsSiteTab;
            Assert.True(page.DoseReportsRead);
            Assert.Equal(0, page.DoseReportCount);
            Assert.True(page.ShowDosimetry);
            Assert.Equal(ClientReportViewerViewModel.DosimetryMode, page.ViewMode);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Test_reports_are_read_when_their_tab_opens()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (_, unit) = ClientWithOneSite(db);
            var page = new ClientReportViewerViewModel();
            page.SelectUnit(unit.id);
            Assert.Equal(ClientReportViewerViewModel.OverviewTab, page.SelectedUnitTabIndex);
            Assert.False(page.Testing.HasUnit);                              // CRV-06: not read on the Overview
            Assert.Null(page.TestReportCount);

            page.SelectedUnitTabIndex = ClientReportViewerViewModel.TestReportsTab;
            Assert.True(page.Testing.HasUnit);
            Assert.Equal(0, page.TestReportCount);
            Assert.True(page.Testing.IsClientView);                          // CRV-07: report rows, no toolbar
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_chips_narrow_the_units_and_Retired_follows_Show_retired()
    {
        using var db = TestDatabase.Create();
        try
        {
            ClientWithOneSite(db);
            var page = new ClientReportViewerViewModel();
            Assert.NotEmpty(GroupedRows.Items(page.UnitGroups));

            // A never-tested unit counts as overdue; nothing is due soon.
            page.Filters.Chip(ClientReportViewerViewModel.DueSoonChip)!.IsActive = true;
            Assert.Empty(GroupedRows.Items(page.UnitGroups));
            Assert.True(page.NoUnitsMatch);
            page.ClearUnitFiltersCommand.Execute(null);
            Assert.NotEmpty(GroupedRows.Items(page.UnitGroups));
            Assert.False(page.NoUnitsMatch);

            page.ShowRetired = true;
            Assert.True(page.Filters.IsOn(ClientReportViewerViewModel.RetiredChip));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void The_overview_says_what_the_status_means()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (_, unit) = ClientWithOneSite(db);
            var page = new ClientReportViewerViewModel();
            page.SelectUnit(unit.id);
            Assert.True(page.HasSummary);
            Assert.Contains(page.Summary, l => l.Text.Contains("not been tested yet", StringComparison.Ordinal) && l.HasAction);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_request_opens_in_the_side_sheet_and_a_second_one_is_warned()
    {
        using var db = TestDatabase.Create();
        try
        {
            ClientWithOneSite(db);
            var page = new ClientReportViewerViewModel();

            page.RequestVisitCommand.Execute(null);
            Assert.True(page.RequestSheet.IsOpen);
            var first = page.RequestSheet.Editor!;
            Assert.Null(first.WaitingNotice);
            Assert.Equal("Request a visit", first.SheetTitle);
            first.Note = "Before the inspection";
            first.SendCommand.Execute(null);
            Assert.False(page.RequestSheet.IsOpen);
            Assert.Equal(1, page.RequestCount);

            page.RequestVisitCommand.Execute(null);
            Assert.NotNull(page.RequestSheet.Editor!.WaitingNotice);           // CRV-08: the same request is waiting
            page.RequestSheet.Editor.CancelCommand.Execute(null);
            Assert.False(page.RequestSheet.IsOpen);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
