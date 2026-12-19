using Olympus_2.Models.Testing;

namespace Olympus_2.Tests.Privacy;

/// <summary>What the second reader at Sign sends (B3.31): notes only when ticked, serial numbers cut out.</summary>
public class SecondReaderPromptTests
{
    private static TestSession Session() => new()
    {
        TestType = "Annual survey", TestDate = new DateTime(2026, 3, 1), OverallResult = "Pass", Notes = "Tube S/N 445566 replaced in May",
        Results =
        {
            new Olympus_2.Models.Testing.TestResult
            {
                TestId = "kvp", TestName = "kVp accuracy", Status = TestStatus.Pass, ResultValue = 2.1, ResultUnit = "%", Notes = "Serial no. AB-123 meter",
                ReviewFlag = "Check against SN 998877"
            }
        }
    };

    [Fact]
    public void Notes_stay_out_unless_ticked_and_serial_numbers_never_go()
    {
        var plain = SecondReader.Prompt(Session(), [], "Radiographic · GE Optima");
        Assert.DoesNotContain("note", plain, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("998877", plain);
        Assert.DoesNotContain("Check against", plain);
        Assert.Contains("%, flagged", plain);

        var withNotes = SecondReader.Prompt(Session(), [], null, includeNotes: true);
        Assert.Contains("Session note: Tube S/N [removed] replaced in May", withNotes);
        Assert.Contains("note: Serial no. [removed] meter", withNotes);
        Assert.DoesNotContain("AB-123", withNotes);
        Assert.Contains("flagged: Check against SN [removed]", withNotes);
    }

    [Theory]
    [InlineData("S/N 4.2 dB on the low-contrast insert", "S/N 4.2 dB on the low-contrast insert")]
    [InlineData("Sn filter 0.1 mm added", "Sn filter 0.1 mm added")]
    [InlineData("sn ok", "sn ok")]
    [InlineData("serial number unknown", "serial number unknown")]
    [InlineData("SN 998877 checked", "SN [removed] checked")]
    [InlineData("s/n: AB-12 swapped", "s/n [removed] swapped")]
    public void Serial_scrub_leaves_clinical_text_alone(string text, string expected) =>
        Assert.Equal(expected, SecondReader.Scrub(text));
}
