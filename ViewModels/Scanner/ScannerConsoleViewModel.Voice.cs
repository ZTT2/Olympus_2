using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Geometry.Scanner;
using Olympus_2.Services.SimRad;

namespace Olympus_2.ViewModels.Scanner;

// The voices in the scanner room (D280): the scanner's breathing commands around a scan, and the patient answering the identity check.
// Every line also shows as a caption on the room picture, so it works with no voice model and with the sound off.
public sealed partial class ScannerConsoleViewModel
{
    public const string KeepStillText = "Please keep still.";
    public const string BreatheInText = "Breathe in, and hold your breath.";
    public const string BreatheOutText = "You can breathe normally now.";

    /// <summary>Says lines aloud; null shows the captions only.</summary>
    public IScannerVoice? Voice { get; set; }

    /// <summary>Waits (tests replace it so a breath hold takes no time).</summary>
    public Func<TimeSpan, CancellationToken, Task> Wait { get; set; } = Task.Delay;

    /// <summary>The scanner gives its breathing commands by itself around a topogram and a scan (on by default).</summary>
    [ObservableProperty] private bool _autoVoice = true;

    /// <summary>The line being said now, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCaption))]
    private string? _caption;

    /// <summary>Who says <see cref="Caption"/>: "Scanner" or "Patient".</summary>
    [ObservableProperty] private string? _captionSpeaker;

    public bool HasCaption => Caption is not null;

    private CancellationTokenSource? _lineCts;

    /// <summary>A chest, abdomen or pelvis scan needs a breath hold; a head, neck or legs scan only needs the patient to keep still.</summary>
    public bool NeedsBreathHold => Exam.Region is BodyRegion.Chest or BodyRegion.Abdomen or BodyRegion.Pelvis;

    /// <summary>What the patient says when asked their name and date of birth: the exam's patient, whatever the wristband says.</summary>
    public string IdentityReply
    {
        get
        {
            var d = Exam.BirthDate;
            var date = $"the {Ordinal(d.Day)} of {d.ToString("MMMM", CultureInfo.InvariantCulture)} {d.Year}";
            return Exam.AgeYears < 12
                ? $"I'm {Exam.SpokenName}. My birthday is {date}."
                : $"It's {Exam.SpokenName}. My date of birth is {date}.";
        }
    }

    private static string Ordinal(int n) => n + ((n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>Asks the patient their name and date of birth (the identity check against the wristband).</summary>
    [RelayCommand]
    private Task AskIdentityAsync() => SayAloudAsync(IdentityReply, ScannerSpeaker.Patient, CancellationToken.None);

    /// <summary>
    /// Says one line: shows it as a caption, speaks it, and keeps the caption up for at least the time it takes to read. A newer line
    /// replaces it.
    /// </summary>
    public async Task SayAloudAsync(string text, ScannerSpeaker speaker, CancellationToken cancellationToken)
    {
        _lineCts?.Cancel();
        _lineCts?.Dispose();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _lineCts = cts;
        Caption = text;
        CaptionSpeaker = speaker == ScannerSpeaker.Scanner ? "Scanner" : "Patient";
        try
        {
            var read = Wait(CaptionTime(text), cts.Token);
            if (Voice is { } voice) await voice.SpeakAsync(text, speaker, Exam.Female, cts.Token);
            await read;
        }
        catch (OperationCanceledException)
        {
            // A newer line, a stopped scan or a closed console.
        }
        finally
        {
            if (ReferenceEquals(_lineCts, cts))
            {
                Caption = null;
                CaptionSpeaker = null;
                _lineCts = null;
                cts.Dispose();
            }
        }
    }

    /// <summary>How long a caption stays up: about 3 words a second, at least 2.5 s.</summary>
    public static TimeSpan CaptionTime(string text) =>
        TimeSpan.FromSeconds(Math.Max(2.5, (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Length / 3.0 + 1));

    /// <summary>
    /// The scanner's commands around an exposure of <paramref name="exposureS"/> seconds: breathe in and hold (or keep still), then, after
    /// the exposure, breathe normally. Nothing with the auto voice off.
    /// </summary>
    private async Task BreathHoldAsync(double exposureS, CancellationToken cancellationToken)
    {
        if (!AutoVoice) return;
        if (!NeedsBreathHold)
        {
            await SayAloudAsync(KeepStillText, ScannerSpeaker.Scanner, cancellationToken);
            return;
        }
        await SayAloudAsync(BreatheInText, ScannerSpeaker.Scanner, cancellationToken);
        try
        {
            await Wait(TimeSpan.FromSeconds(Math.Max(0.5, exposureS)), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        await SayAloudAsync(BreatheOutText, ScannerSpeaker.Scanner, cancellationToken);
    }

    /// <summary>A topogram's exposure, s (the table runs the length of the body at about 300 mm/s).</summary>
    public const double TopogramExposureS = 6;

    private CancellationTokenSource? _breathCts;

    /// <summary>A token for a new run of breathing commands; the run before it stops.</summary>
    private CancellationToken NewBreath()
    {
        _breathCts?.Cancel();
        _breathCts = new CancellationTokenSource();
        return _breathCts.Token;
    }

    /// <summary>Stops the breathing commands and the line being said (Stop, or the console closing).</summary>
    private void StopVoice()
    {
        _breathCts?.Cancel();
        _lineCts?.Cancel();
    }
}
