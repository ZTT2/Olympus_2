using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Reads of stored paths, WP-67 follow-ups: a linked resource on a network share is probed only when the user opens it (and
/// then off the UI thread), a stored photo, logo or report is read only from its own folder under Assets, and the viewer keeps
/// the title of what it shows when a saved series cannot be opened.
/// </summary>
public sealed class StoredPathGuardReadTests : IDisposable
{
    private static readonly string Share = OperatingSystem.IsWindows() ? @"\\fileserver\share\guide.pdf" : "//fileserver/share/guide.pdf";

    /// <summary>This test's own folder outside Assets (under the temp folder); removed when the test ends.</summary>
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "wp67r_" + Guid.NewGuid().ToString("N"));

    private readonly List<string> _cleanup = new();

    public StoredPathGuardReadTests() => Directory.CreateDirectory(_outside);

    public void Dispose()
    {
        GlobalConfig.RootedFileExistsForTests.Value = null;
        foreach (var path in _cleanup)
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else if (File.Exists(path)) File.Delete(path);
        }
        if (Directory.Exists(_outside)) Directory.Delete(_outside, recursive: true);
    }

    private static void WritePng(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bmp = new WriteableBitmap(new PixelSize(8, 4), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);
        using var file = File.Create(path);
        bmp.Save(file, new PngBitmapEncoderOptions());
    }

    private string Outside(string name)
    {
        var path = Path.Combine(_outside, name);
        WritePng(path);
        return path;
    }

    private string InAssets(string folder, string prefix = "read")
    {
        var path = Path.Combine(folder, $"{prefix}_{Guid.NewGuid():N}.png");
        WritePng(path);
        _cleanup.Add(path);
        return path;
    }

    // ------------------------------------------------------------------ linked resources on a share

    private static ResourceItem Linked(string path) => new() { Modality = ModalityGroup.XRay, SubType = "NCRP Report", Title = "On the share", FilePath = path };

    private static ModalityResourcesViewModel XRayResources(ResourceViewModel page)
    {
        var xray = page.Tabs.Single(t => t.Name == ModalityGroup.XRay);
        xray.SelectedView = ResourceViewModel.ResourcesView;
        return xray;
    }

    [AvaloniaFact]
    public void Selecting_a_resource_linked_on_a_network_share_does_not_reach_the_share()
    {
        using var db = TestDatabase.Create();
        ReferenceDataManager.AddResource(Linked(Share));
        var probed = new List<string>();
        GlobalConfig.RootedFileExistsForTests.Value = p => { probed.Add(p); return true; };
        var xray = XRayResources(new ResourceViewModel());

        xray.ResourceSource.RowSelection!.Select(0);

        Assert.True(xray.HasSelectedResource);
        Assert.Equal("Linked from a network location", xray.FileStatus);
        Assert.True(xray.CanOpenFile);
        Assert.True(xray.CanView);
        Assert.Empty(probed);
    }

    [AvaloniaFact]
    public async Task Show_in_folder_reaches_a_network_link_only_then_and_off_the_ui_thread()
    {
        using var db = TestDatabase.Create();
        ReferenceDataManager.AddResource(Linked(Share));
        var probes = new List<(string Path, bool OnUiThread)>();
        GlobalConfig.RootedFileExistsForTests.Value = p => { lock (probes) probes.Add((p, Dispatcher.UIThread.CheckAccess())); return false; };
        var page = new ResourceViewModel();
        var xray = XRayResources(page);
        var (window, _) = Olympus_2.Tests.ViewModels.DialogProbe.Show(page.Dialog, page.Toast);
        xray.ResourceSource.RowSelection!.Select(0);
        Assert.Empty(probes);

        await xray.OpenFolderCommand.ExecuteAsync(null);

        Assert.Contains(probes, x => x.Path == Share);
        Assert.All(probes, x => Assert.False(x.OnUiThread, $"{x.Path} was probed on the UI thread"));
        window.Close();
    }

    [Fact]
    public void Deleting_a_resource_never_reaches_a_network_link()
    {
        using var db = TestDatabase.Create();
        Directory.CreateDirectory(GlobalConfig.assetPath_Resources);
        var library = Path.Combine(GlobalConfig.assetPath_Resources, $"wp67_{Guid.NewGuid():N}.pdf");
        File.WriteAllText(library, "%PDF-1.4");
        _cleanup.Add(library);
        var copied = new ResourceItem { Modality = ModalityGroup.XRay, SubType = "NCRP Report", Title = "Copied", FilePath = GlobalConfig.ToStoredAssetPath(library) };
        ReferenceDataManager.AddResource(copied);
        var linked = Linked(Share);
        ReferenceDataManager.AddResource(linked);
        var probed = new List<string>();
        GlobalConfig.RootedFileExistsForTests.Value = p => { probed.Add(p); return true; };

        ReferenceDataManager.DeleteResource(copied);
        ReferenceDataManager.DeleteResource(linked);

        Assert.Empty(probed);
        Assert.False(File.Exists(library));   // the copy in the resources folder still goes with its resource
        Assert.Empty(ReferenceDataManager.GetResources());
    }

    // ------------------------------------------------------------------ stored photos, logo and reports: only from Assets

    [AvaloniaFact]
    public async Task A_stored_photo_outside_assets_loads_as_missing()
    {
        PhotoLoader.Clear();
        var outside = Outside("photo.png");
        var inside = InAssets(GlobalConfig.assetPath_Sites);

        Assert.Null(ImageService.TryLoad(outside));
        Assert.Null(await PhotoLoader.LoadAsync(outside, 64));
        Assert.Null(PhotoLoader.TryGetCached(outside, 64));
        using var loaded = ImageService.TryLoad(inside);
        Assert.NotNull(loaded);
        Assert.NotNull(await PhotoLoader.LoadAsync(GlobalConfig.ToStoredAssetPath(inside), 64));
    }

    [AvaloniaFact]
    public void A_legacy_absolute_path_outside_assets_still_finds_the_local_copy()
    {
        var name = $"legacy_{Guid.NewGuid():N}.png";
        var old = Path.Combine(_outside, "Olympus", "Assets", "Sites", name);   // a data folder that has since moved
        WritePng(old);
        var local = Path.Combine(GlobalConfig.assetPath_Sites, name);
        WritePng(local);
        _cleanup.Add(local);

        Assert.Equal(Path.GetFullPath(local), Path.GetFullPath(GlobalConfig.ResolveAssetFileIn(old, GlobalConfig.assetsRoot)!));
        using var loaded = ImageService.TryLoad(old);
        Assert.NotNull(loaded);
    }

    [AvaloniaFact]
    public void The_practice_logo_is_read_only_from_the_logo_folder()
    {
        var inLogoFolder = InAssets(PracticeBrandManager.LogoFolder, "logo");

        Assert.Null(PracticeBrandManager.LoadLogo(new PracticeBrand("Practice", [], Outside("logo.png"))));
        Assert.Null(PracticeBrandManager.LoadLogo(new PracticeBrand("Practice", [], GlobalConfig.ToStoredAssetPath(InAssets(GlobalConfig.assetPath_Sites)))));
        Assert.NotNull(PracticeBrandManager.LoadLogo(new PracticeBrand("Practice", [], GlobalConfig.ToStoredAssetPath(inLogoFolder))));
    }

    [AvaloniaFact]
    public void A_unit_report_file_is_resolved_only_in_the_reports_folder()
    {
        var report = InAssets(Path.Combine(GlobalConfig.assetPath_Reports, "wp67"), "report");
        _cleanup.Add(Path.GetDirectoryName(report)!);

        Assert.Null(new UnitReport { FilePath = Outside("report.png") }.ResolvedFile);
        Assert.True(new UnitReport { FilePath = Outside("report2.png") }.FileMissing);
        Assert.Null(new UnitReport { FilePath = GlobalConfig.ToStoredAssetPath(InAssets(GlobalConfig.assetPath_Sites)) }.ResolvedFile);
        Assert.Equal(Path.GetFullPath(report), Path.GetFullPath(new UnitReport { FilePath = GlobalConfig.ToStoredAssetPath(report) }.ResolvedFile!));
    }

    // ------------------------------------------------------------------ the viewer's title on a series it cannot open

    [AvaloniaTheory]
    [InlineData("not a series folder")]
    [InlineData("files missing")]
    public async Task The_viewer_keeps_the_title_of_the_series_it_still_shows(string problem)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var shown = await UnitImagesTests.SaveCt(unit.id!.Value, "Shown");
        var broken = await UnitImagesTests.SaveCt(unit.id!.Value);
        if (problem == "not a series folder")
        {
            using var c = db.Open();
            Db.Execute(c, "UPDATE ImageSeries SET Folder = $f WHERE ID = $id", ("$f", shown.Folder), ("$id", broken.Id));
        }
        else
        {
            foreach (var file in Directory.GetFiles(ImageSeriesManager.SeriesFolder(broken)!)) File.Delete(file);
        }
        broken = ImageSeriesManager.Get(broken.Id)!;
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        await vm.OpenSavedAsync(shown);
        await vm.ActivePane.LoadTask;
        var title = vm.HostTitle;
        var series = vm.ActivePane.Series;
        Assert.NotNull(series);

        await vm.OpenSavedAsync(broken);

        Assert.Same(series, vm.ActivePane.Series);
        Assert.Equal(title, vm.HostTitle);
        Assert.DoesNotContain(UnitImagesTests.Acr, vm.HostTitle);
        Assert.Equal(problem == "files missing" ? DicomViewerViewModel.MissingFilesMessage : DicomViewerViewModel.NotASeriesFolderMessage, vm.StatusText);
    }
}
