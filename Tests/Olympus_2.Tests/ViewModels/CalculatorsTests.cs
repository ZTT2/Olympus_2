using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The physics calculators drawer (Q12): the answers, and the answer dropped into the focused reading.</summary>
public class CalculatorsTests
{
    public CalculatorsTests() => TestEnvironment.UseInvariantNumbers();

    private static CalculatorViewModel Calculator(string name) => PhysicsCalculators.Create().Single(c => c.Name == name);

    private static string Answers(CalculatorViewModel c) => string.Join("; ", c.Results.Select(r => $"{r.Label} {r.ValueText}"));

    private static CalculatorViewModel Fill(string name, params string?[] texts)
    {
        var c = Calculator(name);
        for (var i = 0; i < texts.Length; i++)
            if (texts[i] is { } text) c.Fields[i].Text = text;
        return c;
    }

    [Theory]
    [InlineData("Inverse square", "At the wanted distance 4", "16", "50", "100")]
    [InlineData("R to mGy", "Air kerma 8.76 mGy; Air kerma in µGy 8760 µGy", "1000")]
    [InlineData("CTDIw and DLP", "CTDIw 30 mGy; CTDIvol 20 mGy; DLP 200 mGy·cm", "30", "30", "30", "30", "30", "1.5", "10")]
    [InlineData("Magnification", "Magnification 1.5; True size 10 mm", "90", "60", "15")]
    [InlineData("SNR", "SNR 50; CNR 10", "100", "2", "80")]
    public void Each_calculator_gives_its_answers(string name, string expected, params string[] texts) =>
        Assert.Equal(expected, Answers(Fill(name, texts)));

    [Fact]
    public void The_decay_uses_the_radionuclide_data_and_both_times()
    {
        var c = Calculator("Decay");
        c.Fields[0].Text = "Tc-99m";
        c.Fields[1].Text = "100";
        c.Fields[3].Date = c.Fields[5].Date = new DateTime(2026, 6, 1);
        c.Fields[4].Text = "07:00";
        Assert.Contains("Activity then", Answers(c));
        c.Fields[6].Text = "13:00";
        var expected = RadionuclideDataService.Get("Tc-99m")!.ActivityAt(100, new DateTime(2026, 6, 1, 7, 0, 0), new DateTime(2026, 6, 1, 13, 0, 0));
        Assert.Equal(expected, c.Results[0].Value, 2);
        Assert.InRange(c.Results[0].Value, 49, 51);
        c.Fields[6].Text = "soon";
        Assert.Equal("Enter both times as hours and minutes, e.g. 07:30.", c.Problem);
    }

    [Fact]
    public void The_HVL_comes_from_the_two_filters_either_side_of_half_and_rows_are_added_as_needed()
    {
        var c = Calculator("HVL from attenuation readings");
        void Row(int i, string mm, string reading) => (c.Fields[i].Text, c.Fields[i].SecondText) = (mm, reading);
        Row(0, "0", "100");
        Row(1, "2", "70.710678");
        Assert.Contains("do not reach half", c.Problem);
        Row(2, "4", "50");
        Assert.Equal("HVL 4 mm Al", Answers(c));
        Assert.Equal(4, c.Fields.Count);
        Row(3, "10", "20");   // a hardened beam: a quarter lies past 4 mm
        Assert.Equal(3, c.Results.Count);
        Assert.True(c.Results[1].Value > 4);
        Row(3, "10", "60");
        Assert.Equal("The readings must fall as the filter gets thicker.", c.Problem);
    }

    [Fact]
    public void A_text_that_is_not_a_number_is_named()
    {
        var c = Fill("Inverse square", "abc", "50", "100");
        Assert.Equal("Reading: enter a number.", c.Problem);
        Assert.False(c.HasResults);
    }

    private static TestSessionEditorViewModel Open(Units unit, Sites site, FocusedReadingService service, string inputUnit)
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "t", Name = "Output", Section = "Section", Formula = "{x.average}", ResultUnit = inputUnit, Decimals = 1, Kind = SuiteTest.Numeric,
                    Inputs = { new SuiteInput { Id = "x", Label = "Dose", Unit = inputUnit, Readings = "2" } }
                }
            }
        };
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" }, AssignmentSources.Default, null, null, null,
            new TestSuite { Name = "Survey" }, SuiteResolver.Resolve(definition, null, null));
        var session = TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", DateTime.Today, "Physicist", assignment);
        return new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!, session) { FocusedReadings = service };
    }

    [AvaloniaFact]
    public void The_button_puts_the_shown_answer_in_the_focused_reading_in_its_unit_and_moves_on()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(unit, site, new FocusedReadingService(), "µGy");
            var view = new TestSessionEditorView { DataContext = editor };
            var window = new Avalonia.Controls.Window { Width = 1500, Height = 950, Content = view };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            editor.FocusedReadings.Focus(null);   // the dialog focuses its first reading as it opens
            editor.IsCalculatorsOpen = true;
            var drawer = editor.Calculators!;
            drawer.Selected = drawer.Calculators.Single(c => c.Name == "R to mGy");
            drawer.Selected.Fields[0].Text = "100";   // mR
            Dispatcher.UIThread.RunJobs();

            Button Put() => view.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && Equals(b.Content, "Put in focused reading"));
            Assert.False(Put().IsEffectivelyEnabled);   // nothing clicked yet
            Assert.StartsWith("Click a reading", drawer.TargetText);

            var readings = editor.Tests[0].Inputs[0].Readings;
            editor.ReadingFocused(readings[0]);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Goes into Output › Dose, reading 1", drawer.TargetText);
            Assert.True(Put().IsEffectivelyEnabled);
            Put().Command!.Execute(Put().CommandParameter);

            Assert.Equal("876", readings[0].Value);   // 0.876 mGy in a µGy reading
            Assert.Equal("Goes into Output › Dose, reading 2", drawer.TargetText);
            Assert.Equal("Entered 876 in Output › Dose, reading 1. From the calculator: R to mGy, Air kerma", editor.InfoMessage);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void An_answer_of_another_quantity_is_refused_with_the_reason()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(unit, site, new FocusedReadingService(), "kV");
            editor.IsCalculatorsOpen = true;
            editor.ReadingFocused(editor.Tests[0].Inputs[0].Readings[0]);
            var drawer = editor.Calculators!;
            drawer.PutInReadingCommand.Execute(new CalculatorResult("Air kerma", 1, "mGy"));
            Assert.Equal("Not entered: the answer is in mGy and the reading is in kV.", drawer.Message);
            Assert.True(string.IsNullOrEmpty(editor.Tests[0].Inputs[0].Readings[0].Value));
        }
    }
}
