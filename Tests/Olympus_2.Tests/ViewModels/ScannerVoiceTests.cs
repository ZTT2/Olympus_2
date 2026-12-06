using Olympus_2.Services.SimRad;
using Olympus_2.ViewModels.Scanner;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The voices in the scanner room (D275): breathing commands, the identity answer and the captions.</summary>
public class ScannerVoiceTests
{
    private sealed class FakeVoice : IScannerVoice
    {
        public List<(string Text, ScannerSpeaker Speaker, bool Female)> Said { get; } = [];

        public Task SpeakAsync(string text, ScannerSpeaker speaker, bool female, CancellationToken cancellationToken)
        {
            Said.Add((text, speaker, female));
            return Task.CompletedTask;
        }
    }

    private static ScannerConsoleViewModel Console(ScannerExam exam, FakeVoice voice) =>
        new(exam) { Voice = voice, Wait = (_, _) => Task.CompletedTask };

    private static ScannerExam Practice(int row) => ScannerTabViewModel.Practice[row];

    [Fact]
    public void A_date_of_birth_gives_the_exam_age_and_stays_the_same()
    {
        var today = new DateOnly(2026, 12, 6);
        foreach (var e in ScannerTabViewModel.Practice)
        {
            var born = ScannerExam.BirthDateFor(e.PatientId, e.AgeYears, today);
            var age = today.Year - born.Year - (today < born.AddYears(today.Year - born.Year) ? 1 : 0);
            Assert.Equal(e.AgeYears, age);
            Assert.Equal(born, ScannerExam.BirthDateFor(e.PatientId, e.AgeYears, today));
        }
    }

    [Fact]
    public async Task The_patient_says_their_own_name_and_date_of_birth_even_when_the_wristband_is_wrong()
    {
        var exam = ScannerTabViewModel.WithDrill(Practice(1), ScannerDrill.WrongPatient);
        var voice = new FakeVoice();
        var c = Console(exam, voice);

        await c.AskIdentityCommand.ExecuteAsync(null);

        var (text, speaker, female) = Assert.Single(voice.Said);
        Assert.Equal(ScannerSpeaker.Patient, speaker);
        Assert.True(female);
        Assert.Contains("Maria Reyes", text);
        Assert.Contains(exam.BirthDate.Year.ToString(System.Globalization.CultureInfo.InvariantCulture), text);
        Assert.NotEqual(exam.BirthDate, exam.WristbandBirthDate);
        Assert.DoesNotContain("REYES", c.Exam.WristbandNameText);
    }

    [Fact]
    public void A_child_answers_like_a_child()
    {
        var c = Console(Practice(4), new FakeVoice());
        Assert.StartsWith("I'm Arjun Patel. My birthday is the ", c.IdentityReply);
    }

    [Theory]
    [InlineData(1, ScannerConsoleViewModel.BreatheInText, ScannerConsoleViewModel.BreatheOutText)]
    [InlineData(0, ScannerConsoleViewModel.KeepStillText, null)]
    public async Task The_scanner_gives_its_breathing_commands_around_a_scan(int row, string first, string? second)
    {
        var voice = new FakeVoice();
        var c = Console(Practice(row), voice);
        c.Scan = (_, _) => Task.FromResult<string?>(@"C:\fake\scan");
        c.Topogram = Olympus.Simulation.Geometry.Scanner.Topogram.Project(ScannerTopogramTestsBlock.Make(),
            Olympus.Simulation.Geometry.Scanner.TopogramView.AnteriorPosterior, ct: TestContext.Current.CancellationToken);

        await c.StartScanCommand.ExecuteAsync(null);
        await WaitFor(() => voice.Said.Count >= (second is null ? 1 : 2));

        Assert.Equal(first, voice.Said[0].Text);
        Assert.All(voice.Said, s => Assert.Equal(ScannerSpeaker.Scanner, s.Speaker));
        if (second is not null) Assert.Equal(second, voice.Said[1].Text);
        await WaitFor(() => !c.HasCaption);
    }

    [Fact]
    public async Task With_the_auto_voice_off_the_scanner_says_nothing()
    {
        var voice = new FakeVoice();
        var c = Console(Practice(1), voice);
        c.AutoVoice = false;
        c.Scan = (_, _) => Task.FromResult<string?>(@"C:\fake\scan");
        c.Topogram = Olympus.Simulation.Geometry.Scanner.Topogram.Project(ScannerTopogramTestsBlock.Make(),
            Olympus.Simulation.Geometry.Scanner.TopogramView.AnteriorPosterior, ct: TestContext.Current.CancellationToken);

        await c.StartScanCommand.ExecuteAsync(null);

        Assert.Empty(voice.Said);
        Assert.False(c.HasCaption);
    }

    [Fact]
    public async Task A_line_shows_as_a_caption_while_it_is_said_with_no_voice_model()
    {
        var release = new TaskCompletionSource();
        var c = new ScannerConsoleViewModel(Practice(1)) { Wait = (_, _) => release.Task };

        var saying = c.SayAloudAsync("Hello", ScannerSpeaker.Patient, CancellationToken.None);
        Assert.Equal("Hello", c.Caption);
        Assert.Equal("Patient", c.CaptionSpeaker);

        release.SetResult();
        await saying;
        Assert.Null(c.Caption);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }
}
