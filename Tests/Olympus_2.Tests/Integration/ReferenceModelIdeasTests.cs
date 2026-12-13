using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Documents;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The reference model ideas: field source pills and the per-field source menu (RES.05), Set Field with one-step Undo (RES.07),
/// Find Duplicates and Merge (RES.08), Suggest from Our Results (RES.12) and the software matrix (RES.13).
/// </summary>
public class ReferenceModelIdeasTests
{
    private static int AddModel(string make, string model, params (string Key, string Value)[] values)
    {
        var m = new ReferenceModel { Modality = ModalityGroup.CT, Make = make, Model = model, UnitType = Modalities.CT };
        foreach (var (key, value) in values) m[key] = value;
        return ReferenceDataManager.AddReferenceModel(m);
    }

    // ------------------------------------------------------------- RES.05

    [Fact]
    public void A_source_pill_shows_the_recorded_source_unconfirmed_or_typed()
    {
        var page = new FieldSource(FieldSourceKind.Document, "72", Page: 4, Note: "Spec sheet", By: "Dr Ray", On: "2026-12-01");
        Assert.Equal("Spec sheet p. 4", FieldSourcePill.For(page, "72", "72")!.Label);
        Assert.Contains("confirmed by Dr Ray on 2026-12-01", FieldSourcePill.For(page, "72", "72")!.Tip);
        Assert.Equal(ReferenceFieldSources.UnconfirmedLabel, FieldSourcePill.For(null, "140", "140")!.Label);
        Assert.Equal(ReferenceFieldSources.UnconfirmedLabel, FieldSourcePill.For(page, "70", "70")!.Label);   // recorded for another value
        Assert.Equal("Typed", FieldSourcePill.For(null, "140", "150")!.Label);
        Assert.Null(FieldSourcePill.For(page, "72", " "));
    }

    [AvaloniaFact]
    public void The_field_menu_records_a_source_that_is_saved_with_the_model()
    {
        using var db = TestDatabase.Create();
        var id = AddModel("Siemens", "go.Top", ("maxMa", "800"));
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, ReferenceDataManager.GetReferenceModel(id));
        var field = editor.Sections.SelectMany(s => s.Fields).Single(f => f.Field.Key == "maxMa");
        Assert.Equal("Typed", field.SourcePill!.Label);   // AddReferenceModel stamped it

        field.MarkFromDicomCommand.Execute(null);
        Assert.Equal("From DICOM", field.SourcePill!.Label);
        field.Value = "900";
        Assert.Equal("Typed", field.SourcePill!.Label);
        field.Value = "800";

        var model = editor.BuildModel()!;
        ReferenceDataManager.UpdateReferenceModel(model);
        Assert.Equal(FieldSourceKind.Dicom, ReferenceDataManager.GetReferenceModel(id)!.Sources["maxMa"]!.Kind);
    }

    [Fact]
    public void Saved_values_show_their_source_in_the_details_and_unconfirmed_on_the_card()
    {
        var model = new ReferenceModel { Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution", UnitType = Modalities.CT };
        model["maxMa"] = "800";
        model["bore"] = "80";
        model.Sources.Set("maxMa", new FieldSource(FieldSourceKind.Dicom, "800"));

        var rows = ModalityResourcesViewModel.BuildSections(model, showSources: true).SelectMany(s => s.Rows).ToList();
        Assert.Equal("From DICOM", rows.Single(r => r.Label.StartsWith("Max tube current")).Source!.Label);
        Assert.Equal(ReferenceFieldSources.UnconfirmedLabel, rows.Single(r => r.Label.StartsWith("Gantry aperture")).Source!.Label);
        Assert.All(ModalityResourcesViewModel.BuildSections(model).SelectMany(s => s.Rows), r => Assert.Null(r.Source));

        var card = ModelCard.For(model, 0, ReportLetterhead.None, DateTime.Now);
        Assert.Equal(ReferenceFieldSources.UnconfirmedLabel, card.Lines.Single(l => l.Label.StartsWith("Gantry aperture")).Source);
    }

    // ------------------------------------------------------------- RES.07

    [Fact]
    public void Set_field_writes_every_model_as_typed_and_undo_puts_values_and_sources_back()
    {
        using var db = TestDatabase.Create();
        var a = AddModel("Siemens", "A", ("bore", "70"));
        var b = AddModel("Siemens", "B");
        var model = ReferenceDataManager.GetReferenceModel(a)!;
        model.Sources.Set("bore", new FieldSource(FieldSourceKind.Document, "70", Page: 2, Note: "Spec sheet"));
        ReferenceDataManager.UpdateReferenceModel(model);

        var edit = new BulkEdit<int>("Set Gantry aperture", before => ReferenceDataManager.RestoreModelsField("bore", before));
        Assert.Equal(2, ReferenceDataManager.SetModelsField([a, b], "bore", "78", edit.Before));
        Assert.All(new[] { a, b }, id =>
        {
            var saved = ReferenceDataManager.GetReferenceModel(id)!;
            Assert.Equal("78", saved["bore"]);
            Assert.Equal(FieldSourceKind.Typed, saved.Sources.CurrentFor("bore", "78")!.Kind);
        });
        Assert.Contains(AuditTrail.For("ReferenceModel", b.ToString()), e => e.Field == "Value bore" && e.NewValue == "78");
        Assert.Equal(0, ReferenceDataManager.SetModelsField([a], "bore", "78", new Dictionary<int, string?>()));   // already that value

        Assert.True(edit.ToUndo("Set Gantry aperture").Undo());
        var restoredA = ReferenceDataManager.GetReferenceModel(a)!;
        Assert.Equal("70", restoredA["bore"]);
        Assert.Equal(FieldSourceKind.Document, restoredA.Sources.CurrentFor("bore", "70")!.Kind);
        Assert.Null(ReferenceDataManager.GetReferenceModel(b)!["bore"]);
    }

    // ------------------------------------------------------------- RES.08

    [Fact]
    public void Duplicates_are_models_of_one_brand_whose_names_differ_only_by_spelling()
    {
        var models = new[]
        {
            new ReferenceModel { Id = 1, Modality = ModalityGroup.CT, Make = "GE HealthCare", Model = "Revolution EVO" },
            new ReferenceModel { Id = 2, Modality = ModalityGroup.CT, Make = "GE Medical Systems", Model = "Revolution-Evo" },
            new ReferenceModel { Id = 3, Modality = ModalityGroup.CT, Make = "GE", Model = "Revolution Apex" },
            new ReferenceModel { Id = 4, Modality = ModalityGroup.CT, Make = "Siemens", Model = "Revolution EVO" }
        };
        var group = Assert.Single(ReferenceModelDuplicates.Find(models, m => m.Id == 2 ? 3 : 0));
        Assert.Equal(new int?[] { 2, 1 }, group.Select(m => m.Id));   // the one most units use is kept first
    }

    [Fact]
    public void Merging_moves_units_versions_and_values_to_the_kept_entry_in_one_step()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var kept = AddModel("GE HealthCare", "Revolution EVO", ("bore", "70"));
        var merged = AddModel("GE Medical Systems", "Revolution-Evo", ("bore", "72"), ("maxMa", "600"));
        var mergedModel = ReferenceDataManager.GetReferenceModel(merged)!;
        mergedModel.Notes = "Seen at the north site.";
        ReferenceDataManager.UpdateReferenceModel(mergedModel);
        Db.Execute($"UPDATE Units SET ReferenceModelID = {merged} WHERE ID = {unit.id}");
        ReferenceSoftwareVersions.Add(kept, "21.0", null, null);
        ReferenceSoftwareVersions.Add(merged, "21.0", null, "same version");
        ReferenceSoftwareVersions.Add(merged, "22.1", new DateTime(2026, 3, 1), "new recon");

        var result = ReferenceDataManager.MergeModels(kept, [merged]);

        Assert.Equal(new ModelMergeResult(1, 1, 1, 0), result);
        Assert.Null(ReferenceDataManager.GetReferenceModel(merged));
        var after = ReferenceDataManager.GetReferenceModel(kept)!;
        Assert.Equal("70", after["bore"]);          // the kept entry's value stays
        Assert.Equal("600", after["maxMa"]);        // an empty field takes the merged value
        Assert.Equal("Seen at the north site.", after.Notes);
        Assert.Equal(kept, Db.Query($"SELECT ReferenceModelID FROM Units WHERE ID = {unit.id}", r => r.GetInt32(0)).Single());
        Assert.Equal(new[] { "22.1", "21.0" }, ReferenceSoftwareVersions.For(kept).Select(v => v.Version));
        Assert.Contains(AuditTrail.For("ReferenceModel", merged.ToString()), e => e.Field == ReferenceDataManager.MergedIntoField);
        Assert.Contains(AuditTrail.For("Unit", unit.id!.Value.ToString()), e => e.Field == "ReferenceModel");
    }

    // ------------------------------------------------------------- RES.12

    private static ResultPoint Point(int unit, string name, double value, string unitOfMeasure = "mm") =>
        new(unit, unit, DateTime.Today, "t", name, null, null, value, unitOfMeasure, 1, TestStatus.Pass, null, null);

    [Fact]
    public void Suggestions_take_the_median_of_matching_results_for_empty_fields_only()
    {
        var fields = ReferenceModelSchema.FieldsFor(ModalityGroup.NuclearMedicine, Modalities.NMGammaCamera);
        var points = new[]
        {
            Point(1, "Intrinsic spatial resolution (FWHM)", 3.4), Point(1, "Intrinsic spatial resolution (FWHM)", 3.8),
            Point(2, "Intrinsic spatial resolution (FWHM)", 3.6),
            Point(2, "Integral uniformity UFOV", 2.1, "%"),
            Point(3, "Extrinsic resolution", 9.0)                         // another test: never used
        };
        var filled = new Dictionary<string, string?> { ["uniformityUfov"] = "2.5" };   // filled: no suggestion

        var suggestion = Assert.Single(ReferenceSpecSuggestions.Suggest(fields, filled, points));
        Assert.Equal("intrinsicResolution", suggestion.Key);
        Assert.Equal("3.6", suggestion.Value);
        Assert.Equal((3, 2, 3.4, 3.8), (suggestion.Results, suggestion.Units, suggestion.Min, suggestion.Max));
        Assert.Equal(2.5, ReferenceSpecSuggestions.Median([2, 3]));
    }

    [AvaloniaFact]
    public void An_accepted_suggestion_is_saved_from_our_results()
    {
        using var db = TestDatabase.Create();
        var editor = new ReferenceModelEditorViewModel(new DialogManager(), ModalityGroup.CT, null) { Make = "GE", Model = "Revolution" };
        var row = new ResultSuggestionRow(new SpecSuggestion("ctdiHead", "CTDIw head", "17.2", "mGy", 4, 2, 16.8, 17.9),
            new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }), new CommunityToolkit.Mvvm.Input.RelayCommand(() => { }));
        editor.AcceptSuggestion(row);

        var model = editor.BuildModel()!;
        Assert.Equal("17.2", model["ctdiHead"]);
        Assert.Equal(FieldSourceKind.Results, model.Sources["ctdiHead"]!.Kind);
        Assert.Equal("From our results", editor.Sections.Concat(editor.MoreSections).SelectMany(s => s.Fields)
            .Single(f => f.Field.Key == "ctdiHead").SourcePill!.Label);
    }

    // ------------------------------------------------------------- RES.13

    [Fact]
    public void The_software_matrix_lists_known_versions_and_versions_seen_only_on_units()
    {
        using var db = TestDatabase.Create();
        var (_, first) = db.AddSiteAndUnit();
        var (_, second) = db.AddSiteAndUnit("Second Hospital", "SN-2");
        var id = AddModel("Siemens", "go.Top");
        Db.Execute($"UPDATE Units SET ReferenceModelID = {id}, SoftwareVersion = 'VA30' WHERE ID = {first.id}");
        Db.Execute($"UPDATE Units SET ReferenceModelID = {id}, SoftwareVersion = 'va30 ' WHERE ID = {second.id}");
        var known = ReferenceSoftwareVersions.Add(id, "VA20", new DateTime(2025, 5, 1), "first release");
        Assert.Throws<InvalidOperationException>(() => ReferenceSoftwareVersions.Add(id, " va20", null, null));

        var matrix = ReferenceSoftwareVersions.Matrix(ReferenceSoftwareVersions.For(id), ReferenceSoftwareVersions.SeenOnUnits(id));
        Assert.Equal(new[] { ("VA20", 0, true), ("VA30", 2, false) }, matrix.Select(r => (r.Version, r.UnitsSeen, r.IsKnown)));

        var tab = new ModelSoftwareViewModel(id, canChange: true);
        tab.Lines.Single(l => !l.IsKnown).AddToList!.Execute(null);
        Assert.All(tab.Lines, l => Assert.True(l.IsKnown));
        ReferenceSoftwareVersions.Delete(known);
        Assert.Equal(new[] { "VA30" }, ReferenceSoftwareVersions.For(id).Select(v => v.Version));
        Assert.Contains(AuditTrail.For("ReferenceModel", id.ToString()), e => e.Field == ReferenceSoftwareVersions.AuditField && e.OldValue == "VA20");
    }
}
