using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The reviewed reference model field lists (D116): lists per unit type, tiers, list and link fields, keys of earlier
/// lists that formulas still read, the upgrade of older models, and the component catalogues (D117).
/// </summary>
public class ReferenceFieldListTests
{
    private static IEnumerable<IReadOnlyList<ReferenceField>> EveryList()
    {
        foreach (var group in ModalityGroup.All)
            foreach (var type in group.Modalities)
                yield return ReferenceModelSchema.FieldsFor(group.Name, type);
        foreach (var kind in Enum.GetValues<ReferenceComponentKind>())
            yield return ReferenceModelSchema.ComponentFieldsFor(ReferenceComponents.LinkTargetOf(kind));
    }

    [Fact]
    public void Every_list_is_well_formed()
    {
        foreach (var fields in EveryList())
        {
            Assert.NotEmpty(fields);
            Assert.Equal(fields.Count, fields.Select(f => f.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(fields, f => Assert.False(string.IsNullOrWhiteSpace(f.Why), $"{f.Key} has no reason"));
            Assert.All(fields.Where(f => f.Kind == ReferenceFieldKind.Choice), f => Assert.True(f.Options.Count >= 2, f.Key));
            Assert.All(fields.Where(f => f.NumericItems), f => Assert.Equal(ReferenceFieldKind.List, f.Kind));
            Assert.All(fields.Where(f => f.Kind == ReferenceFieldKind.Link), f => Assert.NotEqual(ReferenceLinkTarget.None, f.LinkTarget));
            Assert.Contains(fields, f => f.IsCore);
        }
    }

    [Fact]
    public void Monitors_and_PET_have_their_own_lists_inside_their_groups()
    {
        var monitor = ReferenceModelSchema.FieldsFor(ModalityGroup.Mammography, Modalities.MammoMonitor).Select(f => f.Key).ToHashSet();
        var room = ReferenceModelSchema.FieldsFor(ModalityGroup.Mammography, Modalities.MammoRoom).Select(f => f.Key).ToHashSet();
        Assert.Contains("maxLuminance", monitor);
        Assert.DoesNotContain("maxKvp", monitor);
        Assert.DoesNotContain("dicomModelNames", monitor);          // a monitor has no DICOM identity
        Assert.Contains("aliases", monitor);                        // …but Other names and the source apply to every list
        Assert.Contains("specSource", monitor);
        Assert.Contains("maxKvp", room);
        Assert.Contains("dicomModelNames", room);

        var pet = ReferenceModelSchema.FieldsFor(ModalityGroup.NuclearMedicine, Modalities.NMPET).Select(f => f.Key).ToHashSet();
        var gamma = ReferenceModelSchema.FieldsFor(ModalityGroup.NuclearMedicine, Modalities.NMGammaCamera).Select(f => f.Key).ToHashSet();
        Assert.Contains("petSensitivity", pet);
        Assert.Contains("tof", pet);
        Assert.DoesNotContain("tof", gamma);
        Assert.Contains("collimators", gamma);

        // A model with no unit type uses the group's main list.
        Assert.Contains("maxKvp", ReferenceModelSchema.FieldsFor(ModalityGroup.Mammography).Select(f => f.Key));
    }

    [Fact]
    public void Fields_for_other_unit_types_are_hidden()
    {
        var room = ReferenceModelSchema.FieldsFor(ModalityGroup.XRay, Modalities.XRayRoom).Select(f => f.Key).ToList();
        var portable = ReferenceModelSchema.FieldsFor(ModalityGroup.XRay, Modalities.XRayPortable).Select(f => f.Key).ToList();
        Assert.Contains("receptors", room);
        Assert.DoesNotContain("powerSource", room);
        Assert.Contains("powerSource", portable);
        Assert.DoesNotContain("receptors", portable);
        var cabinet = ReferenceModelSchema.FieldsFor(ModalityGroup.XRay, Modalities.XRayCabinet).Select(f => f.Key).ToList();
        Assert.Contains("interlocks", cabinet);
        Assert.DoesNotContain("interlocks", room);
        Assert.DoesNotContain("receptors", cabinet);
        Assert.Contains("stereoAngle", ReferenceModelSchema.FieldsFor(ModalityGroup.Mammography, Modalities.MammoStereotactic).Select(f => f.Key));
        Assert.DoesNotContain("stereoAngle", ReferenceModelSchema.FieldsFor(ModalityGroup.Mammography, Modalities.MammoRoom).Select(f => f.Key));
    }

    [Fact]
    public void List_values_split_on_semicolons_and_validate_their_items()
    {
        var kv = ReferenceModelSchema.FieldsFor(ModalityGroup.CT).Single(f => f.Key == "kvSettings");
        Assert.Equal(new[] { 70.0, 80, 100, 120 }, ReferenceModelSchema.NumbersOf("70; 80, 100;120"));
        Assert.Null(ReferenceModelSchema.Validate(kv, "70; 80; 100"));
        Assert.NotNull(ReferenceModelSchema.Validate(kv, "70; high"));

        var filters = ReferenceModelSchema.FieldsFor(ModalityGroup.Mammography).Single(f => f.Key == "targetFilter");
        Assert.Equal(new[] { "W/Rh", "W/Ag" }, ReferenceModelSchema.SplitList("W/Rh; W/Ag"));   // "/" is not a separator
        Assert.Null(ReferenceModelSchema.Validate(filters, "W/Rh; W/Ag"));

        var modes = ReferenceModelSchema.FieldsFor(ModalityGroup.Mammography).Single(f => f.Key == "fdaModes");
        Assert.Null(ReferenceModelSchema.Validate(modes, "2D; DBT"));
        Assert.NotNull(ReferenceModelSchema.Validate(modes, "2D; 4D"));
        Assert.Equal("a; b", ReferenceModelSchema.JoinList(new[] { " a ", "b", "", "a" }));
        Assert.Null(ReferenceModelSchema.JoinList(Array.Empty<string>()));
    }

    [Fact]
    public void Completeness_counts_core_fields_only()
    {
        var model = new ReferenceModel { Modality = ModalityGroup.MRI, UnitType = Modalities.MRI, Make = "Acme", Model = "M1" };
        var core = ReferenceModelSchema.FieldsFor(ModalityGroup.MRI, Modalities.MRI).Count(f => f.IsCore);
        Assert.Equal($"0/{core}", model.Completeness);
        model["fieldStrength"] = "1.5";
        model["homogeneity"] = "0.5 ppm";   // Optional: does not count
        Assert.Equal($"1/{core}", model.Completeness);
    }

    // ------------------------------------------------------------------ keys of earlier lists

    private static ReferenceModel Model(string group, string? type, params (string Key, string Value)[] values)
    {
        var model = new ReferenceModel { Modality = group, UnitType = type, Make = "Acme", Model = "M1" };
        foreach (var (key, value) in values) model.Values[key] = value;
        return model;
    }

    private static Units Unit(string modality) => new() { Modality = modality, Make = "Acme", Model = "M1", SerialNumber = "SN-1" };

    [Fact]
    public void Old_keys_read_from_the_fields_that_replaced_them()
    {
        var xray = UnitAttributeReader.ValuesFor(Unit(Modalities.XRayRoom), Model(ModalityGroup.XRay, Modalities.XRayRoom,
            ("kapMeter", "Calculated"), ("focalSpotSmall", "0.6"), ("focalSpotLarge", "1.2"), ("totalFiltration", "2.7")));
        Assert.True(xray["dapMeter"].Value!.Value.Boolean);
        Assert.Equal("0.6 / 1.2", xray["focalSpots"].Value!.Value.Text);
        Assert.Equal(2.7, xray["inherentFiltration"].Value!.Value.Number);

        var mammo = UnitAttributeReader.ValuesFor(Unit(Modalities.MammoRoom), Model(ModalityGroup.Mammography, Modalities.MammoRoom, ("fdaModes", "2D; DBT")));
        Assert.True(mammo["tomosynthesis"].Value!.Value.Boolean);
        Assert.False(mammo["contrastEnhanced"].Value!.Value.Boolean);

        var ct = UnitAttributeReader.ValuesFor(Unit(Modalities.CT), Model(ModalityGroup.CT, Modalities.CT, ("kvSettings", "80; 100; 140")));
        Assert.Equal(140, ct["maxKvp"].Value!.Value.Number);
        Assert.Equal(new[] { 80.0, 100, 140 }, ct["kvSettings"].Value!.Value.List);

        var nm = UnitAttributeReader.ValuesFor(Unit(Modalities.NMGammaCamera), Model(ModalityGroup.NuclearMedicine, Modalities.NMGammaCamera, ("ctOption", "None")));
        Assert.False(nm["hybridCt"].Value!.Value.Boolean);
    }

    [Fact]
    public void Old_keys_fall_back_to_their_stored_values()
    {
        var xray = UnitAttributeReader.ValuesFor(Unit(Modalities.XRayRoom), Model(ModalityGroup.XRay, null, ("dapMeter", "No"), ("pixelPitch", "139")));
        Assert.False(xray["dapMeter"].Value!.Value.Boolean);
        Assert.Equal(139, xray["pixelPitch"].Value!.Value.Number);

        var mammo = UnitAttributeReader.ValuesFor(Unit(Modalities.MammoRoom), Model(ModalityGroup.Mammography, null, ("tomosynthesis", "Yes")));
        Assert.True(mammo["tomosynthesis"].Value!.Value.Boolean);
    }

    [Fact]
    public void Formulas_can_still_name_old_keys_and_number_lists_are_lists()
    {
        var xray = UnitAttributeReader.KeysFor(Modalities.XRayRoom);
        Assert.Equal(UnitAttributeKind.Boolean, xray["dapMeter"].Kind);
        Assert.Equal(UnitAttributeKind.Number, xray["pixelPitch"].Kind);
        Assert.Equal(UnitAttributeKind.Number, xray["aecChambers"].Kind);
        Assert.False(xray.ContainsKey("compatibleDetectors"));            // links are not unit attributes

        var ct = UnitAttributeReader.KeysFor(Modalities.CT);
        Assert.Equal(UnitAttributeKind.List, ct["kvSettings"].Kind);
        Assert.Equal(UnitAttributeKind.Number, ct["maxKvp"].Kind);
        Assert.Equal(UnitAttributeKind.Boolean, UnitAttributeReader.KeysFor(Modalities.MammoRoom)["tomosynthesis"].Kind);
    }

    [Fact]
    public void A_number_list_survives_the_session_snapshot()
    {
        var values = UnitAttributeReader.ValuesFor(Unit(Modalities.CT), Model(ModalityGroup.CT, Modalities.CT, ("kvSettings", "80; 120")));
        var json = UnitAttributeReader.ToSnapshot(values, new[] { "kvSettings" });
        var back = UnitAttributeReader.FromSnapshot(json, Modalities.CT);
        Assert.Equal(new[] { 80.0, 120 }, back["kvSettings"].Value!.Value.List);
    }

    // ------------------------------------------------------------------ upgrade of an older model

    [Fact]
    public void Opening_an_older_model_fills_the_new_fields()
    {
        var xray = ReferenceModelSchema.Upgrade(Model(ModalityGroup.XRay, Modalities.XRayRoom,
            ("dapMeter", "Yes"), ("focalSpots", "0.6 / 1.2"), ("inherentFiltration", "2.5"), ("addedFiltration", "0.1 mm Cu, 0.2 mm Cu")));
        Assert.Equal("Built-in chamber", xray.Values["kapMeter"]);
        Assert.Equal("0.6", xray.Values["focalSpotSmall"]);
        Assert.Equal("1.2", xray.Values["focalSpotLarge"]);
        Assert.Equal("2.5", xray.Values["totalFiltration"]);
        Assert.Equal("0.1 mm Cu; 0.2 mm Cu", xray.Values["addedFiltration"]);
        Assert.Superset(new HashSet<string> { "dapMeter", "focalSpots", "inherentFiltration" }, xray.Replaced.ToHashSet());

        var mammo = ReferenceModelSchema.Upgrade(Model(ModalityGroup.Mammography, Modalities.MammoRoom, ("tomosynthesis", "Yes"), ("targetFilter", "W/Rh, W/Ag")));
        Assert.Equal("2D; DBT", mammo.Values["fdaModes"]);
        Assert.Equal("W/Rh; W/Ag", mammo.Values["targetFilter"]);

        var ct = ReferenceModelSchema.Upgrade(Model(ModalityGroup.CT, Modalities.CT, ("kvSettings", "80 / 100 / 120")));
        Assert.Equal("80; 100; 120", ct.Values["kvSettings"]);

        var fluoro = ReferenceModelSchema.Upgrade(Model(ModalityGroup.Fluoroscopy, Modalities.FluoroCArm, ("kapMeter", "Yes")));
        Assert.Equal("Built-in chamber", fluoro.Values["kapMeter"]);

        var portable = ReferenceModelSchema.Upgrade(Model(ModalityGroup.XRay, Modalities.XRayPortable, ("generatorType", "Battery / capacitor")));
        Assert.Equal("Battery", portable.Values["powerSource"]);
        Assert.Contains("generatorType", portable.Replaced);
    }

    [Fact]
    public void Upgrade_never_overwrites_a_filled_field()
    {
        var up = ReferenceModelSchema.Upgrade(Model(ModalityGroup.XRay, Modalities.XRayRoom, ("dapMeter", "Yes"), ("kapMeter", "Calculated")));
        Assert.False(up.Values.ContainsKey("kapMeter"));
        Assert.Contains("dapMeter", up.Replaced);
    }

    [AvaloniaFact]
    public void Saving_an_older_model_drops_the_keys_it_replaced()
    {
        using var db = TestDatabase.Create();
        var model = Model(ModalityGroup.Mammography, Modalities.MammoRoom, ("tomosynthesis", "Yes"), ("focalSpots", "0.1 / 0.3"));
        ReferenceDataManager.AddReferenceModel(model);

        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.Mammography, ReferenceDataManager.GetReferenceModel(model.Id));
        var saved = editor.BuildModel();
        Assert.NotNull(saved);
        Assert.Equal("2D; DBT", saved!["fdaModes"]);
        Assert.Equal("0.1", saved["focalSpotSmall"]);
        Assert.Null(saved["tomosynthesis"]);
        Assert.Null(saved["focalSpots"]);
    }

    [AvaloniaFact]
    public void The_editor_follows_the_unit_type_and_keeps_typed_values()
    {
        using var db = TestDatabase.Create();
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.Mammography, null) { UnitType = Modalities.MammoRoom };
        Assert.DoesNotContain(editor.Sections.SelectMany(s => s.Fields), f => f.Field.Key == "maxLuminance");
        editor.Sections.SelectMany(s => s.Fields).Single(f => f.Field.Key == "maxKvp").Value = "39";

        editor.UnitType = Modalities.MammoMonitor;
        Assert.Contains(editor.Sections.SelectMany(s => s.Fields), f => f.Field.Key == "maxLuminance");

        editor.UnitType = Modalities.MammoRoom;
        Assert.Equal("39", editor.Sections.SelectMany(s => s.Fields).Single(f => f.Field.Key == "maxKvp").EffectiveValue);
        Assert.All(editor.MoreSections.SelectMany(s => s.Fields), f => Assert.Equal(ReferenceFieldTier.Optional, f.Field.Tier));
    }

    [Fact]
    public void List_and_link_editors_store_semicolon_text()
    {
        var modes = ReferenceModelSchema.FieldsFor(ModalityGroup.Mammography).Single(f => f.Key == "fdaModes");
        var chips = new ReferenceFieldEditor(modes, "2D");
        chips.ChoiceChips.Single(c => c.Text == "DBT").IsOn = true;
        Assert.Equal("2D; DBT", chips.EffectiveValue);

        var free = new ReferenceFieldEditor(ReferenceModelSchema.FieldsFor(ModalityGroup.CT).Single(f => f.Key == "kvSettings"), null) { NewItem = "80; 120" };
        free.AddItemCommand.Execute(null);
        Assert.Equal("80; 120", free.EffectiveValue);
        free.RemoveItemCommand.Execute(free.Items[0]);
        Assert.Equal("120", free.EffectiveValue);

        var link = ReferenceModelSchema.FieldsFor(ModalityGroup.Ultrasound).Single(f => f.Key == "transducers");
        var linked = new ReferenceFieldEditor(link, "uid-1; C5-1", new[] { new LinkOption("uid-1", "GE C1-6"), new LinkOption("uid-2", "GE L3-12") });
        Assert.Equal(new[] { "GE C1-6", "C5-1" }, linked.Items.Select(i => i.Text));
        Assert.True(linked.Items[1].IsUnresolved);
        linked.LinkToAdd = linked.LinkOptions.Single();
        Assert.Equal("uid-1; C5-1; uid-2", linked.EffectiveValue);
    }

    // ------------------------------------------------------------------ component catalogues (D117)

    private static ReferenceComponent Transducer(string model, params (string Key, string Value)[] values)
    {
        var c = new ReferenceComponent { Kind = ReferenceComponentKind.Transducer, Make = "GE", Model = model };
        foreach (var (key, value) in values) c.Values[key] = value;
        return c;
    }

    [Fact]
    public void Catalogue_entries_are_saved_audited_and_unique_per_kind()
    {
        using var db = TestDatabase.Create();
        var id = ReferenceComponents.AddComponent(Transducer("C1-6", ("arrayType", "Curved"), ("freqMax", "6")));
        var loaded = Assert.Single(ReferenceComponents.GetComponents(ReferenceComponentKind.Transducer));
        Assert.Equal("6", loaded["freqMax"]);
        Assert.False(string.IsNullOrWhiteSpace(loaded.Uid));
        Assert.Equal(loaded.Id, ReferenceComponents.GetComponentByUid(loaded.Uid)?.Id);
        Assert.Contains(AuditTrail.For("ReferenceComponent", id.ToString()), a => a.Action == AuditTrail.Created);

        Assert.Throws<InvalidOperationException>(() => ReferenceComponents.AddComponent(Transducer("c1-6")));
        ReferenceComponents.AddComponent(new ReferenceComponent { Kind = ReferenceComponentKind.Collimator, Make = "GE", Model = "C1-6" });   // other catalogue: fine
        Assert.Throws<ArgumentException>(() => ReferenceComponents.AddComponent(Transducer("L3-12", ("freqMax", "high"))));

        loaded["freqMin"] = "1";
        ReferenceComponents.UpdateComponent(loaded);
        Assert.Equal("1", ReferenceComponents.GetComponent(id)!["freqMin"]);
        Assert.Contains(AuditTrail.For("ReferenceComponent", id.ToString()), a => a.Field == "Value freqMin" && a.NewValue == "1");
    }

    [Fact]
    public void Fitted_components_belong_to_the_unit_and_block_deleting_their_entry()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var componentId = ReferenceComponents.AddComponent(Transducer("C1-6"));
        var fittedId = ReferenceComponents.Fit(unit.id!.Value, componentId, "SN-P1", "Probe 1");

        var fitted = Assert.Single(ReferenceComponents.GetFitted(unit.id!.Value));
        Assert.Equal("GE C1-6", fitted.Name);
        Assert.Equal("SN-P1", fitted.SerialNumber);
        Assert.Throws<InvalidOperationException>(() => ReferenceComponents.DeleteComponent(componentId));

        ReferenceComponents.UpdateFitted(fittedId, "SN-P2", null, "cracked lens");
        Assert.Equal("SN-P2", ReferenceComponents.GetFitted(unit.id!.Value).Single().SerialNumber);

        EquipmentManager.DeleteUnit(unit.id!.Value);
        Assert.Equal(0, Db.ScalarLong(Db.Open(), "SELECT COUNT(*) FROM UnitComponents"));
        ReferenceComponents.DeleteComponent(componentId);
        Assert.Empty(ReferenceComponents.GetComponents());
    }

    [Fact]
    public void Each_catalogue_belongs_to_one_resources_tab()
    {
        Assert.Equal(ReferenceComponentKind.XrayDetector, ReferenceComponents.KindForGroup(ModalityGroup.XRay));
        Assert.Equal(ReferenceComponentKind.Transducer, ReferenceComponents.KindForGroup(ModalityGroup.Ultrasound));
        Assert.Equal(ReferenceComponentKind.Collimator, ReferenceComponents.KindForGroup(ModalityGroup.NuclearMedicine));
        Assert.Null(ReferenceComponents.KindForGroup(ModalityGroup.CT));
    }
}
