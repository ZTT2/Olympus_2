using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>Modality groups and the per-modality reference model fields.</summary>
public class ReferenceSchemaTests
{
    [Fact]
    public void Every_unit_modality_belongs_to_exactly_one_group()
    {
        foreach (var modality in Modalities.All)
            Assert.Single(ModalityGroup.All, g => g.Modalities.Contains(modality));
        Assert.Equal(9, ModalityGroup.All.Count);
    }

    [Theory]
    [InlineData(Modalities.XRayPortable, ModalityGroup.XRay)]
    [InlineData(Modalities.FluoroCArm, ModalityGroup.Fluoroscopy)]
    [InlineData("Mammography", ModalityGroup.Mammography)]   // legacy spelling
    [InlineData("PET", ModalityGroup.NuclearMedicine)]       // legacy spelling
    [InlineData(Modalities.CT, ModalityGroup.CT)]
    public void Unit_modalities_map_to_their_group(string modality, string group) =>
        Assert.Equal(group, ModalityGroup.ForModality(modality)?.Name);

    [Theory]
    [InlineData(Modalities.DentalIntraoral, ModalityGroup.Dental)]
    [InlineData(Modalities.DentalPanoramic, ModalityGroup.Dental)]
    [InlineData(Modalities.DentalCBCT, ModalityGroup.Dental)]
    [InlineData(Modalities.DEXA, ModalityGroup.BoneDensitometry)]
    [InlineData(Modalities.XRayCabinet, ModalityGroup.XRay)]
    public void New_modalities_are_in_their_group_and_have_a_default_protocol(string modality, string group)
    {
        Assert.Equal(group, ModalityGroup.ForModality(modality)?.Name);
        Assert.Contains(modality, Modalities.All);
        var protocol = Olympus_2.Models.Testing.TestProtocolService.Default(modality);
        Assert.NotNull(protocol);
        Assert.NotEmpty(protocol!.Tests);
        Assert.Equal(modality, protocol.UnitType);
        Assert.NotEmpty(ReferenceModelSchema.FieldsFor(group, modality));
    }

    [Fact]
    public void Unknown_modalities_have_no_group()
    {
        Assert.Null(ModalityGroup.ForModality("Dental"));   // a group name, not a unit modality
        Assert.Null(ModalityGroup.ForModality(null));
        Assert.Null(ModalityGroup.Find("Veterinary"));
        Assert.Equal(ModalityGroup.CT, ModalityGroup.Find("ct")?.Name);
    }

    [Fact]
    public void Every_group_has_its_own_fields_with_unique_keys()
    {
        foreach (var group in ModalityGroup.All)
        {
            var fields = ReferenceModelSchema.FieldsFor(group.Name);
            Assert.True(fields.Count >= 5, $"{group.Name} has {fields.Count} fields");
            Assert.Equal(fields.Count, fields.Select(f => f.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(fields, f => Assert.False(string.IsNullOrWhiteSpace(f.Label)));
            Assert.All(fields.Where(f => f.Kind == ReferenceFieldKind.Choice), f => Assert.NotEmpty(f.Options));
            Assert.NotEmpty(ReferenceModelSchema.SectionsFor(group.Name));
        }

        // Different modalities record different information.
        var ct = ReferenceModelSchema.FieldsFor(ModalityGroup.CT).Select(f => f.Key).ToHashSet();
        var mri = ReferenceModelSchema.FieldsFor(ModalityGroup.MRI).Select(f => f.Key).ToHashSet();
        Assert.Contains("detectorRows", ct);
        Assert.Contains("fieldStrength", mri);
        Assert.DoesNotContain("fieldStrength", ct);
        Assert.Empty(ReferenceModelSchema.FieldsFor("Veterinary"));
    }

    [Fact]
    public void Labels_include_units()
    {
        var kvp = ReferenceModelSchema.FieldsFor(ModalityGroup.XRay).Single(f => f.Key == "maxKvp");
        Assert.Equal("Max tube potential (kV)", kvp.DisplayLabel);
        Assert.Equal(new[] { "Yes", "No" },
            ReferenceModelSchema.FieldsFor(ModalityGroup.XRay).Single(f => f.Key == "pbl").Options);
    }

    [Fact]
    public void Values_are_validated_by_field_kind()
    {
        var fields = ReferenceModelSchema.FieldsFor(ModalityGroup.XRay);
        var number = fields.Single(f => f.Key == "maxKvp");
        var choice = fields.Single(f => f.Key == "detectorType");
        var yesNo = fields.Single(f => f.Key == "pbl");
        var text = fields.Single(f => f.Key == "tubeModel");

        TestEnvironment.UseInvariantNumbers();
        Assert.Null(ReferenceModelSchema.Validate(number, "150"));
        Assert.Null(ReferenceModelSchema.Validate(number, "12.5"));
        Assert.Null(ReferenceModelSchema.Validate(number, null));
        Assert.NotNull(ReferenceModelSchema.Validate(number, "lots"));
        Assert.Null(ReferenceModelSchema.Validate(choice, "CR"));
        Assert.NotNull(ReferenceModelSchema.Validate(choice, "Film"));
        Assert.Null(ReferenceModelSchema.Validate(yesNo, "Yes"));
        Assert.NotNull(ReferenceModelSchema.Validate(yesNo, "Maybe"));
        Assert.Null(ReferenceModelSchema.Validate(text, "anything at all"));
    }

    [Fact]
    public void Model_values_round_trip_and_keep_unknown_keys()
    {
        var m = new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution" };
        m["detectorRows"] = "256";
        m["retiredField"] = "kept";
        m["coverage"] = "   ";   // blank clears
        var back = ReferenceModel.ValuesFromJson(m.ToJson());
        Assert.Equal("256", back["DETECTORROWS"]);   // keys are case-insensitive
        Assert.Equal("kept", back["retiredField"]);
        Assert.False(back.ContainsKey("coverage"));
        Assert.Empty(ReferenceModel.ValuesFromJson("not json"));
        Assert.Empty(ReferenceModel.ValuesFromJson(null));
    }

    [Fact]
    public void Completeness_counts_filled_schema_fields()
    {
        // Only Core fields count (D116): modes is Core, elastography is Recommended.
        var m = new ReferenceModel { Modality = ModalityGroup.Ultrasound };
        var total = ReferenceModelSchema.FieldsFor(ModalityGroup.Ultrasound).Count(f => f.IsCore);
        Assert.Equal($"0/{total}", m.Completeness);
        m["modes"] = "B; Colour";
        m["elastography"] = "Strain";
        m["notInSchema"] = "x";
        Assert.Equal($"1/{total}", m.Completeness);
    }

    [Fact]
    public void Resource_display_helpers()
    {
        var r = new ResourceItem { SubType = "ACR Manual", Publisher = "ACR", Year = "2017", FilePath = "Resources/CT/QC Manual.pdf" };
        Assert.Equal("ACR Manual · ACR · 2017", r.SourceLine);
        Assert.Equal("QC Manual.pdf", r.FileName);
        Assert.Equal("PDF", r.FileType);
        Assert.True(r.FileMissing);
        Assert.Equal("Link", new ResourceItem { Url = "https://acr.org" }.FileType);
        Assert.Equal("—", new ResourceItem().FileType);
    }

    [Theory]
    [InlineData("https://www.acr.org/qc", true)]
    [InlineData("www.aapm.org/pubs", true)]
    [InlineData("http://ncrponline.org", true)]
    [InlineData("ftp://example.org/file", false)]
    [InlineData("file:///C:/secret.pdf", false)]
    [InlineData("not a link", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Web_addresses_are_checked(string? text, bool ok) =>
        Assert.Equal(ok, LauncherService.TryMakeWebUri(text, out _));
}

/// <summary>Reference models and resources in the database.</summary>
public class ReferenceDataDatabaseTests
{
    private static ReferenceModel Model(string make, string model, string modality = ModalityGroup.XRay) =>
        new() { Modality = modality, Make = make, Model = model, UnitType = Modalities.XRayRoom };

    [Fact]
    public void Reference_models_are_created_listed_updated_and_deleted()
    {
        using var db = TestDatabase.Create();

        var ysio = Model("Siemens", "Ysio Max");
        ysio["maxKvp"] = "150";
        ysio["dapMeter"] = "Yes";
        var id = ReferenceDataManager.AddReferenceModel(ysio);
        ReferenceDataManager.AddReferenceModel(Model("Carestream", "DRX-Evolution"));
        ReferenceDataManager.AddReferenceModel(Model("GE", "Revolution CT", ModalityGroup.CT));

        var xray = ReferenceDataManager.GetReferenceModels(ModalityGroup.XRay);
        Assert.Equal(new[] { "Carestream", "Siemens" }, xray.Select(m => m.Make));   // sorted by make
        Assert.Equal(3, ReferenceDataManager.GetReferenceModels().Count);

        var loaded = ReferenceDataManager.GetReferenceModel(id)!;
        Assert.Equal("150", loaded["maxKvp"]);
        Assert.Equal("Yes", loaded["dapMeter"]);
        Assert.Equal(Modalities.XRayRoom, loaded.UnitType);
        Assert.NotNull(loaded.CreatedDate);

        loaded.Model = "Ysio X.pree";
        loaded["maxKvp"] = null;
        loaded.Notes = "Replaced Ysio Max";
        ReferenceDataManager.UpdateReferenceModel(loaded);
        var updated = ReferenceDataManager.GetReferenceModel(id)!;
        Assert.Equal("Ysio X.pree", updated.Model);
        Assert.Null(updated["maxKvp"]);
        Assert.Equal("Replaced Ysio Max", updated.Notes);

        ReferenceDataManager.DeleteReferenceModel(id);
        Assert.Null(ReferenceDataManager.GetReferenceModel(id));
        Assert.Equal(2, ReferenceDataManager.GetReferenceModels().Count);
    }

    [Fact]
    public void A_make_and_model_can_only_be_entered_once_per_modality()
    {
        using var db = TestDatabase.Create();
        ReferenceDataManager.AddReferenceModel(Model("Siemens", "Ysio Max"));

        var duplicate = Assert.Throws<InvalidOperationException>(() => ReferenceDataManager.AddReferenceModel(Model("SIEMENS", "ysio max")));
        Assert.Contains("already", duplicate.Message);

        // The same name under another modality is fine, and saving a model over itself is fine.
        ReferenceDataManager.AddReferenceModel(Model("Siemens", "Ysio Max", ModalityGroup.Fluoroscopy));
        var own = ReferenceDataManager.GetReferenceModels(ModalityGroup.XRay).Single();
        ReferenceDataManager.UpdateReferenceModel(own);

        // Renaming onto another existing model is refused.
        var other = Model("Siemens", "Multix");
        ReferenceDataManager.AddReferenceModel(other);
        other.Model = "Ysio Max";
        Assert.Throws<InvalidOperationException>(() => ReferenceDataManager.UpdateReferenceModel(other));
    }

    [Fact]
    public void Reference_models_need_a_make_model_and_known_modality()
    {
        using var db = TestDatabase.Create();
        Assert.Throws<ArgumentException>(() => ReferenceDataManager.AddReferenceModel(Model("", "X")));
        Assert.Throws<ArgumentException>(() => ReferenceDataManager.AddReferenceModel(Model("Make", " ")));
        Assert.Throws<ArgumentException>(() => ReferenceDataManager.AddReferenceModel(Model("Make", "Model", "Veterinary")));
        Assert.Throws<ArgumentException>(() => ReferenceDataManager.UpdateReferenceModel(Model("Make", "Model")));   // never saved
    }

    [Fact]
    public void Resources_are_created_listed_updated_and_deleted()
    {
        using var db = TestDatabase.Create();
        var acr = new ResourceItem
        {
            Modality = ModalityGroup.CT, SubType = "ACR Manual", Title = "CT QC Manual", Publisher = "ACR",
            Year = "2017", Url = "https://www.acr.org"
        };
        var id = ReferenceDataManager.AddResource(acr);
        ReferenceDataManager.AddResource(new ResourceItem
        {
            Modality = ModalityGroup.CT, SubType = "AAPM Report", Title = "TG-204", Url = "https://aapm.org"
        });
        ReferenceDataManager.AddResource(new ResourceItem
        {
            Modality = ModalityGroup.MRI, SubType = "ACR Manual", Title = "MRI QC Manual", Url = "https://acr.org"
        });

        var ct = ReferenceDataManager.GetResources(ModalityGroup.CT);
        Assert.Equal(new[] { "AAPM Report", "ACR Manual" }, ct.Select(r => r.SubType));   // sorted by type
        Assert.Equal(3, ReferenceDataManager.GetResources().Count);
        var loaded = ct.Single(r => r.Id == id);
        Assert.Equal("ACR", loaded.Publisher);
        Assert.NotNull(loaded.AddedDate);

        loaded.Title = "CT Quality Control Manual";
        loaded.Year = null;
        ReferenceDataManager.UpdateResource(loaded);
        var updated = ReferenceDataManager.GetResources(ModalityGroup.CT).Single(r => r.Id == id);
        Assert.Equal("CT Quality Control Manual", updated.Title);
        Assert.Null(updated.Year);

        ReferenceDataManager.DeleteResource(updated);
        Assert.Single(ReferenceDataManager.GetResources(ModalityGroup.CT));
    }

    [Fact]
    public void Resources_need_a_title_type_and_a_file_or_link()
    {
        using var db = TestDatabase.Create();
        Assert.Throws<ArgumentException>(() => ReferenceDataManager.AddResource(new ResourceItem { Url = "https://a.org" }));
        Assert.Throws<ArgumentException>(() => ReferenceDataManager.AddResource(new ResourceItem { Title = "No file or link" }));
        Assert.Throws<ArgumentException>(() =>
            ReferenceDataManager.AddResource(new ResourceItem { Title = "T", Url = "https://a.org", Modality = "Veterinary" }));
        Assert.Throws<ArgumentException>(() =>
            ReferenceDataManager.AddResource(new ResourceItem { Title = "T", Url = "https://a.org", SubType = " " }));
    }

    private static string TempFile(string name, string content = "%PDF-1.4 test")
    {
        var folder = Path.Combine(TestEnvironment.Root, "incoming", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void Files_are_copied_into_the_resources_folder_without_overwriting()
    {
        var source = TempFile("Report 147.pdf");
        var first = ReferenceDataManager.CopyIntoLibrary(source, ModalityGroup.XRay);
        var second = ReferenceDataManager.CopyIntoLibrary(source, ModalityGroup.XRay);

        Assert.StartsWith("Resources/X-Ray/", first);
        Assert.NotEqual(first, second);
        Assert.EndsWith(".pdf", second);
        Assert.True(ReferenceDataManager.IsInResourceLibrary(first));
        Assert.True(File.Exists(GlobalConfig.ResolveAssetPath(first)));
        Assert.True(File.Exists(source)); // the original is untouched
        Assert.False(ReferenceDataManager.IsInResourceLibrary(source));
    }

    [Fact]
    public void Deleting_a_resource_removes_its_library_copy_but_never_a_linked_file()
    {
        using var db = TestDatabase.Create();

        var copied = new ResourceItem
        {
            Modality = ModalityGroup.CT, Title = "Copied",
            FilePath = ReferenceDataManager.CopyIntoLibrary(TempFile("copied.pdf"), ModalityGroup.CT)
        };
        var linkedPath = TempFile("linked.pdf");
        var linked = new ResourceItem { Modality = ModalityGroup.CT, Title = "Linked", FilePath = linkedPath };
        ReferenceDataManager.AddResource(copied);
        ReferenceDataManager.AddResource(linked);

        var copiedFile = copied.ResolvedFile!;
        Assert.True(File.Exists(copiedFile));
        Assert.Equal(linkedPath, linked.ResolvedFile);

        ReferenceDataManager.DeleteResource(copied);
        ReferenceDataManager.DeleteResource(linked);
        Assert.False(File.Exists(copiedFile));
        Assert.True(File.Exists(linkedPath));
        Assert.Empty(ReferenceDataManager.GetResources());
    }

    [Fact]
    public void A_library_file_shared_by_two_resources_is_kept_until_the_last_is_deleted()
    {
        using var db = TestDatabase.Create();
        var stored = ReferenceDataManager.CopyIntoLibrary(TempFile("shared.pdf"), ModalityGroup.MRI);
        var a = new ResourceItem { Modality = ModalityGroup.MRI, Title = "A", FilePath = stored };
        var b = new ResourceItem { Modality = ModalityGroup.MRI, Title = "B", FilePath = stored };
        ReferenceDataManager.AddResource(a);
        ReferenceDataManager.AddResource(b);
        var file = a.ResolvedFile!;

        ReferenceDataManager.DeleteResource(a);
        Assert.True(File.Exists(file));
        ReferenceDataManager.DeleteResource(b);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Tables_can_be_created_more_than_once()
    {
        using var db = TestDatabase.Create();
        ReferenceDataManager.CreateTables();
        ReferenceDataManager.CreateTables();
        Assert.Empty(ReferenceDataManager.GetReferenceModels());
    }
}
