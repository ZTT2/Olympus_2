using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Meters;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Services;

/// <summary>The live meter link (B3.27): the meter line format, which value goes into the focused reading, the simulator and the panel.</summary>
public class LiveMeterTests
{
    [Fact]
    public void A_meter_line_is_read_into_named_values_with_units()
    {
        var readings = MeterLine.Parse("kV=81.2; Dose=1.234 mGy; Time: 100.1 ms");

        Assert.Equal(3, readings.Count);
        Assert.Equal(new MeterReading("kV", 81.2, null), readings[0]);
        Assert.Equal(new MeterReading("Dose", 1.234, "mGy"), readings[1]);
        Assert.Equal(new MeterReading("Time", 100.1, "ms"), readings[2]);
    }

    [Theory]
    [InlineData("kV=81.2, Dose=1.234 mGy", 2)]
    [InlineData("1.234 mGy", 1)]
    [InlineData("# RaySafe-style comment", 0)]
    [InlineData("READY", 0)]
    [InlineData("", 0)]
    public void Commas_bare_values_and_noise_lines(string line, int count) => Assert.Equal(count, MeterLine.Parse(line).Count);

    private static readonly IReadOnlyList<MeterReading> Exposure = MeterLine.Parse("kV=81.2 kV; Dose=1234 µGy; Time=100.1 ms");

    [Fact]
    public void The_value_in_the_readings_unit_is_picked_and_converted()
    {
        var dose = LiveMeterRouting.Pick(Exposure, "mGy", "Output");
        Assert.Equal("Dose", dose.Reading!.Name);
        Assert.Equal(1.234, dose.Value!.Value, precision: 9);

        var time = LiveMeterRouting.Pick(Exposure, "s", "Exposure time");
        Assert.Equal(0.1001, time.Value!.Value, precision: 9);
    }

    [Fact]
    public void A_kV_value_goes_into_a_kVp_reading()
    {
        var pick = LiveMeterRouting.Pick(Exposure, "kVp", "Measured kVp");

        Assert.Equal("kV", pick.Reading!.Name);
        Assert.Equal(81.2, pick.Value);
    }

    [Fact]
    public void A_dose_never_lands_in_a_reading_of_another_quantity()
    {
        var pick = LiveMeterRouting.Pick(MeterLine.Parse("Dose=1.2 mGy"), "mm", "HVL");

        Assert.Null(pick.Value);
        Assert.Contains("nothing in mm", pick.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_without_a_unit_never_goes_into_a_reading_with_one()
    {
        var pick = LiveMeterRouting.Pick(MeterLine.Parse("kV=81.2"), "kV", "Measured kV");

        Assert.Null(pick.Value);
        Assert.Contains("without a unit", pick.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Several_values_in_the_readings_unit_need_the_label_to_name_one()
    {
        var both = MeterLine.Parse("Dose1=1.1 mGy; Dose2=2.2 mGy");

        Assert.Null(LiveMeterRouting.Pick(both, "mGy", "Output").Value);
        Assert.Equal(2.2, LiveMeterRouting.Pick(both, "mGy", "Dose2 reading").Value);
    }

    [Fact]
    public void A_reading_without_a_unit_takes_a_value_only_by_its_name()
    {
        Assert.Null(LiveMeterRouting.Pick(Exposure, null, "Reading").Value);
        Assert.Equal(100.1, LiveMeterRouting.Pick(Exposure, null, "Time").Value);
        Assert.Null(LiveMeterRouting.Pick(MeterLine.Parse("1.2 mGy"), null, "Anything").Value);
        Assert.Equal(1.2, LiveMeterRouting.Pick(MeterLine.Parse("1.2"), null, "Anything").Value);
    }

    [Fact]
    public async Task Lines_closer_than_the_minimum_gap_are_one_burst()
    {
        var times = new Queue<DateTime>([new(2026, 1, 1, 10, 0, 0), new(2026, 1, 1, 10, 0, 0, 200), new(2026, 1, 1, 10, 0, 2)]);
        await using var driver = new SimulatedMeterDriver(TimeSpan.Zero, ["kV=80.1 kV", "kV=80.1 kV", "kV=80.3 kV"])
        {
            MinimumGap = TimeSpan.FromSeconds(1),
            Now = () => times.Dequeue()
        };
        var values = new List<double>();
        await foreach (var exposure in driver.ReadAsync(TestContext.Current.CancellationToken)) values.Add(exposure.Readings[0].Value!.Value);

        Assert.Equal([80.1, 80.3], values);
    }

    [Fact]
    public async Task The_simulator_sends_its_lines_then_stops()
    {
        await using var driver = new SimulatedMeterDriver(TimeSpan.Zero, ["kV=80.1", "READY", "kV=80.3"]);
        var values = new List<double>();
        await foreach (var exposure in driver.ReadAsync(TestContext.Current.CancellationToken)) values.Add(exposure.Readings[0].Value!.Value);

        Assert.Equal([80.1, 80.3], values);
    }

    [Fact]
    public async Task A_meter_without_a_published_protocol_says_what_to_do()
    {
        var kind = MeterDrivers.Kinds.Single(k => k.Id == "raysafe");
        await using var driver = MeterDrivers.Create(kind, null, 9600);

        var e = await Assert.ThrowsAsync<NotSupportedException>(() => driver.OpenAsync(CancellationToken.None));
        Assert.Contains("Import meter file", e.Message, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void Exposures_fill_the_focused_reading_then_the_next()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var definition = new SuiteDefinition
            {
                Tests =
                {
                    new SuiteTest
                    {
                        Id = "a", Name = "Output", Section = "Dose", Formula = "{x}", ResultUnit = "mGy", Decimals = 3,
                        Inputs = { new SuiteInput { Id = "x", Label = "Output", Unit = "mGy", Readings = "2" } }
                    }
                }
            };
            var assignment = new SuiteAssignment(
                new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
                new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
                AssignmentSources.Default, null, null, null, new TestSuite { Name = "Radiography" },
                SuiteResolver.Resolve(definition, null, null));
            var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, assignment.Resolved!,
                TestSessionFactory.NewFromSuite(unit.id!.Value, "DX", "Annual survey", new DateTime(2026, 3, 1), "Physicist", assignment), false)
            {
                FocusedReadings = new FocusedReadingService()
            };
            var link = new LiveMeterViewModel(() => editor.FocusedReadings);
            var exposure = new MeterExposure(DateTime.Now, Exposure, "line");

            link.Deliver(exposure);
            Assert.Contains("Click a reading", link.Status, StringComparison.Ordinal);

            var readings = editor.Tests[0].Inputs[0].Readings;
            editor.ReadingFocused(readings[0]);
            link.Deliver(exposure);
            link.Deliver(new MeterExposure(DateTime.Now, MeterLine.Parse("Dose=1.250 mGy"), "line"));

            Assert.Equal(1.234, double.Parse(readings[0].Value!, System.Globalization.CultureInfo.CurrentCulture), precision: 9);
            Assert.Equal(1.25, double.Parse(readings[1].Value!, System.Globalization.CultureInfo.CurrentCulture), precision: 9);
            Assert.StartsWith("Entered", link.Status, StringComparison.Ordinal);
        }
    }
}
