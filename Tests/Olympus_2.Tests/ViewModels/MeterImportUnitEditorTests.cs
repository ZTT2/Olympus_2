using Avalonia.Headless.XUnit;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Meter file import into the testing dialog's fields when the file and the field name units (finding A14-15).</summary>
public class MeterImportUnitEditorTests
{
    private static (IDisposable Db, TestSessionEditorViewModel Editor) Open(string? fieldUnit)
    {
        var test = new SuiteTest
        {
            Id = "dose", Name = "Test dose", Section = "Section", Formula = "{x}", ResultUnit = "mGy", Decimals = 2,
            Kind = SuiteTest.Numeric, Limits = new SuiteLimits { Min = "0", Max = "100000" },
            Inputs = { new SuiteInput { Id = "x", Label = "Dose", Unit = fieldUnit, Readings = "1" } }
        };
        var definition = new SuiteDefinition { Tests = { test } };
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
        var (db, site, unit) = Setup();
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2025, 9, 1), "Physicist", assignment);
        return (db, new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session));
    }

    private static string? Fill(string? fieldUnit, double value, string? fileUnit)
    {
        var (db, editor) = Open(fieldUnit);
        using var _ = db;
        editor.ApplyReadings(new[] { new MeterReading("Dose", value, fileUnit) });
        return editor.Tests.Single().Inputs.Single().Readings[0].Value;
    }

    [AvaloniaTheory]
    [InlineData("µGy", 2.01, "mGy", "2010")]
    [InlineData("mGy", 2010, "µGy", "2.01")]
    [InlineData("mGy", 2, "uGy", "0.002")]
    [InlineData("mGy", 2, "μGy", "0.002")]
    [InlineData("µGy", 5, "uGy", "5")]
    [InlineData("kV", 80, "kVp", "80")]
    [InlineData("mmAl", 2.84, "mm Al", "2.84")]
    [InlineData("µSv", 0.3, "mSv", "300")]
    [InlineData("ms", 1.25, "s", "1250")]
    [InlineData("mR", 1500, "µR", "1.5")]
    [InlineData("mSv/h", 250, "µSv/hr", "0.25")]
    [InlineData("s", 1250, "msec", "1.25")]
    [InlineData("mGy·cm²", 2.01, "Gy cm2", "2010")]
    public void A_reading_fills_the_field_in_the_field_unit_exactly(string fieldUnit, double value, string fileUnit, string expected) =>
        Assert.Equal(expected, Fill(fieldUnit, value, fileUnit));

    [AvaloniaTheory]
    [InlineData("µGy", null)]
    [InlineData(null, "mGy")]
    public void A_reading_with_a_unit_missing_or_unknown_on_either_side_fills_as_before(string? fieldUnit, string? fileUnit) =>
        Assert.Equal("2.01", Fill(fieldUnit, 2.01, fileUnit));

    [AvaloniaFact]
    public void A_reading_of_a_different_quantity_is_refused_and_the_field_is_left_unchanged()
    {
        var (db, editor) = Open("mGy/min");
        using var _ = db;
        var result = editor.ApplyReadings(new[] { new MeterReading("Dose", 2.01, "mGy/s") });
        Assert.Equal(0, result.Filled);
        Assert.Empty(result.Unmatched);
        Assert.Equal("Dose: file mGy/s, field mGy/min, not filled", Assert.Single(result.Refused));
        Assert.Null(editor.Tests.Single().Inputs.Single().Readings[0].Value);
    }

    [AvaloniaTheory]
    [InlineData("mSv", "mrem", "Dose: file mrem, field mSv, different unit system, not filled")]
    [InlineData("mGy", "furlongs", "Dose: file furlongs, field mGy, unit not recognised, not filled")]
    [InlineData("mGy", "MGy", "Dose: file MGy, field mGy, unit not recognised, not filled")]
    [InlineData("mGy", "Gy·cm²", "Dose: file Gy·cm², field mGy, not filled")]
    public void A_reading_in_an_unrecognised_or_other_system_unit_is_refused_with_the_reason(string fieldUnit, string fileUnit, string reason)
    {
        var (db, editor) = Open(fieldUnit);
        using var _ = db;
        var result = editor.ApplyReadings(new[] { new MeterReading("Dose", 2.01, fileUnit) });
        Assert.Equal(0, result.Filled);
        Assert.Equal(reason, Assert.Single(result.Refused));
        Assert.Null(editor.Tests.Single().Inputs.Single().Readings[0].Value);
    }

    [AvaloniaFact]
    public void The_import_message_lists_each_refusal_with_its_reason()
    {
        var (db, editor) = Open("mGy/min");
        using var _ = db;
        var message = editor.MeterImportMessage("Name;Value;Unit\nDose;2.01;mGy/s\n", "meter.csv");
        Assert.Equal("Filled 0 readings from meter.csv. Dose: file mGy/s, field mGy/min, not filled.", message);
        Assert.Null(editor.Tests.Single().Inputs.Single().Readings[0].Value);
    }
}
