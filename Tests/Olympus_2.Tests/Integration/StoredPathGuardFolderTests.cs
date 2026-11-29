using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Stored paths are untrusted, WP-67 second review: a path that climbs into a macOS automount folder counts as a network path,
/// a stored path read or deleted for one asset folder is resolved only inside that folder (a file elsewhere is never probed,
/// and a legacy absolute path finds its local copy), a network link is checked off the UI thread when opened, and a library
/// file still used through a network link's local fallback is kept.
/// </summary>
public sealed class StoredPathGuardFolderTests : IDisposable
{
    private static readonly string Share = OperatingSystem.IsWindows() ? @"\\fileserver\share\guide.pdf" : "//fileserver/share/guide.pdf";

    /// <summary>This test's own folder outside Assets (under the temp folder); removed when the test ends.</summary>
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "wp67f_" + Guid.NewGuid().ToString("N"));

    private readonly List<string> _cleanup = new();

    /// <summary>Every rooted stored path probed while the test runs.</summary>
    private readonly List<string> _probed = new();

    public StoredPathGuardFolderTests()
    {
        Directory.CreateDirectory(_outside);
        GlobalConfig.RootedFileExistsForTests.Value = p => { lock (_probed) _probed.Add(p); return File.Exists(p); };
    }

    public void Dispose()
    {
        GlobalConfig.RootedFileExistsForTests.Value = null;
        LauncherService.ExistsForTests.Value = null;
        foreach (var path in _cleanup)
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else if (File.Exists(path)) File.Delete(path);
        }
        if (Directory.Exists(_outside)) Directory.Delete(_outside, recursive: true);
    }

    private string OutsideFile(string name)
    {
        var file = Path.Combine(_outside, Guid.NewGuid().ToString("N"), name);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, [9, 9, 9]);
        return file;
    }

    private string AssetFile(string folder, string? name = null)
    {
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name ?? $"wp67f_{Guid.NewGuid():N}.png");
        File.WriteAllBytes(file, [1, 2, 3]);
        _cleanup.Add(file);
        return file;
    }

    // ------------------------------------------------------------------ 1: ".." into a macOS automount folder

    [Theory]
    [InlineData("/Users/../net/h/x.png", true, false)]
    [InlineData("/a/./../Network/x.png", true, false)]
    [InlineData("/Users/jo/../../net", true, false)]
    [InlineData("/Users//jo/../../Network/Servers/h/x.png", true, false)]
    [InlineData("/net/../Users/x.png", true, false)]                   // the raw form is still refused
    [InlineData("/Users/jo/../net/x.png", false, false)]               // /Users/net is a local folder
    [InlineData(@"C:\x\..\\\\server\share\x.png", false, false)]       // Windows collapses the separators: C:\server\share\x.png
    public void A_path_that_climbs_into_a_macOS_automount_folder_counts_as_a_network_path(string path, bool onMac, bool elsewhere)
    {
        Assert.Equal(onMac, GlobalConfig.IsNetworkOrDevicePath(path, macOS: true));
        Assert.Equal(elsewhere, GlobalConfig.IsNetworkOrDevicePath(path, macOS: false));
    }

    // ------------------------------------------------------------------ 2: verification photos open only from their folder

    [Fact]
    public void A_verification_photo_is_resolved_only_in_the_verification_photo_folder()
    {
        var verificationId = 900_000 + Random.Shared.Next(99_999);
        _cleanup.Add(VerificationPhotoStore.FolderFor(verificationId));
        var outside = OutsideFile("photo.png");
        var sitePhoto = AssetFile(GlobalConfig.assetPath_Sites);
        var own = AssetFile(VerificationPhotoStore.FolderFor(verificationId));

        Assert.Null(VerificationPhotoStore.Resolve(new ShieldingVerificationPhoto { FilePath = outside }));
        Assert.Null(VerificationPhotoStore.Resolve(new ShieldingVerificationPhoto { FilePath = GlobalConfig.ToStoredAssetPath(sitePhoto) }));
        Assert.Equal(Path.GetFullPath(own), Path.GetFullPath(VerificationPhotoStore.Resolve(new ShieldingVerificationPhoto { FilePath = GlobalConfig.ToStoredAssetPath(own) })!));
        Assert.DoesNotContain(outside, _probed);
    }

    // ------------------------------------------------------------------ 3: callers resolve only in their own folder

    private static int AddDesign(int unitId, string status, string? path)
    {
        var plan = new FloorplanModel { UnderlayPath = path };
        plan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Image, ImagePath = path });
        return ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unitId, Name = "Rad Room", Revision = 1, Status = status, DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanImagePath = path, FloorplanData = plan.ToJson(),
        });
    }

    private static void SetLogoPath(TestDatabase db, string stored)
    {
        PracticeBrandManager.Save("Guard Physics", Array.Empty<string?>());
        using var c = db.Open();
        Db.Execute(c, "UPDATE PracticeBrand SET LogoPath = $p WHERE Id = 1", ("$p", stored));
    }

    [Theory]
    [InlineData("replaced photo")]
    [InlineData("practice logo")]
    [InlineData("unit report")]
    [InlineData("design delete")]
    [InlineData("new revision")]
    [InlineData("floorplan snapshot")]
    [InlineData("snapshot clean-up")]
    [InlineData("staged photos")]
    public void A_stored_path_outside_the_owners_folder_is_never_probed(string caller)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var outside = OutsideFile("file.png");
        var verificationId = 900_000 + Random.Shared.Next(99_999);
        _cleanup.Add(VerificationPhotoStore.FolderFor(verificationId));
        var plan = new FloorplanModel { UnderlayPath = outside }.ToJson();

        switch (caller)
        {
            case "replaced photo":
                ImageService.DeleteStored(outside, GlobalConfig.assetPath_Sites);
                break;
            case "practice logo":
                SetLogoPath(db, outside);
                PracticeBrandManager.RemoveLogo();
                break;
            case "unit report":
                var source = OutsideFile("survey.pdf");
                var reportId = UnitReportManager.AddReport(new UnitReport { UnitID = unit.id, Title = "Annual survey" }, source);
                var copy = UnitReportManager.GetReports(unit.id!.Value).Single(r => r.Id == reportId).ResolvedFile;
                if (copy is not null) _cleanup.Add(copy);
                using (var c = db.Open())
                    Db.Execute(c, "UPDATE UnitReports SET FilePath = $p WHERE ID = $id", ("$p", outside), ("$id", reportId));
                EquipmentManager.DeleteUnit(unit.id);
                break;
            case "design delete":
                ShieldingManager.DeleteDesign(AddDesign(unit.id!.Value, "Draft", outside));
                break;
            case "new revision":
                ShieldingManager.NewRevision(AddDesign(unit.id!.Value, "Approved", outside));
                break;
            case "floorplan snapshot":
                VerificationFloorplanFiles.Copy(verificationId, new VerificationFloorplanSnapshot(plan, outside));
                break;
            case "snapshot clean-up":
                Directory.CreateDirectory(VerificationPhotoStore.FolderFor(verificationId));
                VerificationFloorplanFiles.RemoveOthers(verificationId, new VerificationFloorplanSnapshot(plan, outside));
                break;
            case "staged photos":
                using (var c = db.Open())
                    Db.Execute(c, "INSERT INTO ShieldingVerificationPhotos (VerificationID, OwnerKind, FilePath) VALUES (1, 'Point', $p)", ("$p", outside));
                Assert.Empty(ShieldingVerificationManager.StagedPhotoFiles());
                break;
        }

        Assert.DoesNotContain(outside, _probed);
        Assert.True(File.Exists(outside));
    }

    [AvaloniaFact]
    public void Discarding_unsaved_photos_never_probes_a_file_outside_the_photo_folder()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var designId = AddDesign(unit.id!.Value, "Draft", null);
        var outside = OutsideFile("photo.png");
        try
        {
            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, ShieldingManager.GetDesign(designId)!, null);
            var context = (VerificationSectionContext)typeof(ShieldingVerificationEditorViewModel)
                .GetField("_context", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(editor)!;
            context.Imported.Add(outside);

            editor.DiscardUnsavedPhotos();

            Assert.DoesNotContain(outside, _probed);
            Assert.True(File.Exists(outside));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_legacy_absolute_path_deletes_the_local_copy_in_the_owners_folder()
    {
        using var db = TestDatabase.Create();
        var name = $"wp67f_{Guid.NewGuid():N}.png";
        var old = Path.Combine(_outside, "Olympus", "Assets", "Sites", name);   // a data folder that has since moved: the old file is still there
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllBytes(old, [9]);
        var local = AssetFile(GlobalConfig.assetPath_Sites, name);
        var logoName = $"wp67f_{Guid.NewGuid():N}.png";
        var oldLogo = Path.Combine(_outside, "Olympus", "Assets", PracticeBrandManager.AssetSubfolder, logoName);
        Directory.CreateDirectory(Path.GetDirectoryName(oldLogo)!);
        File.WriteAllBytes(oldLogo, [9]);
        var localLogo = AssetFile(PracticeBrandManager.LogoFolder, logoName);

        ImageService.DeleteStored(old, GlobalConfig.assetPath_Sites);
        SetLogoPath(db, oldLogo);
        PracticeBrandManager.RemoveLogo();

        Assert.False(File.Exists(local));
        Assert.True(File.Exists(old));
        Assert.False(File.Exists(localLogo));
        Assert.True(File.Exists(oldLogo));
    }

    // ------------------------------------------------------------------ 4: opening a network link

    [AvaloniaFact]
    public async Task Opening_a_network_link_checks_it_only_off_the_ui_thread()
    {
        var probes = new List<(string Path, bool OnUiThread)>();
        LauncherService.ExistsForTests.Value = p => { lock (probes) probes.Add((p, Dispatcher.UIThread.CheckAccess())); return false; };

        Assert.Equal(OpenFileResult.Failed, await LauncherService.OpenFileAsync(null, Share, (_, _) => Task.FromResult(true)));
        Assert.False(await LauncherService.ShowInFolderAsync(null, Share));
        Assert.False(await LauncherService.OpenFolderAsync(null, Share));

        Assert.NotEmpty(probes);
        Assert.All(probes, x => Assert.False(x.OnUiThread, $"{x.Path} was checked on the UI thread"));
    }

    // ------------------------------------------------------------------ 5: a library file used through a network link's local fallback

    [Fact]
    public void A_library_file_a_network_link_falls_back_to_is_kept_when_the_copied_resource_is_deleted()
    {
        using var db = TestDatabase.Create();
        var library = AssetFile(GlobalConfig.assetPath_Resources, $"wp67f_{Guid.NewGuid():N}.pdf");
        var copied = new ResourceItem { Modality = ModalityGroup.XRay, SubType = "NCRP Report", Title = "Copied", FilePath = GlobalConfig.ToStoredAssetPath(library) };
        ReferenceDataManager.AddResource(copied);
        var share = (OperatingSystem.IsWindows() ? @"\\fileserver\share\" : "//fileserver/share/") + Path.GetFileName(library);   // gone: finds the library file by name
        ReferenceDataManager.AddResource(new ResourceItem { Modality = ModalityGroup.XRay, SubType = "NCRP Report", Title = "Linked", FilePath = share });

        ReferenceDataManager.DeleteResource(copied);

        Assert.True(File.Exists(library));
        Assert.DoesNotContain(share, _probed);
    }
}
