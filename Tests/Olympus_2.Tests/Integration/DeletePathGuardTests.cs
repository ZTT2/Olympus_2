using System.Reflection;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// Stored paths are untrusted (a database restored from another computer, later sync): a delete that acts on one only
/// touches its own asset folder (WP-66). A refused delete leaves the file, logs a warning and still removes the row.
/// </summary>
public sealed class DeletePathGuardTests : IDisposable
{
    /// <summary>This test's own folder outside Assets (under the temp folder); removed when the test ends.</summary>
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "wp66_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_outside)) Directory.Delete(_outside, recursive: true);
    }

    /// <summary>A file in this test's own folder outside the Assets folder.</summary>
    private string OutsideFile(string name = "outside.txt")
    {
        var folder = Path.Combine(_outside, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name);
        File.WriteAllText(file, "keep me");
        return file;
    }

    /// <summary>A file in an asset subfolder (<paramref name="subfolder"/>, e.g. "Sites").</summary>
    private static string AssetFile(string subfolder, string? name = null)
    {
        var folder = Path.Combine(GlobalConfig.assetsRoot, subfolder);
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, name ?? $"guard_{Guid.NewGuid():N}.png");
        File.WriteAllText(file, "asset");
        return file;
    }

    // ------------------------------------------------------------------ helper

    [Theory]
    [InlineData("Images/1/abc", "Images", true)]
    [InlineData("Images/1", "Images", true)]
    [InlineData("Images", "Images", false)]
    [InlineData("Images/", "Images", false)]
    [InlineData("ImagesX/1", "Images", false)]
    [InlineData("Images/../Sites/x.png", "Images", false)]
    [InlineData("Sites/x.png", "Images", false)]
    public void IsUnder_is_strictly_inside_the_folder_with_a_separator(string path, string folder, bool expected)
    {
        var root = Path.Combine(TestEnvironment.Root, "isunder");
        Assert.Equal(expected, GlobalConfig.IsUnder(Path.Combine(root, path), Path.Combine(root, folder)));
    }

    [Fact]
    public void IsUnder_is_false_for_blank_paths()
    {
        Assert.False(GlobalConfig.IsUnder(null, GlobalConfig.assetsRoot));
        Assert.False(GlobalConfig.IsUnder("", GlobalConfig.assetsRoot));
        Assert.False(GlobalConfig.IsUnder("  ", GlobalConfig.assetsRoot));
    }

    // ------------------------------------------------------------------ photos replaced in an editor (ImageService.DeleteStored)

    [Fact]
    public void A_replaced_photo_is_deleted_only_from_its_owners_folder()
    {
        var sitePhoto = AssetFile("Sites");
        var report = AssetFile(Path.Combine("Reports", "3"), "survey.pdf");
        var outside = OutsideFile("photo.png");
        try
        {
            ImageService.DeleteStored(GlobalConfig.ToStoredAssetPath(report), GlobalConfig.assetPath_Sites);
            ImageService.DeleteStored(outside, GlobalConfig.assetPath_Sites);
            ImageService.DeleteStored(GlobalConfig.ToStoredAssetPath(sitePhoto), GlobalConfig.assetPath_Units);
            Assert.True(File.Exists(report));
            Assert.True(File.Exists(outside));
            Assert.True(File.Exists(sitePhoto));

            ImageService.DeleteStored(GlobalConfig.ToStoredAssetPath(sitePhoto), GlobalConfig.assetPath_Sites);
            Assert.False(File.Exists(sitePhoto));
        }
        finally
        {
            if (File.Exists(report)) File.Delete(report);
            if (File.Exists(sitePhoto)) File.Delete(sitePhoto);
        }
    }

    [Fact]
    public void A_revision_copy_is_deleted_only_directly_in_the_shielding_folder()
    {
        var signedPhoto = AssetFile(Path.Combine("Shielding", VerificationPhotoStore.FolderName, "12"));
        var copy = AssetFile("Shielding");
        try
        {
            ImageService.DeleteStored(GlobalConfig.ToStoredAssetPath(signedPhoto), GlobalConfig.assetPath_Shielding, directlyIn: true);
            Assert.True(File.Exists(signedPhoto));

            ImageService.DeleteStored(GlobalConfig.ToStoredAssetPath(copy), GlobalConfig.assetPath_Shielding, directlyIn: true);
            Assert.False(File.Exists(copy));
        }
        finally
        {
            if (File.Exists(signedPhoto)) File.Delete(signedPhoto);
        }
    }

    // ------------------------------------------------------------------ A: image series folders

    private static void SetSeriesFolder(TestDatabase db, int id, string folder)
    {
        using var c = db.Open();
        Db.Execute(c, "UPDATE ImageSeries SET Folder = $f WHERE ID = $id", ("$f", folder), ("$id", id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("..")]
    [InlineData("Images/..")]
    [InlineData("Images")]
    [InlineData("Images/{unit}")]
    [InlineData("Images/{unit}/../{unit}")]
    [InlineData("Sites/{unit}/x")]
    [InlineData("{outside}")]                    // rooted: on Windows Path.Combine returns it as it is
    [InlineData("{outsideRelative}")]            // "../tmp/…": outside Assets on every OS
    [InlineData("{outsideRelativeFromImages}")]  // "Images/<unit>/../../../tmp/…"
    [InlineData("Images\\{unit}\\{uid}")]          // backslash segment
    [InlineData("Images/{unit}9/{uid}")]         // another unit's folder
    [InlineData("Images/{unit}/{uid}x")]         // another series' folder
    [InlineData("Images/{unit}/{uid}/sub")]      // deeper than a series folder
    [InlineData("images/{unit}/{uid}")]          // not the writer's spelling
    public void A_series_with_a_hostile_folder_is_deleted_but_the_folder_it_names_is_kept(string hostile)
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var id = ImageSeriesManagerTests.Register(u);
        var uid = ImageSeriesManager.Get(id)!.Uid;
        var outside = Path.GetDirectoryName(OutsideFile())!;
        string Relative(string from) => Path.GetRelativePath(from, outside).Replace('\\', '/');
        var unitFolder = Path.Combine(GlobalConfig.assetPath_Images, u.ToString());
        var folder = hostile.Replace("{unit}", u.ToString()).Replace("{uid}", uid)
            .Replace("{outsideRelativeFromImages}", $"Images/{u}/" + Relative(unitFolder))
            .Replace("{outsideRelative}", Relative(GlobalConfig.assetsRoot))
            .Replace("{outside}", outside);
        SetSeriesFolder(db, id, folder);
        var target = ImageSeriesManager.FullFolder(ImageSeriesManager.Get(id)!);
        Directory.CreateDirectory(target);
        var canary = Path.Combine(target, $"canary_{Guid.NewGuid():N}.txt");
        File.WriteAllText(canary, "keep me");
        try
        {
            ImageSeriesManager.Delete(id);

            Assert.Null(ImageSeriesManager.Get(id));
            Assert.True(File.Exists(canary), $"'{folder}' deleted {target}");
        }
        finally
        {
            if (File.Exists(canary)) File.Delete(canary);
        }
    }

    [Theory]
    [InlineData("Images/{unit}/{uid}", true)]
    [InlineData("Images/{unit}/C:{uid}", false)]   // a drive-relative segment on Windows
    [InlineData("Images/{unit}/x:{uid}", false)]   // colon
    [InlineData("Images\\{unit}\\{uid}", false)]  // backslashes
    [InlineData("Images/{unit}/./{uid}", false)]
    [InlineData("/Images/{unit}/{uid}", true)]     // a leading slash adds nothing: the same folder
    public void Only_the_writers_Images_unit_uid_folder_may_be_deleted(string stored, bool allowed)
    {
        var s = new ImageSeries { UnitId = 7, Uid = "abc123" };
        s = s with { Folder = stored.Replace("{unit}", "7").Replace("{uid}", "abc123") };
        var folder = ImageSeriesManager.DeletableFolder(s);
        if (allowed) Assert.Equal(Path.GetFullPath(Path.Combine(GlobalConfig.assetPath_Images, "7", "abc123")), Path.GetFullPath(folder!));
        else Assert.Null(folder);
    }

    [Fact]
    public void A_series_in_its_own_folder_still_has_the_folder_deleted()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = ImageSeriesManagerTests.Register(unit.id!.Value);
        var folder = ImageSeriesManager.FullFolder(ImageSeriesManager.Get(id)!);
        Assert.True(Directory.Exists(folder));

        ImageSeriesManager.Delete(id);

        Assert.Null(ImageSeriesManager.Get(id));
        Assert.False(Directory.Exists(folder));
    }

    // ------------------------------------------------------------------ B: shielding design files

    private static int AddDesign(int unitId, string? image, string? underlay, string? itemImage)
    {
        var plan = new FloorplanModel { UnderlayPath = underlay };
        if (itemImage is not null) plan.Items.Add(new FloorplanItem { Kind = "Image", ImagePath = itemImage });
        return ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unitId, Name = "Rad Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanImagePath = image, FloorplanData = plan.ToJson(),
        });
    }

    [Fact]
    public void A_design_whose_files_point_outside_the_shielding_folder_is_deleted_but_the_files_are_kept()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var image = OutsideFile("floorplan.png");
        var underlay = OutsideFile("underlay.png");
        var sitePhoto = AssetFile("Sites");
        var id = AddDesign(unit.id!.Value, image, underlay, GlobalConfig.ToStoredAssetPath(sitePhoto));

        ShieldingManager.DeleteDesign(id);

        Assert.Null(ShieldingManager.GetDesign(id));
        Assert.True(File.Exists(image));
        Assert.True(File.Exists(underlay));
        Assert.True(File.Exists(sitePhoto));
        File.Delete(sitePhoto);
    }

    [Fact]
    public void A_design_whose_files_are_in_a_shielding_subfolder_such_as_a_verification_folder_keeps_them()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var signedPhoto = AssetFile(Path.Combine("Shielding", VerificationPhotoStore.FolderName, "12"));
        var snapshot = AssetFile(Path.Combine("Shielding", VerificationPhotoStore.FolderName, "12", "floorplan_x"));
        var other = AssetFile(Path.Combine("Shielding", "sub"));
        var id = AddDesign(unit.id!.Value, GlobalConfig.ToStoredAssetPath(signedPhoto), GlobalConfig.ToStoredAssetPath(snapshot),
            GlobalConfig.ToStoredAssetPath(other));

        ShieldingManager.DeleteDesign(id);

        Assert.Null(ShieldingManager.GetDesign(id));
        Assert.True(File.Exists(signedPhoto));
        Assert.True(File.Exists(snapshot));
        Assert.True(File.Exists(other));
        foreach (var f in new[] { signedPhoto, snapshot, other }) File.Delete(f);
    }

    [Fact]
    public void A_design_whose_files_are_in_the_shielding_folder_still_has_them_deleted()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var image = AssetFile("Shielding");
        var underlay = AssetFile("Shielding");
        var item = AssetFile("Shielding");
        var id = AddDesign(unit.id!.Value, GlobalConfig.ToStoredAssetPath(image), GlobalConfig.ToStoredAssetPath(underlay),
            GlobalConfig.ToStoredAssetPath(item));

        ShieldingManager.DeleteDesign(id);

        Assert.Null(ShieldingManager.GetDesign(id));
        Assert.False(File.Exists(image));
        Assert.False(File.Exists(underlay));
        Assert.False(File.Exists(item));
    }

    // ------------------------------------------------------------------ C: practice logo

    private static void SetLogoPath(TestDatabase db, string stored)
    {
        PracticeBrandManager.Save("Guard Physics", Array.Empty<string?>());
        using var c = db.Open();
        Db.Execute(c, "UPDATE PracticeBrand SET LogoPath = $p WHERE Id = 1", ("$p", stored));
    }

    [Fact]
    public void Removing_a_logo_that_points_outside_the_practice_folder_clears_it_but_keeps_the_file()
    {
        using var db = TestDatabase.Create();
        var outside = OutsideFile("logo.png");
        SetLogoPath(db, outside);
        PracticeBrandManager.RemoveLogo();
        Assert.Null(PracticeBrandManager.Get().LogoPath);
        Assert.True(File.Exists(outside));

        var sitePhoto = AssetFile("Sites");
        SetLogoPath(db, GlobalConfig.ToStoredAssetPath(sitePhoto));
        PracticeBrandManager.RemoveLogo();
        Assert.Null(PracticeBrandManager.Get().LogoPath);
        Assert.True(File.Exists(sitePhoto));
        File.Delete(sitePhoto);
    }

    [Fact]
    public void Removing_a_logo_in_the_practice_folder_still_deletes_the_file()
    {
        using var db = TestDatabase.Create();
        var logo = AssetFile(PracticeBrandManager.AssetSubfolder);
        SetLogoPath(db, GlobalConfig.ToStoredAssetPath(logo));
        PracticeBrandManager.RemoveLogo();
        Assert.Null(PracticeBrandManager.Get().LogoPath);
        Assert.False(File.Exists(logo));
    }

    // ------------------------------------------------------------------ D: resource library files

    [Fact]
    public void A_library_path_that_resolves_outside_the_resources_folder_is_deleted_but_the_file_is_kept()
    {
        using var db = TestDatabase.Create();
        // "Resources/…" passes the prefix check; the missing file resolves by its bare name to another asset folder.
        var sitePhoto = AssetFile("Sites");
        var item = new ResourceItem
        {
            Modality = ModalityGroup.CT, Title = "Hostile", FilePath = "Resources/CT/Missing/" + Path.GetFileName(sitePhoto)
        };
        ReferenceDataManager.AddResource(item);
        Assert.Equal(Path.GetFullPath(sitePhoto), Path.GetFullPath(item.ResolvedFile!));

        ReferenceDataManager.DeleteResource(item);

        Assert.Empty(ReferenceDataManager.GetResources());
        Assert.True(File.Exists(sitePhoto));
        File.Delete(sitePhoto);
    }

    [Fact]
    public void A_library_file_in_the_resources_folder_is_still_deleted()
    {
        using var db = TestDatabase.Create();
        var file = AssetFile(Path.Combine("Resources", "CT"));
        var item = new ResourceItem { Modality = ModalityGroup.CT, Title = "Copied", FilePath = GlobalConfig.ToStoredAssetPath(file) };
        ReferenceDataManager.AddResource(item);

        ReferenceDataManager.DeleteResource(item);

        Assert.Empty(ReferenceDataManager.GetResources());
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void A_library_file_named_with_other_slashes_by_a_second_resource_is_kept_until_the_last_is_deleted()
    {
        using var db = TestDatabase.Create();
        var file = AssetFile(Path.Combine("Resources", "CT"));
        var stored = GlobalConfig.ToStoredAssetPath(file);
        var a = new ResourceItem { Modality = ModalityGroup.CT, Title = "A", FilePath = stored };
        var b = new ResourceItem { Modality = ModalityGroup.CT, Title = "B", FilePath = stored.Replace('/', '\\') };
        ReferenceDataManager.AddResource(a);
        ReferenceDataManager.AddResource(b);
        Assert.Equal(Path.GetFullPath(file), Path.GetFullPath(b.ResolvedFile!));

        ReferenceDataManager.DeleteResource(a);
        Assert.True(File.Exists(file));
        ReferenceDataManager.DeleteResource(b);
        Assert.False(File.Exists(file));
    }

    // ------------------------------------------------------------------ E: unit report files

    private UnitReport AddReport(TestDatabase db, int unitId, string? storedPath)
    {
        var source = OutsideFile("survey.pdf");
        var id = UnitReportManager.AddReport(new UnitReport { UnitID = unitId, Title = "Annual survey" }, source);
        File.Delete(source);
        if (storedPath is not null)
        {
            using var c = db.Open();
            Db.Execute(c, "UPDATE UnitReports SET FilePath = $p WHERE ID = $id", ("$p", storedPath), ("$id", id));
        }
        return UnitReportManager.GetReports(unitId).Single(r => r.Id == id);
    }

    [Fact]
    public void A_report_whose_file_is_in_a_folder_beside_reports_is_deleted_but_the_file_is_kept()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var beside = AssetFile("Reports_old");          // shares the "Reports" prefix without being inside Reports
        var report = AddReport(db, unit.id!.Value, beside);

        UnitReportManager.DeleteReport(report);

        Assert.Empty(UnitReportManager.GetReports(unit.id!.Value));
        Assert.True(File.Exists(beside));

        var second = AssetFile("Reports_old");
        AddReport(db, unit.id!.Value, GlobalConfig.ToStoredAssetPath(second));
        EquipmentManager.DeleteUnit(unit.id);
        Assert.True(File.Exists(second));
        File.Delete(beside);
        File.Delete(second);
    }

    [Fact]
    public void A_report_in_the_reports_folder_still_has_its_file_deleted()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var report = AddReport(db, unit.id!.Value, null);
        var file = report.ResolvedFile!;
        Assert.True(File.Exists(file));

        UnitReportManager.DeleteReport(report);

        Assert.Empty(UnitReportManager.GetReports(unit.id!.Value));
        Assert.False(File.Exists(file));
    }

    // ------------------------------------------------------------------ F: discarded verification photos

    [AvaloniaFact]
    public void Discarding_unsaved_photos_deletes_only_files_in_the_verification_photo_folder()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
        });
        var sitePhoto = AssetFile("Sites");
        var outside = OutsideFile("photo.png");
        var staged = AssetFile(Path.Combine("Shielding", VerificationPhotoStore.FolderName, VerificationPhotoStore.StagingFolderName, "wp66"));
        try
        {
            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, ShieldingManager.GetDesign(designId)!, null);
            var context = (VerificationSectionContext)typeof(ShieldingVerificationEditorViewModel)
                .GetField("_context", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(editor)!;
            context.Imported.AddRange(new[] { GlobalConfig.ToStoredAssetPath(sitePhoto), outside, GlobalConfig.ToStoredAssetPath(staged) });

            editor.DiscardUnsavedPhotos();

            Assert.True(File.Exists(sitePhoto));
            Assert.True(File.Exists(outside));
            Assert.False(File.Exists(staged));
        }
        finally
        {
            GlobalConfig.currentUser = null;
            if (File.Exists(sitePhoto)) File.Delete(sitePhoto);
        }
    }
}
