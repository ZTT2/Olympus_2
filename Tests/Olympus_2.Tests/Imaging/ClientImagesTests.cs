using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Imaging;

/// <summary>Client accounts and image series: site filtering, read-only Images tab and viewer, refused writes (plan B, Task B11).</summary>
public class ClientImagesTests
{
    public ClientImagesTests() => TestEnvironment.UseInvariantNumbers();

    /// <summary>A client account assigned to <paramref name="siteIds"/>; created while nobody is signed in.</summary>
    private static User AddClient(params int[] siteIds)
    {
        GlobalConfig.currentUser = null;
        var id = UserManager.AddUser(new User { Username = "client", FirstName = "Clara", AccessLevel = AccessLevels.Client }, "client-pass");
        var client = UserManager.GetUser(id)!;
        ClientAccess.SetSites(client.UserId, siteIds);
        return client;
    }

    [AvaloniaFact]
    public async Task Clients_see_only_their_sites_series()
    {
        using var db = TestDatabase.Create();
        var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (south, southUnit) = db.AddSiteAndUnit("South Hospital", "SN-S");
        var own = await UnitImagesTests.SaveCt(northUnit.id!.Value);
        var other = await UnitImagesTests.SaveCt(southUnit.id!.Value);
        GlobalConfig.currentUser = AddClient(north.SiteID!.Value);

        Assert.Equal(new[] { own.Id }, ImageSeriesManager.ForUnit(northUnit.id!.Value).Select(s => s.Id));
        Assert.Empty(ImageSeriesManager.ForUnit(southUnit.id!.Value));
        Assert.Null(ImageSeriesManager.Get(other.Id));
        Assert.Empty(ImageSeriesManager.Files(other.Id));

        var page = new ClientReportViewerViewModel();
        Assert.True(page.Images.IsReadOnly);
        page.Images.Load(northUnit, north);
        Assert.Equal(new[] { own.Id }, page.Images.Rows.Select(r => r.Series.Id));
        page.Images.Load(southUnit, south);
        Assert.Empty(page.Images.Rows);

        page.Images.Load(northUnit, north);
        var window = TestWindows.Show(new UnitImagesPanel { DataContext = page.Images }, 1200, 700);
        window.Close();
    }

    [Fact]
    public async Task Clients_do_not_see_test_series_of_draft_sessions()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var draft = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 6), status: TestSession.Draft);
        var complete = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        await UnitImagesTests.SaveCt(u, sessionId: draft.Id);
        var inComplete = await UnitImagesTests.SaveCt(u, "Daily water", sessionId: complete.Id);
        var loose = await UnitImagesTests.SaveCt(u, "ACR – Head");
        var artifact = await UnitImagesTests.SaveCt(u, "Ring check", kind: SeriesKinds.Artifact, description: "Ring artifact");
        GlobalConfig.currentUser = AddClient(site.SiteID!.Value);

        var visible = ImageSeriesManager.ForUnit(u).Select(s => s.Id).OrderBy(i => i);

        Assert.Equal(new[] { inComplete.Id, loose.Id, artifact.Id }.OrderBy(i => i), visible);
    }

    [AvaloniaFact]
    public async Task Client_writes_are_refused()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        GlobalConfig.currentUser = AddClient(site.SiteID!.Value);
        var (fresh, files) = ImageSeriesManagerTests.NewSeries(unit.id!.Value);

        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.Register(fresh, files, Array.Empty<string>()));
        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.UpdateDetails(s.Id, "Daily water", null, null));
        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.LinkSession(s.Id, session.Id, Array.Empty<string>(), null));
        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.LinkIssue(s.Id, null));
        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.LinkQcRecord(s.Id, null));
        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.SetBaseline(s.Id, DateTime.UtcNow));
        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.Delete(s.Id));
        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.SaveAnnotations(s.Id, 0, Array.Empty<SavedAnnotation>()));
        Assert.Throws<UnauthorizedAccessException>(() => ImageSeriesManager.SetKeyImage(s.Id, 0,
            SavedAnnotationMapper.KeyImage(s.Id, 0, new WindowLevel(40, 400), true)));

        // The read-only tab offers no way to try: deleting through it is refused with a message and changes nothing.
        var messages = new List<(string, string, bool)>();
        var tab = new UnitImagesViewModel(new ShadUI.DialogManager(), readOnly: true, (t, m, ok) => messages.Add((t, m, ok)));
        tab.Load(unit, site);
        Assert.False(tab.CanEdit);
        Assert.False(tab.DeleteSeries(tab.Rows.Single()));
        Assert.NotNull(ImageSeriesManager.Get(s.Id));
    }

    [Fact]
    public async Task Client_zip_of_other_site_is_refused()
    {
        using var db = TestDatabase.Create();
        var (north, northUnit) = db.AddSiteAndUnit("North Clinic", "SN-N");
        var (_, southUnit) = db.AddSiteAndUnit("South Hospital", "SN-S");
        var own = await UnitImagesTests.SaveCt(northUnit.id!.Value);
        var other = await UnitImagesTests.SaveCt(southUnit.id!.Value);
        GlobalConfig.currentUser = AddClient(north.SiteID!.Value);

        using var refused = new MemoryStream();
        var e = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            SeriesZipExporter.ExportAsync(other, refused, null, TestContext.Current.CancellationToken));
        Assert.Equal(SeriesZipExporter.NotAvailableMessage, e.Message);
        Assert.Equal(0, refused.Length);

        using var allowed = new MemoryStream();
        await SeriesZipExporter.ExportAsync(own, allowed, null, TestContext.Current.CancellationToken);
        Assert.True(allowed.Length > 0);
    }

    [AvaloniaFact]
    public async Task Client_viewer_is_read_only()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value);
        GlobalConfig.currentUser = AddClient(site.SiteID!.Value);

        var options = DicomViewerWindow.OptionsForCurrentUser();
        Assert.Equal(new ViewerHostOptions(ReadOnly: true, SaveAnnotations: false), options);

        using var vm = new DicomViewerViewModel(options);
        await vm.OpenSavedAsync(s);
        await vm.ActivePane.LoadTask;
        Assert.Equal(3, vm.ActivePane.SliceCount);
        Assert.False(vm.MarkAsKeyImageCommand.CanExecute(null));
        Assert.False(vm.SaveToUnitCommand.CanExecute(null));
        vm.ActivePane.BeginShape(ViewerTool.Distance, new PixelPoint(2, 2));
        vm.ActivePane.EndShape(new PixelPoint(20, 2));
        await vm.AnnotationSaveTask;
        Assert.Null(vm.StatusText);                       // nothing tried to save, so nothing was refused

        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        Assert.Equal(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true), DicomViewerWindow.OptionsForCurrentUser());
    }
}
