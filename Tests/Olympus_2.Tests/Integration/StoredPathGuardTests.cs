using System.IO.Compression;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.PhantomAnalysis;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Stored paths are untrusted (a database restored from another computer, later sync), WP-67: a phantom analysis is written
/// only into the series' own folder, a series ZIP takes only files inside that folder, a copy-in from a stored path takes only
/// files under Assets, and a stored network or device path is never probed (a linked resource still is) but still maps into
/// the local Assets folder.
/// </summary>
public sealed class StoredPathGuardTests : IDisposable
{
    /// <summary>This test's own folder outside Assets (under the temp folder); removed when the test ends.</summary>
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "wp67_" + Guid.NewGuid().ToString("N"));

    private readonly List<string> _cleanup = new();

    public StoredPathGuardTests() => Directory.CreateDirectory(_outside);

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

    private string OutsideFile(string name)
    {
        var file = Path.Combine(_outside, name);
        File.WriteAllBytes(file, [9, 9, 9]);
        return file;
    }

    /// <summary>A file in an asset subfolder (e.g. "Shielding"), removed when the test ends.</summary>
    private string AssetFile(string subfolder, string prefix = "guard")
    {
        var folder = Path.Combine(GlobalConfig.assetsRoot, subfolder);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{prefix}_{Guid.NewGuid():N}.png");
        File.WriteAllBytes(file, [1, 2, 3]);
        _cleanup.Add(file);
        return file;
    }

    private static string Portable(string fromFolder, string path) => Path.GetRelativePath(fromFolder, path).Replace('\\', '/');

    // ------------------------------------------------------------------ 1: phantom analysis beside a series

    private static StoredPhantomAnalysis Analysis() => new("acr-ct-464", "default", new Dictionary<string, int>(),
        new Dictionary<string, double> { ["Water CT number"] = 1.5 }, new Dictionary<string, double>(), new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc));

    [Theory]
    [InlineData("{outsideRelative}")]           // "../tmp/…": outside Assets on every OS
    [InlineData("Images/{unit}/{uid}/../../../{outsideFromAssets}")]
    [InlineData("Images/{unit}/{uid}x")]        // another series' folder
    [InlineData("Images/{unit}")]               // the unit's folder (a unit id of this test's own: the folder is removed afterwards)
    public void A_phantom_analysis_is_not_written_into_a_hostile_series_folder(string hostile)
    {
        var uid = Guid.NewGuid().ToString("N");
        var unitId = 700_000 + Random.Shared.Next(99_999);
        var folder = hostile.Replace("{uid}", uid).Replace("{unit}", unitId.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("{outsideRelative}", Portable(GlobalConfig.assetsRoot, _outside))
            .Replace("{outsideFromAssets}", Portable(GlobalConfig.assetsRoot, _outside));
        var series = new ImageSeries { Id = 41, UnitId = unitId, Uid = uid, Folder = folder };
        var target = ImageSeriesManager.FullFolder(series);
        Directory.CreateDirectory(target);   // so the old code would write there
        var full = Path.GetFullPath(target);
        if (full != Path.GetFullPath(_outside)) _cleanup.Add(full);

        Assert.False(PhantomAnalysisStore.CanKeepWith(series));
        Assert.False(PhantomAnalysisStore.Save(series, Analysis()));

        Assert.False(File.Exists(Path.Combine(target, PhantomAnalysisStore.FileName)), $"'{folder}' wrote into {target}");
        Assert.Null(PhantomAnalysisStore.Load(series));
    }

    [Fact]
    public void A_phantom_analysis_is_kept_in_the_series_own_folder_and_read_back()
    {
        var series = new ImageSeries { Id = 42, UnitId = 7, Uid = Guid.NewGuid().ToString("N") };
        series = series with { Folder = $"Images/7/{series.Uid}" };
        var folder = Path.Combine(GlobalConfig.assetPath_Images, "7", series.Uid);
        Directory.CreateDirectory(folder);
        _cleanup.Add(folder);

        Assert.True(PhantomAnalysisStore.CanKeepWith(series));
        Assert.True(PhantomAnalysisStore.Save(series, Analysis()));

        Assert.True(File.Exists(Path.Combine(folder, PhantomAnalysisStore.FileName)));
        Assert.Equal(1.5, PhantomAnalysisStore.Load(series)!.Measured["Water CT number"]);
    }

    // ------------------------------------------------------------------ 2: series ZIP

    [AvaloniaTheory]
    [InlineData("outside")]
    [InlineData("other series")]
    public async Task A_zip_leaves_out_a_file_row_that_points_outside_the_series_folder(string where)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, slices: 3);
        var other = await UnitImagesTests.SaveCt(unit.id!.Value, "Other", slices: 1);
        var secret = where == "outside" ? OutsideFile("secret.dcm") : ImageSeriesManager.FullPath(ImageSeriesManager.Files(other.Id)[0]);
        var first = ImageSeriesManager.Files(s.Id)[0];
        using (var c = db.Open())
            Db.Execute(c, "UPDATE ImageSeriesFiles SET RelativePath = $p WHERE ID = $id", ("$p", Portable(GlobalConfig.assetsRoot, secret)), ("$id", first.Id));
        using var stream = new MemoryStream();

        await SeriesZipExporter.ExportAsync(s, stream, null, TestContext.Current.CancellationToken);

        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.Equal(new[] { $"{UnitImagesTests.Acr}/0002.dcm", $"{UnitImagesTests.Acr}/0003.dcm", "README.txt" }, zip.Entries.Select(e => e.FullName));
        using var readme = new StreamReader(zip.GetEntry("README.txt")!.Open());
        var text = readme.ReadToEnd();
        Assert.Contains("Left out because their stored path is outside this series' folder: 1 file(s).", text);
        Assert.True(text.Contains("Images: 2", StringComparison.Ordinal), text);
        Assert.True(File.Exists(secret));
    }

    [AvaloniaFact]
    public async Task A_zip_of_a_series_in_its_own_folder_says_nothing_was_left_out()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, slices: 2);
        using var stream = new MemoryStream();

        await SeriesZipExporter.ExportAsync(s, stream, null, TestContext.Current.CancellationToken);

        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Assert.Equal(3, zip.Entries.Count);
        using var readme = new StreamReader(zip.GetEntry("README.txt")!.Open());
        Assert.DoesNotContain("Left out", readme.ReadToEnd());
    }

    // ------------------------------------------------------------------ 3: copy-in from a stored path

    private static int AddApprovedDesign(int unitId, string? image, string? underlay, string? itemImage)
    {
        var plan = new FloorplanModel { UnderlayPath = underlay };
        if (itemImage is not null) plan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Image, ImagePath = itemImage });
        return ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unitId, Name = "Rad Room", Revision = 1, Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanImagePath = image, FloorplanData = plan.ToJson(),
        });
    }

    [Fact]
    public void A_new_revision_does_not_copy_a_stored_file_from_outside_assets()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var image = OutsideFile("floorplan.png");
        var underlay = OutsideFile("underlay.png");
        var item = AssetFile("Shielding", "item");
        var id = AddApprovedDesign(unit.id!.Value, image, underlay, GlobalConfig.ToStoredAssetPath(item));

        var revision = ShieldingManager.GetDesign(ShieldingManager.NewRevision(id))!;

        Assert.Null(revision.FloorplanImagePath);
        var plan = FloorplanModel.FromJson(revision.FloorplanData);
        Assert.Null(plan.UnderlayPath);
        var copiedItem = GlobalConfig.ResolveAssetPath(Assert.Single(plan.Items).ImagePath);   // the file under Assets is still copied
        Assert.NotNull(copiedItem);
        _cleanup.Add(copiedItem);
        Assert.NotEqual(Path.GetFullPath(item), Path.GetFullPath(copiedItem));
        Assert.True(GlobalConfig.IsDirectlyIn(copiedItem, GlobalConfig.assetPath_Shielding));
        Assert.Equal(image, ShieldingManager.GetDesign(id)!.FloorplanImagePath);   // the stored row is not changed
    }

    [Fact]
    public void A_verification_snapshot_does_not_copy_a_stored_file_from_outside_assets()
    {
        var verificationId = 900_000 + Random.Shared.Next(99_999);
        _cleanup.Add(VerificationPhotoStore.FolderFor(verificationId));
        var plan = new FloorplanModel { UnderlayPath = OutsideFile("underlay.png") };
        plan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Image, ImagePath = GlobalConfig.ToStoredAssetPath(AssetFile("Shielding", "item")) });
        var source = new VerificationFloorplanSnapshot(plan.ToJson(), OutsideFile("floorplan.png"));

        var snapshot = VerificationFloorplanFiles.Copy(verificationId, source);

        Assert.Null(snapshot.FloorplanImagePath);
        var copied = FloorplanModel.FromJson(snapshot.FloorplanData);
        Assert.Null(copied.UnderlayPath);
        var item = GlobalConfig.ResolveAssetPath(Assert.Single(copied.Items).ImagePath);   // the file under Assets is still copied
        Assert.True(GlobalConfig.IsUnder(item, VerificationPhotoStore.FolderFor(verificationId)));
        Assert.Single(Directory.GetFiles(VerificationPhotoStore.FolderFor(verificationId), "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void A_verification_photo_stored_outside_assets_is_not_copied_into_the_verification_folder()
    {
        var verificationId = 900_000 + Random.Shared.Next(99_999);
        var folder = VerificationPhotoStore.FolderFor(verificationId);
        _cleanup.Add(folder);
        var outside = OutsideFile("photo.png");
        var inAssets = AssetFile("Sites", "photo");
        var v = new ShieldingVerification { Id = verificationId };
        v.Photos.Add(new ShieldingVerificationPhoto { FilePath = outside });
        v.Photos.Add(new ShieldingVerificationPhoto { FilePath = GlobalConfig.ToStoredAssetPath(inAssets) });

        var moved = VerificationPhotoStore.MoveIntoPlace(v, out var failed);

        Assert.Equal(0, failed);
        Assert.Same(v.Photos[1], Assert.Single(moved));          // the photo under Assets is still copied in
        Assert.Equal(outside, v.Photos[0].FilePath);             // the other keeps its stored path
        Assert.Single(Directory.GetFiles(folder));
        Assert.True(File.Exists(outside));
    }

    // ------------------------------------------------------------------ 4: network and device paths

    [Theory]
    [InlineData(@"\\fileserver\share\{0}")]
    [InlineData("//fileserver/share/{0}")]
    [InlineData(@"\/fileserver/share/{0}")]
    [InlineData(@"\\?\C:\Shared\{0}")]
    [InlineData(@"\\.\C:\Shared\{0}")]
    [InlineData(@"\\?\UNC\fileserver\share\{0}")]
    [InlineData(@"\??\UNC\fileserver\share\{0}")]   // the NT object-manager prefix: passed on unnormalised, so it reaches the share
    [InlineData("/??/UNC/fileserver/share/{0}")]
    [InlineData(@"\??\C:\Shared\{0}")]
    public void A_stored_network_or_device_path_is_never_probed_but_finds_the_local_file_by_name(string template)
    {
        var asset = AssetFile("Sites", "unc");   // the bare-name fallback finds this one, locally
        var probed = new List<string>();
        GlobalConfig.RootedFileExistsForTests.Value = p => { probed.Add(p); return true; };

        Assert.Equal(asset, GlobalConfig.ResolveAssetPath(string.Format(template, Path.GetFileName(asset))));
        Assert.Null(GlobalConfig.ResolveAssetPath(string.Format(template, $"missing_{Guid.NewGuid():N}.png")));
        Assert.Empty(probed);
    }

    [Theory]
    [InlineData(@"\\fileserver\profiles\jo\AppData\Olympus_2\Assets\{0}")]
    [InlineData("//fileserver/profiles/jo/AppData/Olympus_2/Assets/{0}")]
    [InlineData(@"\\?\UNC\fileserver\profiles\jo\Assets\{0}")]
    public void A_roaming_profile_network_path_maps_into_local_assets_without_being_probed(string template)
    {
        var asset = AssetFile(Path.Combine("Sites", "wp67_" + Guid.NewGuid().ToString("N")), "roam");   // a subfolder: only the /Assets/ marker finds it
        _cleanup.Add(Path.GetDirectoryName(asset)!);
        var relative = Portable(GlobalConfig.assetsRoot, asset);
        var probed = new List<string>();
        GlobalConfig.RootedFileExistsForTests.Value = p => { probed.Add(p); return true; };

        Assert.Equal(Path.GetFullPath(asset), Path.GetFullPath(GlobalConfig.ResolveAssetPath(string.Format(template, relative.Replace('/', '\\')))!));
        Assert.Equal(Path.GetFullPath(asset), Path.GetFullPath(GlobalConfig.ResolveAssetPath(string.Format(template, relative))!));
        Assert.Empty(probed);
    }

    [Fact]
    public void A_linked_resource_on_a_network_share_still_resolves()
    {
        var share = OperatingSystem.IsWindows() ? @"\\fileserver\share\guide.pdf" : "//fileserver/share/guide.pdf";
        var probed = new List<string>();
        GlobalConfig.RootedFileExistsForTests.Value = p => { probed.Add(p); return p == share; };

        var resource = new ResourceItem { FilePath = share };

        Assert.Equal(share, resource.ResolvedFile);
        Assert.Equal(share, Assert.Single(probed));
        Assert.Null(GlobalConfig.ResolveAssetPath(share));   // the same path stored anywhere else is not probed
        Assert.Single(probed);
    }

    [Fact]
    public void Local_absolute_and_portable_stored_paths_still_resolve()
    {
        var outside = OutsideFile("local.png");
        var asset = AssetFile("Sites");

        Assert.Equal(outside, GlobalConfig.ResolveAssetPath(outside));
        Assert.Equal(asset, GlobalConfig.ResolveAssetPath(GlobalConfig.ToStoredAssetPath(asset)));
        Assert.False(GlobalConfig.IsNetworkOrDevicePath(outside));
        Assert.False(GlobalConfig.IsNetworkOrDevicePath("Sites/x.png"));
    }

    [Theory]
    [InlineData(@"\??\UNC\fileserver\share\x.png", true, true)]
    [InlineData("/??/UNC/fileserver/share/x.png", true, true)]
    [InlineData(@"\.\C:\Shared\x.png", true, true)]
    [InlineData("/net/fileserver/share/x.png", true, false)]          // macOS autofs: reading it makes automountd contact the host
    [InlineData("/Network/Servers/fileserver/x.png", true, false)]
    [InlineData("/NET/fileserver/x.png", true, false)]                // the default macOS volume ignores case
    [InlineData("/netlocal/x.png", false, false)]
    [InlineData("/Users/jo/Network/x.png", false, false)]
    [InlineData("/Users/jo/x.png", false, false)]
    public void Device_prefixes_and_macOS_automount_folders_count_as_network_paths(string path, bool onMac, bool elsewhere)
    {
        Assert.Equal(onMac, GlobalConfig.IsNetworkOrDevicePath(path, macOS: true));
        Assert.Equal(elsewhere, GlobalConfig.IsNetworkOrDevicePath(path, macOS: false));
    }

    /// <summary>A file in the current directory, which a drive-relative "C:name" (the current directory's drive) reaches on Windows.</summary>
    [Theory]
    [InlineData("Sites/{drive}/{name}")]
    [InlineData("Sites/{drive}{name}")]
    [InlineData("{drive}{name}")]
    public void A_stored_path_with_a_drive_in_a_segment_is_not_followed_off_the_assets_folder(string template)
    {
        var name = $"wp67_drive_{Guid.NewGuid():N}.png";
        var beside = Path.Combine(Environment.CurrentDirectory, name);
        File.WriteAllBytes(beside, [1, 2, 3]);
        _cleanup.Add(beside);
        var drive = OperatingSystem.IsWindows() ? Path.GetPathRoot(Environment.CurrentDirectory)![..2] : "Z:";

        Assert.Null(GlobalConfig.ResolveAssetPath(template.Replace("{drive}", drive).Replace("{name}", name)));
        Assert.Equal(beside, GlobalConfig.ResolveAssetPath(beside));   // the full path still resolves
    }
    // ------------------------------------------------------------------ 5: reads of a series folder

    /// <summary>A saved CT series of <paramref name="unitId"/> whose stored folder is set to <paramref name="where"/>: another series' folder, or a folder of CT images outside Assets.</summary>
    private async Task<ImageSeries> SeriesWithHostileFolder(TestDatabase db, int unitId, string where, int? sessionId = null)
    {
        var s = await UnitImagesTests.SaveCt(unitId, sessionId: sessionId);
        string folder;
        if (where == "other series") folder = (await UnitImagesTests.SaveCt(unitId, "Other")).Folder;
        else
        {
            var images = Path.Combine(_outside, "ct");
            SyntheticDicom.WriteCtSeries(images, 3, size: 32);
            folder = Portable(GlobalConfig.assetsRoot, images);
        }
        using (var c = db.Open())
            Db.Execute(c, "UPDATE ImageSeries SET Folder = $f WHERE ID = $id", ("$f", folder), ("$id", s.Id));
        return ImageSeriesManager.Get(s.Id)!;
    }

    [AvaloniaTheory]
    [InlineData("outside")]
    [InlineData("other series")]
    public async Task The_viewer_does_not_show_images_from_a_hostile_series_folder(string where)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var s = await SeriesWithHostileFolder(db, unit.id!.Value, where);
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));

        await vm.OpenSavedAsync(s);
        await vm.ActivePane.LoadTask;

        Assert.Null(vm.ActivePane.Series);
        Assert.Equal(DicomViewerViewModel.NotASeriesFolderMessage, vm.StatusText);
        Assert.True(s.FilesMissing);   // the Images tab's missing-files flag: a folder that isn't the series' own is not probed
    }

    [AvaloniaTheory]
    [InlineData("outside")]
    [InlineData("other series")]
    public async Task A_report_prints_a_key_image_of_a_hostile_series_folder_as_missing(string where)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var s = await SeriesWithHostileFolder(db, unit.id!.Value, where, session.Id);
        ImageSeriesManager.SetKeyImage(s.Id, 1, SavedAnnotationMapper.KeyImage(s.Id, 1, new WindowLevel(40, 400), true));

        var image = Assert.Single(await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken));

        Assert.Empty(image.Png);
        Assert.StartsWith("Image file missing", image.Caption);
    }

    [AvaloniaFact]
    public async Task The_phantom_analysis_does_not_scan_a_hostile_baseline_folder()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var acr = PhantomAnalysisTabTests.AcrSeries();
        var scan = await DicomSeriesLoader.ScanAsync(new[] { acr.Path }, null, TestContext.Current.CancellationToken);
        var result = await SeriesSaver.SaveAsync(new SaveSeriesRequest(Assert.Single(scan.Series), unit.id!.Value, SeriesKinds.Test, "ACR Head", false, null,
            Array.Empty<string>(), null, null, null, null, null, null), null, TestContext.Current.CancellationToken);
        var saved = ImageSeriesManager.Get(result.SeriesId)!;
        var baseline = saved with { Id = saved.Id + 1000, Folder = Portable(GlobalConfig.assetsRoot, acr.Path) };   // the ACR images outside Assets
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        vm.PhantomAnalysis.BaselineSeries = _ => baseline;
        vm.PhantomAnalysis.CanStore = () => false;

        await vm.OpenSavedAsync(saved);
        await vm.ActivePane.LoadTask;
        vm.SelectedSideTab = SidePanelTab.PhantomAnalysis;
        await vm.PhantomAnalysis.WorkTask;

        Assert.True(vm.PhantomAnalysis.HasResults, vm.PhantomAnalysis.ErrorText ?? vm.PhantomAnalysis.EmptyText);
        Assert.Equal(PhantomAnalysisViewModel.BaselineNotASeriesFolderText, vm.PhantomAnalysis.BaselineStatusText);
    }
}
