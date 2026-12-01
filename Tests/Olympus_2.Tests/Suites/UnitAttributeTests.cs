using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Suites;

/// <summary>
/// Unit attributes and conditions (Stage B spec §5): the values read from a unit and its reference model, conditions in
/// <see cref="SuiteResolver"/>, the snapshot taken in <see cref="ReleaseManager.ResolveFor(int?, Units)"/> and re-resolving
/// from it, and Review Focus 2 (a unit with no make, no model and no linked reference model).
/// </summary>
public sealed class UnitAttributeTests : IDisposable
{
    private readonly TestDatabase _db;
    private int _counter;

    public UnitAttributeTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        SuiteSeeder.ResetState();
        _db.Dispose();
    }

    // ------------------------------------------------------------------ helpers

    private static ReferenceModel XRayModel(params (string Key, string Value)[] values)
    {
        var model = new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Acme", Model = "X1" };
        foreach (var (key, value) in values) model.Values[key] = value;
        return model;
    }

    private static ReferenceModel CtModel(string make, string model, params (string Key, string Value)[] values)
    {
        var reference = new ReferenceModel { Modality = ModalityGroup.CT, Make = make, Model = model };
        foreach (var (key, value) in values) reference.Values[key] = value;
        return reference;
    }

    private static Units XRayUnit() => new() { Modality = Modalities.XRayRoom, Make = "Acme", Model = "X1", SerialNumber = "SN-1" };

    private static IReadOnlyDictionary<string, UnitAttributeValue> Attributes(params (string Key, string Label, FormulaValue? Value)[] items) =>
        items.ToDictionary(i => i.Key, i => new UnitAttributeValue(i.Label, i.Value), StringComparer.Ordinal);

    private static SuiteTest Test(string id, string name, string? when = null, string? formula = "1") =>
        new() { Id = id, Name = name, Section = "General", Kind = SuiteTest.Numeric, Formula = formula, When = when };

    private static SuiteDefinition Definition(params SuiteTest[] tests)
    {
        var definition = new SuiteDefinition();
        definition.Tests.AddRange(tests);
        return definition;
    }

    private static string?[] Ids(ResolvedSuite suite) => suite.Tests.Select(t => t.Test.Id).ToArray();

    private int NewVersion(SuiteDefinition definition)
    {
        var text = definition.ToJson();
        var version = new SuiteVersion
        {
            SuiteId = SuiteManager.GetSuiteByModality("CT")!.Id, State = SuiteStates.Published, VersionNumber = 100 + ++_counter, Definition = text,
            SchemaVersion = SuiteDefinition.CurrentSchemaVersion, ContentHash = SuiteJson.ComputeHash(SuiteJson.CanonicalOfStored(text)),
            CreatedDate = DateTime.UtcNow, PublishedDate = DateTime.UtcNow
        };
        using var c = _db.Open();
        using var t = c.BeginTransaction();
        var id = SuiteManager.InsertVersion(t, version);
        t.Commit();
        return id;
    }

    /// <summary>Makes a published release whose CT suite version is this definition the practice default; returns the version id.</summary>
    private int ReleaseCt(SuiteDefinition definition)
    {
        var versionId = NewVersion(definition);
        var draft = ReleaseManager.CreateDraftRelease("Conditions " + ++_counter, null, null);
        ReleaseManager.SaveDraftRelease(draft.Id, draft.Name, draft.Notes, draft.ReportTemplate,
            new[] { new ReleaseItem { Modality = "CT", SuiteVersionId = versionId } });
        Assert.True(ReleaseManager.PublishRelease(draft.Id).Published);
        Assert.True(ReleaseManager.SetPracticeDefault(draft.Id, acknowledgedGaps: true).Changed);
        return versionId;
    }

    private static SuiteDefinition ConditionalCt() => Definition(
        Test("kvp", "Max kV", formula: "{unit.maxKvp}"),
        Test("hvl", "HVL", when: "{unit.maxKvp} >= 100"),
        Test("always", "Always"));

    // ------------------------------------------------------------------ the values

    [Fact]
    public void Values_have_the_kind_of_their_reference_field()
    {
        var model = XRayModel(("maxKvp", "150"), ("generatorType", "High frequency"), ("dapMeter", "Yes"),
            ("focalSpots", "0.6 / 1.2"), ("pixelPitch", "abc"));
        var values = UnitAttributeReader.ValuesFor(XRayUnit(), model);

        Assert.Equal(150, values["maxKvp"].Value!.Value.Number);
        Assert.True(values["maxKvp"].Value!.Value.IsNumber);
        Assert.Equal("High frequency", values["generatorType"].Value!.Value.Text);
        Assert.True(values["dapMeter"].Value!.Value.IsBoolean);
        Assert.True(values["dapMeter"].Value!.Value.Boolean);
        Assert.Equal("0.6 / 1.2", values["focalSpots"].Value!.Value.Text);
        Assert.Null(values["pixelPitch"].Value);
        Assert.Null(values["powerKw"].Value);
        Assert.Equal("Max tube potential", values["maxKvp"].Label);
        Assert.Equal("Pixel pitch", values["pixelPitch"].Label);
    }

    [Fact]
    public void The_manufacture_date_is_a_yyyymmdd_number_and_blank_when_unknown()
    {
        var unit = XRayUnit();
        Assert.Null(UnitAttributeReader.ValuesFor(unit, null)["manufactureDate"].Value);

        unit.ManufactureDate = new DateTime(2006, 6, 10);
        var value = UnitAttributeReader.ValuesFor(unit, null)["manufactureDate"].Value!.Value;
        Assert.True(value.IsNumber);
        Assert.Equal(20060610, value.Number);
        Assert.Equal(UnitAttributeKind.Number, UnitAttributeReader.KeysFor(Modalities.XRayRoom)["manufactureDate"].Kind);
        Assert.Equal("Manufacture date", UnitAttributeReader.KeysFor(Modalities.CT)["manufactureDate"].Label);
    }

    [Fact]
    public void The_manufacture_date_is_stored_and_older_databases_get_the_column()
    {
        var (site, _) = _db.AddSiteAndUnit("Date site", "MD-0");
        var unit = new Units { SiteID = site.SiteID, Modality = Modalities.XRayRoom, Make = "Acme", Model = "X1", SerialNumber = "MD-1",
            ManufactureDate = new DateTime(2005, 3, 1, 15, 30, 0) };
        Assert.True(EquipmentManager.AddUnit(unit));
        Assert.Equal(new DateTime(2005, 3, 1), EquipmentManager.GetUnit(unit.id!.Value)!.ManufactureDate);

        unit.ManufactureDate = null;
        EquipmentManager.EditUnit(unit);
        Assert.Null(EquipmentManager.GetUnit(unit.id!.Value)!.ManufactureDate);

        using (var c = _db.Open()) Olympus_2.Tests.TestSupport.TestSchema.Alter(c, "ALTER TABLE Units DROP COLUMN ManufactureDate");
        DatabaseSchema.EnsureCreated();
        using (var c = _db.Open()) Assert.True(Db.HasColumn(c, "Units", "ManufactureDate"));
        Assert.Null(EquipmentManager.GetUnit(unit.id!.Value)!.ManufactureDate);
    }

    [Fact]
    public void Yes_no_no_is_false_and_anything_else_is_missing()
    {
        var no = UnitAttributeReader.ValuesFor(XRayUnit(), XRayModel(("dapMeter", "No")));
        Assert.False(no["dapMeter"].Value!.Value.Boolean);
        Assert.True(no["dapMeter"].Value!.Value.IsBoolean);
        Assert.Null(UnitAttributeReader.ValuesFor(XRayUnit(), XRayModel(("dapMeter", "maybe")))["dapMeter"].Value);
    }

    [Fact]
    public void Make_model_and_serial_come_from_the_unit_record()
    {
        var values = UnitAttributeReader.ValuesFor(XRayUnit(), null);
        Assert.Equal("Acme", values["make"].Value!.Value.Text);
        Assert.Equal("X1", values["model"].Value!.Value.Text);
        Assert.Equal("SN-1", values["serial"].Value!.Value.Text);
        Assert.Equal("Serial number", values["serial"].Label);

        var blank = UnitAttributeReader.ValuesFor(new Units { Modality = Modalities.XRayRoom, Make = "  " }, null);
        Assert.Null(blank["make"].Value);
        Assert.Null(blank["model"].Value);
        Assert.Null(blank["serial"].Value);
    }

    [Fact]
    public void No_linked_reference_model_leaves_every_reference_key_without_a_value()
    {
        var unit = XRayUnit();
        var values = UnitAttributeReader.ValuesFor(unit, null);
        // Link fields are not unit attributes; fields for other unit types (Portable) are not shown for a room.
        foreach (var field in ReferenceModelSchema.FieldsFor(ModalityGroup.XRay, unit.Modality).Where(f => f.Kind != ReferenceFieldKind.Link))
        {
            Assert.True(values.ContainsKey(field.Key));
            Assert.Null(values[field.Key].Value);
        }
    }

    [Fact]
    public void Numbers_parse_invariantly_under_de_DE()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var point = UnitAttributeReader.ValuesFor(XRayUnit(), XRayModel(("maxKvp", "1.5")));
            Assert.Equal(1.5, point["maxKvp"].Value!.Value.Number);

            var comma = UnitAttributeReader.ValuesFor(XRayUnit(), XRayModel(("maxKvp", "1,5")));
            Assert.Null(comma["maxKvp"].Value);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void Keys_of_a_modality_have_labels_and_kinds()
    {
        var keys = UnitAttributeReader.KeysFor(Modalities.XRayRoom);
        Assert.Equal(UnitAttributeKind.Text, keys["make"].Kind);
        Assert.Equal(UnitAttributeKind.Number, keys["maxKvp"].Kind);
        Assert.Equal("Max tube potential", keys["maxKvp"].Label);
        Assert.Equal(UnitAttributeKind.Text, keys["generatorType"].Kind);
        Assert.Equal(UnitAttributeKind.Boolean, keys["dapMeter"].Kind);
        Assert.False(UnitAttributeReader.KeysFor("CT").ContainsKey("dapMeter"));
        Assert.True(UnitAttributeReader.KeysFor(null).ContainsKey("serial"));
    }

    // ------------------------------------------------------------------ used keys and the snapshot

    [Fact]
    public void UsedKeys_finds_formulas_limits_conditions_and_override_layers()
    {
        var limited = Test("a", "A", formula: "{unit.maxKvp} * 2");
        limited.Limits = new SuiteLimits { Min = "{unit.powerKw}", Max = "{unit.maxMa}", Pass = "{result} < {unit.pixelPitch}" };
        var definition = Definition(limited, Test("b", "B", when: "{unit.make} = \"Acme\""), Test("c", "C"));
        var layer = new OverrideLayer { Make = "Acme" };
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Add, Test = Test("d", "D", formula: "{unit.tubeModel}") });
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Patch, Id = "c", Set = new JsonObject { ["formula"] = "{unit.focalSpots}", ["limits"] = new JsonObject { ["max"] = "{unit.anodeHeat}" } } });
        definition.Overrides.Add(layer);

        Assert.Equal(new[] { "anodeHeat", "focalSpots", "make", "maxKvp", "maxMa", "pixelPitch", "powerKw", "tubeModel" },
            UnitAttributeReader.UsedKeys(definition).ToArray());
        Assert.Empty(UnitAttributeReader.UsedKeys(Definition(Test("x", "X"))));
    }

    [Fact]
    public void Snapshot_holds_only_the_used_keys()
    {
        var values = UnitAttributeReader.ValuesFor(XRayUnit(), XRayModel(("maxKvp", "150"), ("generatorType", "Three-phase"), ("dapMeter", "Yes")));
        var json = UnitAttributeReader.ToSnapshot(values, new[] { "maxKvp", "dapMeter", "powerKw", "generatorType" })!;

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(new[] { "dapMeter", "generatorType", "maxKvp", "powerKw" }, root.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.Equal(150, root.GetProperty("maxKvp").GetDouble());
        Assert.Equal(JsonValueKind.True, root.GetProperty("dapMeter").ValueKind);
        Assert.Equal("Three-phase", root.GetProperty("generatorType").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("powerKw").ValueKind);
        Assert.DoesNotContain("make", json);
        Assert.Null(UnitAttributeReader.ToSnapshot(values, Array.Empty<string>()));
    }

    [Fact]
    public void A_snapshot_reads_back_with_labels_and_missing_values()
    {
        var values = UnitAttributeReader.ValuesFor(XRayUnit(), XRayModel(("maxKvp", "150"), ("dapMeter", "No"), ("generatorType", "CR")));
        var json = UnitAttributeReader.ToSnapshot(values, new[] { "maxKvp", "dapMeter", "generatorType", "powerKw" });
        var back = UnitAttributeReader.FromSnapshot(json, Modalities.XRayRoom);

        Assert.Equal(4, back.Count);
        Assert.Equal(150, back["maxKvp"].Value!.Value.Number);
        Assert.Equal("Max tube potential", back["maxKvp"].Label);
        Assert.False(back["dapMeter"].Value!.Value.Boolean);
        Assert.True(back["dapMeter"].Value!.Value.IsBoolean);
        Assert.Equal("CR", back["generatorType"].Value!.Value.Text);
        Assert.Null(back["powerKw"].Value);
        Assert.Equal("Max generator power", back["powerKw"].Label);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    public void A_missing_or_unreadable_snapshot_is_an_empty_set(string? json) =>
        Assert.Empty(UnitAttributeReader.FromSnapshot(json, "CT"));

    // ------------------------------------------------------------------ conditions in the resolver

    [Fact]
    public void A_true_condition_keeps_the_test()
    {
        var resolved = SuiteResolver.Resolve(ConditionalCt(), null, null,
            Attributes(("maxKvp", "Max tube potential", FormulaValue.Of(120.0))));
        Assert.Equal(new[] { "kvp", "hvl", "always" }, Ids(resolved));
        Assert.Empty(resolved.Notices);
        Assert.Empty(resolved.LeftOutIds);
    }

    [Fact]
    public void A_false_condition_leaves_the_test_out_and_says_which()
    {
        var resolved = SuiteResolver.Resolve(ConditionalCt(), null, null,
            Attributes(("maxKvp", "Max tube potential", FormulaValue.Of(80.0))));
        Assert.Equal(new[] { "kvp", "always" }, Ids(resolved));
        Assert.Equal(new[] { "hvl" }, resolved.LeftOutIds.ToArray());
        Assert.Empty(resolved.Notices);
    }

    [Fact]
    public void A_missing_value_keeps_the_test_with_the_exact_notice()
    {
        var resolved = SuiteResolver.Resolve(ConditionalCt(), null, null,
            Attributes(("maxKvp", "Max tube potential", null)));
        Assert.Equal(new[] { "kvp", "hvl", "always" }, Ids(resolved));
        Assert.Equal("'HVL' was included because this unit has no value for 'Max tube potential'.", Assert.Single(resolved.Notices));
        Assert.Empty(resolved.LeftOutIds);
    }

    [Fact]
    public void No_attributes_at_all_keeps_the_test_with_the_notice()
    {
        var resolved = SuiteResolver.Resolve(ConditionalCt(), null, null, null);
        Assert.Equal(new[] { "kvp", "hvl", "always" }, Ids(resolved));
        Assert.Equal("'HVL' was included because this unit has no value for 'Max tube potential'.", Assert.Single(resolved.Notices));

        var threeArguments = SuiteResolver.Resolve(ConditionalCt(), null, null);
        Assert.Equal(Ids(resolved), Ids(threeArguments));
    }

    [Fact]
    public void A_text_condition_compares_case_insensitively()
    {
        var definition = Definition(Test("only", "Only Acme", when: "{unit.make} = \"ACME\""), Test("other", "Not Acme", when: "{unit.make} != \"acme\""));
        var resolved = SuiteResolver.Resolve(definition, null, null, Attributes(("make", "Make", FormulaValue.Of("Acme"))));
        Assert.Equal(new[] { "only" }, Ids(resolved));
        Assert.Equal(new[] { "other" }, resolved.LeftOutIds.ToArray());
    }

    [Fact]
    public void A_condition_may_use_a_suite_constant()
    {
        var definition = Definition(Test("t", "T", when: "{unit.maxKvp} >= {const.floor}"));
        definition.Constants.Add(new SuiteConstant { Id = "floor", Value = 100 });
        Assert.Empty(SuiteResolver.Resolve(definition, null, null, Attributes(("maxKvp", "Max tube potential", FormulaValue.Of(90.0)))).Tests);
        Assert.Single(SuiteResolver.Resolve(definition, null, null, Attributes(("maxKvp", "Max tube potential", FormulaValue.Of(100.0)))).Tests);
    }

    [Fact]
    public void Another_problem_in_a_condition_keeps_the_test_with_a_notice_and_never_throws()
    {
        var definition = Definition(Test("bad", "Broken", when: "{unit.maxKvp} >"), Test("number", "Not true or false", when: "{unit.maxKvp} + 1"));
        var resolved = SuiteResolver.Resolve(definition, null, null, Attributes(("maxKvp", "Max tube potential", FormulaValue.Of(100.0))));
        Assert.Equal(new[] { "bad", "number" }, Ids(resolved));
        Assert.Equal(2, resolved.Notices.Count);
        Assert.StartsWith("'Broken' was included because its condition could not be evaluated", resolved.Notices[0]);
        Assert.StartsWith("'Not true or false' was included because its condition could not be evaluated", resolved.Notices[1]);
        Assert.Empty(resolved.LeftOutIds);
    }

    [Fact]
    public void Conditions_apply_after_the_override_layers()
    {
        var definition = Definition(Test("a", "A"));
        var layer = new OverrideLayer { Make = "Acme" };
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Add, Test = Test("added", "Added", when: "{unit.maxKvp} > 200") });
        layer.Ops.Add(new OverrideOp { Op = OverrideOp.Patch, Id = "a", Set = new JsonObject { ["when"] = "{unit.maxKvp} > 200" } });
        definition.Overrides.Add(layer);
        var attributes = Attributes(("maxKvp", "Max tube potential", FormulaValue.Of(100.0)));

        Assert.Equal(new[] { "a" }, Ids(SuiteResolver.Resolve(definition, "Other", null, attributes)));
        var acme = SuiteResolver.Resolve(definition, "Acme", null, attributes);
        Assert.Empty(acme.Tests);
        Assert.Equal(new[] { "a", "added" }, acme.LeftOutIds.OrderBy(i => i, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void A_test_that_reads_a_left_out_test_is_Not_performed_with_E311()
    {
        var definition = Definition(Test("hvl", "HVL", when: "{unit.maxKvp} >= 100"), Test("filtration", "Filtration", formula: "{test.hvl.result} * 2"));
        var attributes = Attributes(("maxKvp", "Max tube potential", FormulaValue.Of(80.0)));
        var resolved = SuiteResolver.Resolve(definition, null, null, attributes);

        var results = SuiteTestEvaluator.EvaluateSuite(resolved.TestList, resolved.Constants.ToList(),
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(), null, attributes, resolved.LeftOutIds);
        var filtration = Assert.Single(results);
        Assert.Equal(TestStatus.NotPerformed, filtration.Evaluation.Status);
        Assert.Equal("E311", filtration.Error!.Code);
    }

    // ------------------------------------------------------------------ Review Focus 2 and the assignment

    [Fact]
    public void A_unit_with_no_make_model_or_reference_model_gets_the_base_suite_with_a_notice_and_E310()
    {
        ReleaseCt(ConditionalCt());
        var unit = new Units { Modality = "CT" };

        var result = ReleaseManager.ResolveFor((int?)null, unit);
        var assignment = Assert.IsType<SuiteAssignment>(result.Assignment);
        var resolved = assignment.Resolved!;

        Assert.Equal("base", resolved.Scope);
        Assert.Null(assignment.OverrideMake);
        Assert.Null(assignment.OverrideModel);
        Assert.Equal(new[] { "kvp", "hvl", "always" }, Ids(resolved));
        Assert.Equal("'HVL' was included because this unit has no value for 'Max tube potential'.", assignment.Notice);
        Assert.Equal(assignment.Notice, result.Notice);

        var attributes = UnitAttributeReader.ValuesFor(unit);
        var results = SuiteTestEvaluator.EvaluateSuite(resolved.TestList, resolved.Constants.ToList(),
            new Dictionary<string, IReadOnlyDictionary<string, string?>>(), null, attributes, resolved.LeftOutIds);
        var kvp = results.Single(r => r.TestId == "kvp");
        Assert.Equal(TestStatus.Incomplete, kvp.Evaluation.Status);
        Assert.Equal("E310", kvp.Error!.Code);
        Assert.Contains("Max tube potential", kvp.Error.Message);
    }

    [Fact]
    public void The_assignment_notice_follows_a_pin_notice_one_line_each()
    {
        ReleaseCt(ConditionalCt());
        var user = UserManager.AddUser(new User { Username = "pinner", FirstName = "F", LastName = "L", AccessLevel = AccessLevels.Physicist }, "first-pass");
        var pinned = ReleaseManager.CreateDraftRelease("Pinned and retired", null, null);
        ReleaseManager.SaveDraftRelease(pinned.Id, pinned.Name, null, pinned.ReportTemplate,
            new[] { new ReleaseItem { Modality = "CT", SuiteVersionId = NewVersion(Definition(Test("x", "X"))) } });
        Assert.True(ReleaseManager.PublishRelease(pinned.Id).Published);
        ReleaseManager.SetPin(user, pinned.Id);
        ReleaseManager.RetireRelease(pinned.Id, confirmedPinnedUsers: true);

        var assignment = ReleaseManager.ResolveFor(user, new Units { Modality = "CT" }).Assignment!;
        var lines = assignment.Notice!.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("Your pinned release 'Pinned and retired' was retired", lines[0]);
        Assert.Equal("'HVL' was included because this unit has no value for 'Max tube potential'.", lines[1]);
    }

    [Fact]
    public void ResolveFor_takes_a_snapshot_of_only_the_used_keys()
    {
        var definition = Definition(Test("kvp", "Max kV", formula: "{unit.maxKvp}"), Test("rows", "Rows", when: "{unit.detectorRows} > 16"));
        ReleaseCt(definition);
        var referenceId = ReferenceDataManager.AddReferenceModel(CtModel("Acme", "CT1", ("maxKvp", "140"), ("detectorRows", "64"), ("powerKw", "80")));
        var unit = new Units { Modality = "CT", Make = "Acme", Model = "CT1", ReferenceModelID = referenceId };

        var assignment = ReleaseManager.ResolveFor((int?)null, unit).Assignment!;
        using var document = JsonDocument.Parse(assignment.UnitAttributes!);
        Assert.Equal(new[] { "detectorRows", "maxKvp" }, document.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.Equal(140, document.RootElement.GetProperty("maxKvp").GetDouble());
        Assert.Equal(64, document.RootElement.GetProperty("detectorRows").GetDouble());
        Assert.Null(assignment.Notice);
    }

    [Fact]
    public void A_suite_that_uses_no_unit_attribute_has_no_snapshot()
    {
        ReleaseCt(Definition(Test("a", "A")));
        var assignment = ReleaseManager.ResolveFor((int?)null, new Units { Modality = "CT" }).Assignment!;
        Assert.Null(assignment.UnitAttributes);
        Assert.Null(assignment.Notice);
    }

    [Fact]
    public void Re_resolving_from_the_snapshot_gives_the_same_tests_after_the_reference_model_changes()
    {
        var versionId = ReleaseCt(ConditionalCt());
        var referenceId = ReferenceDataManager.AddReferenceModel(CtModel("Acme", "CT2", ("maxKvp", "140")));
        var unit = new Units { Modality = "CT", Make = "Acme", Model = "CT2", ReferenceModelID = referenceId };

        var first = ReleaseManager.ResolveFor((int?)null, unit).Assignment!;
        Assert.Equal(new[] { "kvp", "hvl", "always" }, Ids(first.Resolved!));

        var changed = ReferenceDataManager.GetReferenceModel(referenceId)!;
        changed["maxKvp"] = "80";
        ReferenceDataManager.UpdateReferenceModel(changed);

        var now = ReleaseManager.ResolveFor((int?)null, unit).Assignment!;
        Assert.Equal(new[] { "kvp", "always" }, Ids(now.Resolved!));

        var session = new TestSession
        {
            SuiteVersionId = versionId, ReleaseId = first.Release!.Id, UnitType = "CT", OverrideMake = first.OverrideMake,
            OverrideModel = first.OverrideModel, UnitAttributes = first.UnitAttributes
        };
        var reopened = ReleaseManager.AssignmentFor(session)!;
        Assert.Equal(Ids(first.Resolved!), Ids(reopened.Resolved!));
        Assert.Equal(first.UnitAttributes, reopened.UnitAttributes);
        Assert.Null(reopened.Notice);
    }

    [Fact]
    public void A_stored_snapshot_with_a_missing_value_keeps_the_test_and_says_why_on_every_reopen()
    {
        var versionId = ReleaseCt(ConditionalCt());
        var unit = new Units { Modality = "CT" };
        var first = ReleaseManager.ResolveFor((int?)null, unit).Assignment!;
        Assert.Contains("\"maxKvp\":null", first.UnitAttributes);

        var session = new TestSession { SuiteVersionId = versionId, UnitType = "CT", UnitAttributes = first.UnitAttributes };
        var reopened = ReleaseManager.AssignmentFor(session)!;
        Assert.Equal(new[] { "kvp", "hvl", "always" }, Ids(reopened.Resolved!));
        Assert.Equal("'HVL' was included because this unit has no value for 'Max tube potential'.", reopened.Notice);
    }
}
