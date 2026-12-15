using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.SimRad;

namespace Olympus_2.Tests.Services;

/// <summary>Q49: reading entered values aloud with the existing room voice; never downloading it.</summary>
public class ReadAloudTests
{
    private sealed class FakeVoice : IScannerVoice
    {
        public List<string> Said { get; } = new();
        public TaskCompletionSource? Hold { get; set; }

        public async Task SpeakAsync(string text, ScannerSpeaker speaker, bool female, CancellationToken cancellationToken)
        {
            Said.Add(text);
            if (Hold is { } hold) await hold.Task.WaitAsync(cancellationToken);
        }
    }

    [Fact]
    public void Values_are_said_with_units_in_words()
    {
        var text = ReadingReadback.Say(
        [
            new("Output repeatability", "Output", "mGy", ["10", "10.1", "", "12"]),
            new("Noise", "Noise", "HU", ["3.2"]),
            new("Offset", "Offset", null, ["-5"]),
            new("Skipped", "Skipped", "mm", ["", " "]),
            new("Collimation", "Width", "mm", ["10.2"]),
            new("Collimation", "Length", "mm", ["N/A"]),
        ]);

        Assert.Equal("Output repeatability. Output 10, 10.1, 12 milligray. Noise 3.2 Hounsfield units. Offset minus 5. " +
                     "Collimation. Width 10.2 millimetres. Length not applicable millimetres.", text);
    }

    [Fact]
    public void Nothing_entered_says_so()
    {
        Assert.Equal("No values entered yet.", ReadingReadback.Say([new("A", "A", "mm", [""])]));
        Assert.Equal("No values entered yet.", ReadingReadback.Say([]));
    }

    [Fact]
    public async Task It_speaks_with_the_room_voice_when_it_is_there()
    {
        var voice = new FakeVoice();
        using var reader = new ReadAloud(() => true, () => voice);

        Assert.True(await reader.SpeakAsync("Noise 3.2."));

        Assert.Equal(["Noise 3.2."], voice.Said);
        Assert.False(reader.IsSpeaking);
    }

    [Fact]
    public async Task It_never_downloads_and_says_nothing_when_the_voice_is_missing()
    {
        var made = 0;
        using var reader = new ReadAloud(() => false, () => { made++; return new FakeVoice(); });

        Assert.False(reader.IsAvailable);
        Assert.False(await reader.SpeakAsync("Noise 3.2."));
        Assert.Equal(0, made);
        Assert.Contains("Download it in Sim Rad", ReadAloud.Missing);
    }

    [Fact]
    public async Task Stop_ends_a_reading_and_a_new_reading_replaces_the_old_one()
    {
        var voice = new FakeVoice { Hold = new TaskCompletionSource() };
        using var reader = new ReadAloud(() => true, () => voice);

        var first = reader.SpeakAsync("one");
        Assert.True(reader.IsSpeaking);
        reader.Stop();
        Assert.True(await first);
        Assert.False(reader.IsSpeaking);
    }
}
