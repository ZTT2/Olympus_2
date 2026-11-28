using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// WP-32 (A18-18, A25-04): the validation messages, per-field errors and link-list handling of the reference model editor and
/// the component editor, pinned before their shared field-section code moved to ReferenceFieldSections.
/// </summary>
public class ReferenceEditorValidationTests
{
    private static ReferenceModelEditorViewModel ModelEditor(Func<ReferenceLinkTarget, string?, IReadOnlyList<LinkOption>>? links = null) =>
        new(new DialogManager(), ModalityGroup.XRay, null, links ?? ((_, _) => Array.Empty<LinkOption>()))
        { UnitType = Modalities.XRayRoom };

    private static ReferenceComponentEditorViewModel ComponentEditor() =>
        new(new DialogManager(), ReferenceComponentKind.Transducer, null);

    private static ReferenceFieldEditor Find(IEnumerable<ReferenceFieldSection> sections, string key) =>
        sections.SelectMany(s => s.Fields).Single(f => f.Field.Key == key);

    [AvaloniaFact]
    public void Model_editor_asks_for_make_and_model_and_marks_each_missing_one()
    {
        using var db = TestDatabase.Create();
        var editor = ModelEditor();
        editor.SelectedTabIndex = ReferenceModelEditorViewModel.PerformanceTab;

        Assert.Null(editor.BuildModel());
        Assert.Equal("Enter the make and model.", editor.ValidationMessage);
        Assert.Equal("Enter the make and model.", editor.MakeError);
        Assert.Equal("Enter the make and model.", editor.ModelError);
        Assert.Equal(ReferenceModelEditorViewModel.BasicDetailsTab, editor.SelectedTabIndex);

        editor.Make = "Hologic";
        Assert.Null(editor.BuildModel());
        Assert.Null(editor.MakeError);
        Assert.Equal("Enter the make and model.", editor.ModelError);

        editor.Model = "Selenia";
        Assert.NotNull(editor.BuildModel());
        Assert.Null(editor.MakeError);
        Assert.Null(editor.ModelError);
    }

    [AvaloniaFact]
    public void Model_editor_joins_the_field_errors_in_section_order_with_more_details_last_and_returns_to_the_first_tab()
    {
        using var db = TestDatabase.Create();
        var editor = ModelEditor();
        editor.Make = "Hologic";
        editor.Model = "Selenia";
        Find(editor.MoreSections, "anodeAngle").Value = "steep";
        Find(editor.Sections, "minKvp").Value = "low";
        Find(editor.Sections, "exposureMode").SelectedOption = "Guess";
        editor.SelectedTabIndex = ReferenceModelEditorViewModel.ProtocolsTab;

        Assert.Null(editor.BuildModel());
        var flat = editor.Sections.Concat(editor.MoreSections).SelectMany(s => s.Fields)
            .Select(f => ReferenceModelSchema.Validate(f.Field, f.EffectiveValue)).Where(e => e is not null).ToList();
        Assert.Equal(3, flat.Count);
        Assert.Equal(string.Join(" ", flat), editor.ValidationMessage);
        Assert.StartsWith("Min tube potential must be a number.", editor.ValidationMessage);
        Assert.Contains("Technique selection must be one of: kV-mAs, kV-mA-time, Both.", editor.ValidationMessage);
        Assert.EndsWith("Anode angle must be a number.", editor.ValidationMessage);
        Assert.Equal(ReferenceModelEditorViewModel.BasicDetailsTab, editor.SelectedTabIndex);
    }

    [AvaloniaFact]
    public void Model_editor_clears_a_make_or_model_error_when_that_field_changes()
    {
        using var db = TestDatabase.Create();
        var editor = ModelEditor();
        editor.BuildModel();
        editor.Make = "H";
        Assert.Null(editor.MakeError);
        Assert.NotNull(editor.ModelError);
        editor.Model = "S";
        Assert.Null(editor.ModelError);
    }

    [AvaloniaFact]
    public void Component_editor_asks_for_make_and_model_and_marks_each_missing_one()
    {
        using var db = TestDatabase.Create();
        var editor = ComponentEditor();

        Assert.Null(editor.BuildComponent());
        Assert.Equal("Enter the make and model.", editor.ValidationMessage);
        Assert.Equal("Enter the make and model.", editor.MakeError);
        Assert.Equal("Enter the make and model.", editor.ModelError);

        editor.Make = "GE";
        Assert.Null(editor.BuildComponent());
        Assert.Null(editor.MakeError);
        Assert.Equal("Enter the make and model.", editor.ModelError);

        editor.Model = "9L";
        Assert.NotNull(editor.BuildComponent());
        Assert.Null(editor.ModelError);
    }

    [AvaloniaFact]
    public void Component_editor_joins_the_field_errors_in_section_order_with_more_details_last()
    {
        using var db = TestDatabase.Create();
        var editor = ComponentEditor();
        editor.Make = "GE";
        editor.Model = "9L";
        Find(editor.MoreSections, "fovAngle").Value = "wide";
        Find(editor.Sections, "freqMin").Value = "low";
        Find(editor.Sections, "route").SelectedOption = "Sideways";

        Assert.Null(editor.BuildComponent());
        var flat = editor.Sections.Concat(editor.MoreSections).SelectMany(s => s.Fields)
            .Select(f => ReferenceModelSchema.Validate(f.Field, f.EffectiveValue)).Where(e => e is not null).ToList();
        Assert.Equal(3, flat.Count);
        Assert.Equal(string.Join(" ", flat), editor.ValidationMessage);
        Assert.Contains("Lowest frequency must be a number.", editor.ValidationMessage);
        Assert.Contains("Use must be one of: Surface, Endocavity, TEE, Intraoperative, Non-imaging CW.", editor.ValidationMessage);
        Assert.EndsWith("Sector / FOV angle must be a number.", editor.ValidationMessage);
    }

    [AvaloniaFact]
    public void Component_editor_clears_a_make_or_model_error_when_that_field_changes()
    {
        using var db = TestDatabase.Create();
        var editor = ComponentEditor();
        editor.BuildComponent();
        editor.Make = "G";
        Assert.Null(editor.MakeError);
        Assert.NotNull(editor.ModelError);
        editor.Model = "9";
        Assert.Null(editor.ModelError);
    }

    [AvaloniaFact]
    public void Component_editor_builds_its_sections_with_core_and_recommended_up_front_and_optional_under_more()
    {
        using var db = TestDatabase.Create();
        var editor = ComponentEditor();
        Assert.Contains(editor.Sections.SelectMany(s => s.Fields), f => f.Field.Key == "freqMin");
        Assert.DoesNotContain(editor.Sections.SelectMany(s => s.Fields), f => f.Field.Key == "fovAngle");
        Assert.Contains(editor.MoreSections.SelectMany(s => s.Fields), f => f.Field.Key == "fovAngle");
        Assert.True(editor.HasMoreSections);
        Assert.Equal(editor.Sections.Select(s => s.Name).Distinct().Count(), editor.Sections.Count);
    }

    [AvaloniaFact]
    public void Model_editor_asks_each_link_target_once_and_a_failing_source_leaves_an_empty_list()
    {
        using var db = TestDatabase.Create();
        var asked = new List<ReferenceLinkTarget>();
        var editor = ModelEditor((target, _) =>
        {
            asked.Add(target);
            throw new SqliteException("locked", 5);
        });
        asked.Clear();
        editor.UnitType = Modalities.XRayPortable;   // a rebuild: one source call per link target
        var link = Find(editor.Sections.Concat(editor.MoreSections), "compatibleDetectors");
        Assert.Empty(link.AllLinkOptions);
        Assert.True(link.HasNoLinkOptions);
        var targets = editor.Sections.Concat(editor.MoreSections).SelectMany(s => s.Fields)
            .Where(f => f.Field.Kind == ReferenceFieldKind.Link).Select(f => f.Field.LinkTarget).Distinct().ToList();
        Assert.Equal(targets.Count, asked.Count);
        Assert.Equal(targets.OrderBy(t => t), asked.OrderBy(t => t));
    }

    [AvaloniaFact]
    public void Model_editor_rebuilds_its_sections_for_a_new_unit_type_keeping_typed_values_and_asking_for_the_unit_type()
    {
        using var db = TestDatabase.Create();
        var seen = new List<string?>();
        var editor = ModelEditor((_, unitType) =>
        {
            seen.Add(unitType);
            return new[] { new LinkOption("u1", "Detector One") };
        });
        Find(editor.Sections, "minKvp").Value = "20";
        seen.Clear();
        editor.UnitType = Modalities.XRayPortable;
        Assert.All(seen, u => Assert.Equal(Modalities.XRayPortable, u));
        editor.UnitType = Modalities.XRayRoom;
        Assert.Equal("20", Find(editor.Sections, "minKvp").Value);
        Assert.Equal("Detector One", Assert.Single(Find(editor.Sections.Concat(editor.MoreSections), "compatibleDetectors").AllLinkOptions).Name);
    }
}
