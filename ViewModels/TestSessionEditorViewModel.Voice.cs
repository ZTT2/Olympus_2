using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The field voice entry fills (the reading or notes box that had focus when talking started). Kept minimal on purpose:
/// a wider "focused reading" idea belongs to <c>FocusedReadingService</c> when that lands.
/// </summary>
public sealed class VoiceField
{
    private readonly Func<string?>? _getNotes;
    private readonly Action<string?>? _setNotes;

    private VoiceField(string label, ReadingViewModel? reading, Func<string?>? getNotes, Action<string?>? setNotes)
    {
        Label = label;
        Reading = reading;
        _getNotes = getNotes;
        _setNotes = setNotes;
    }

    public string Label { get; }

    /// <summary>The reading box, or null for a notes box.</summary>
    public ReadingViewModel? Reading { get; }

    public static VoiceField ForReading(ReadingViewModel reading) =>
        new(reading.Input.IsMultiReading ? $"{reading.Input.Label}, reading {reading.Index}" : reading.Input.Label, reading, null, null);

    public static VoiceField ForNotes(string label, Func<string?> get, Action<string?> set) => new(label, null, get, set);

    /// <summary>A cell of an input page (the Data Entry tab): a reading cell takes the number heard, a text cell the words heard.</summary>
    public static VoiceField? ForPageCell(PageCellViewModel cell) => cell switch
    {
        { CanEdit: false } => null,
        { IsReading: true } => new(cell.Label, null, null, null) { _pageCell = cell },
        { IsText: true } => new(cell.Label, null, () => cell.Text, v => cell.Text = v) { _pageText = true },
        _ => null,
    };

    private PageCellViewModel? _pageCell;
    private bool _pageText;

    /// <summary>Puts what was heard in the field: a reading takes the number in it, notes get it added at the end. Returns what to show.</summary>
    public string Fill(string heard)
    {
        var text = heard.Trim().TrimEnd('.');
        if (_pageCell is { } cell)
        {
            if (SpokenNumber.Parse(text) is not { } value) return $"Heard \"{text}\": no single number in it. {Label} is unchanged.";
            cell.Text = value.ToString(CultureInfo.CurrentCulture);
            cell.Leave();
            return $"{Label}: {cell.Text} (heard \"{text}\").";
        }
        if (_pageText)
        {
            _setNotes!(text);
            return $"{Label}: \"{text}\".";
        }
        text = heard.Trim();
        if (Reading is { } reading)
        {
            if (!reading.CanEdit) return $"{Label} can't be changed.";
            if (SpokenNumber.Parse(text) is not { } number) return $"Heard \"{text}\": no single number in it. {Label} is unchanged.";
            reading.Value = number.ToString(CultureInfo.CurrentCulture);
            return $"{Label}: {reading.Value} (heard \"{text}\").";
        }
        var notes = _getNotes!();
        _setNotes!(string.IsNullOrWhiteSpace(notes) ? text : notes.TrimEnd() + " " + text);
        return $"Added to {Label}: \"{text}\".";
    }
}

// Voice entry (glossary): hold the microphone button (or Ctrl+Space) while saying a reading or a note. The speech is
// recognised offline by the Whisper model Sim Med downloads (D158), with Sim Med's recorder; the number goes into the
// reading box through its normal path, a note is added to the notes box. Without the model it asks before downloading.
public partial class TestSessionEditorViewModel
{
    /// <summary>Words Whisper should expect when a reading is said.</summary>
    public const string VoicePrompt =
        "Readings: 12.4, 0.25, minus 3, 1.25, 80 kV, 120 HU, 2.84 mm Al, one point two five, zero point five, " +
        "notes: tube housing, collimator, phantom, slice thickness, artifact.";

    private IVoiceRecorder? _voiceRecorder;
    private ISpeechToText? _speech;
    private Task<ISpeechToText>? _speechLoad;
    private CancellationTokenSource? _voiceDownload;
    private VoiceField? _voiceField;
    private VoiceField? _listeningField;

    [ObservableProperty] private bool _isListening;
    [ObservableProperty] private bool _isVoiceBusy;
    [ObservableProperty] private double _voiceDownloadProgress;
    [ObservableProperty] private string _voiceStatus = string.Empty;

    /// <summary>Makes the microphone (tests pass a fake).</summary>
    internal Func<IVoiceRecorder?> RecorderFactory { get; set; } = SimMedVoice.CreateRecorder;

    /// <summary>Makes the recogniser over a model file (tests pass a fake).</summary>
    internal Func<string, ISpeechToText> RecognizerFactory { get; set; } = path => SimMedVoice.CreateRecognizer(path, VoicePrompt);

    /// <summary>Downloads the model (tests pass a fake); null when done, else what went wrong.</summary>
    internal Func<IProgress<double>, CancellationToken, string, Task<string?>> DownloadVoice { get; set; } =
        (progress, ct, target) => SimMedVoice.DownloadModelAsync(progress, ct, target: target);

    /// <summary>Where the model is (tests point it at a file of their own).</summary>
    internal string VoiceModelPath { get; set; } = SimMedVoice.ModelPath;

    /// <summary>Whether this computer can take voice entry at all (Windows, for now).</summary>
    internal bool VoiceSupported { get; set; } = SimMedVoice.IsSupported;

    /// <summary>Set while the question about downloading the model is showing.</summary>
    internal bool IsAskingVoiceDownload { get; private set; }

    public bool HasVoiceModel => File.Exists(VoiceModelPath);
    public bool CanUseVoice => CanEdit && VoiceSupported;
    public bool IsDownloadingVoiceModel => _voiceDownload is not null;
    public bool HasVoiceStatus => !string.IsNullOrEmpty(VoiceStatus);

    public string VoiceTipText => IsListening ? "Listening: let go (or click again) to fill the box"
        : "Hold, or click to start and click again to stop, to say a reading or a note into the box you were in (or hold Ctrl+Space)";

    partial void OnVoiceStatusChanged(string value) => OnPropertyChanged(nameof(HasVoiceStatus));
    partial void OnIsListeningChanged(bool value) => OnPropertyChanged(nameof(VoiceTipText));

    /// <summary>The reading or notes box that has focus now (the view tells), or null.</summary>
    internal void SetVoiceField(VoiceField? field)
    {
        if (!IsListening) _voiceField = field;
    }

    internal VoiceField? VoiceFieldNow => _voiceField;

    /// <summary>Starts listening for the box that has focus (the button or Ctrl+Space is held down).</summary>
    [RelayCommand]
    private void StartVoice()
    {
        if (!CanUseVoice || IsListening || IsVoiceBusy || IsClosed) return;
        if (!HasVoiceModel)
        {
            AskVoiceDownload();
            return;
        }
        if (_voiceField is not { } field)
        {
            VoiceStatus = "Click in a reading or notes box first, then hold the microphone.";
            return;
        }
        _voiceRecorder ??= RecorderFactory();
        if (_voiceRecorder is null)
        {
            VoiceStatus = "No microphone.";
            return;
        }
        try
        {
            _voiceRecorder.Start();
        }
        // NAudio throws MmException when no recording device is there or another program holds it.
        catch (NAudio.MmException e)
        {
            LogService.Warn("Voice entry could not open the microphone.", e);
            _voiceRecorder.Dispose();
            _voiceRecorder = null;
            VoiceStatus = "Could not open the microphone. Check that one is connected and allowed for desktop apps in Windows Privacy settings.";
            return;
        }
        _listeningField = field;
        IsListening = true;
        VoiceStatus = $"Listening for {field.Label}…";
        LoadSpeech();
    }

    /// <summary>Stops listening (the button or Ctrl+Space is let go), recognises what was said and fills the box.</summary>
    [RelayCommand]
    private async Task StopVoice()
    {
        if (!IsListening || _voiceRecorder is null || _listeningField is not { } field) return;
        var samples = _voiceRecorder.Stop();
        IsListening = false;
        _listeningField = null;
        if (samples.Length < SimMedVoice.SampleRate / 4)
        {
            VoiceStatus = "Didn't hear anything. Hold the microphone while you speak.";
            return;
        }
        IsVoiceBusy = true;
        VoiceStatus = "Working out what you said…";
        try
        {
            if (_speech is null)
            {
                LoadSpeech();
                try
                {
                    _speech = await _speechLoad!.ConfigureAwait(true);
                }
                finally
                {
                    _speechLoad = null;
                }
            }
            var speech = _speech;
            var heard = await Task.Run(() => speech.TranscribeAsync(samples)).ConfigureAwait(true);
            if (IsClosed) return;
            VoiceStatus = string.IsNullOrWhiteSpace(heard) ? "Didn't catch that. Try again." : field.Fill(heard);
        }
        // The recogniser is native code (whisper.cpp): a missing runtime or a damaged model file must end as a message under the
        // microphone, never as an error the dialog cannot show (item 24).
        catch (DllNotFoundException e)
        {
            RecogniserFailed(e);
        }
        catch (BadImageFormatException e)
        {
            RecogniserFailed(e);
        }
        catch (IOException e)
        {
            RecogniserFailed(e);
        }
        catch (InvalidOperationException e)
        {
            RecogniserFailed(e);
        }
        finally
        {
            IsVoiceBusy = false;
        }
    }

    private void RecogniserFailed(Exception e)
    {
        LogService.Error("Voice entry could not recognise the speech", e);
        _speech?.Dispose();
        _speech = null;
        if (!IsClosed) VoiceStatus = "Voice entry could not start the speech recogniser on this computer. See the log; type the value instead.";
    }

    /// <summary>Loads the model in the background while the physicist is still talking, so it is ready on release.</summary>
    private void LoadSpeech()
    {
        if (_speech is not null || _speechLoad is not null) return;
        var factory = RecognizerFactory;
        var path = VoiceModelPath;
        _speechLoad = Task.Run(() => factory(path));
    }

    /// <summary>Asks first: the model is a large download (as Sim Med's Download voice model button says).</summary>
    private void AskVoiceDownload()
    {
        if (IsAskingVoiceDownload || IsDownloadingVoiceModel) return;
        IsAskingVoiceDownload = true;
        InnerDialog.CreateDialog("Download the voice model?",
                $"Voice entry needs the Whisper voice model ({SimMedVoice.ModelBytesApprox / 1_000_000} MB, downloaded once from Hugging Face; " +
                "Sim Med's voice orders use the same file). Speech is recognised on this computer and never leaves it.")
            .WithPrimaryButton("Download", () =>
            {
                InnerDialog.Close(true);
                IsAskingVoiceDownload = false;
                _ = DownloadVoiceModel();
            })
            .WithCancelButton("Cancel", () =>
            {
                InnerDialog.Close(false);
                IsAskingVoiceDownload = false;
            })
            .Show();
    }

    /// <summary>Downloads the voice model, showing progress under the microphone.</summary>
    internal async Task DownloadVoiceModel()
    {
        if (IsDownloadingVoiceModel || HasVoiceModel || IsClosed) return;
        _voiceDownload = new CancellationTokenSource();
        OnPropertyChanged(nameof(IsDownloadingVoiceModel));
        VoiceDownloadProgress = 0;
        VoiceStatus = "Downloading the voice model…";
        string? problem;
        try
        {
            problem = await DownloadVoice(new Progress<double>(p => VoiceDownloadProgress = p), _voiceDownload.Token, VoiceModelPath).ConfigureAwait(true);
        }
        finally
        {
            _voiceDownload.Dispose();
            _voiceDownload = null;
            OnPropertyChanged(nameof(IsDownloadingVoiceModel));
            OnPropertyChanged(nameof(HasVoiceModel));
        }
        VoiceStatus = problem ?? "Voice model ready. Click in a reading box, then hold the microphone and say the reading.";
    }

    [RelayCommand]
    private void CancelVoiceDownload() => _voiceDownload?.Cancel();

    private void CloseVoice()
    {
        _voiceDownload?.Cancel();
        _voiceRecorder?.Dispose();
        _voiceRecorder = null;
        IsListening = false;
        _speech?.Dispose();
        _speech = null;
        _speechLoad?.ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully) t.Result.Dispose();
        }, TaskScheduler.Default);
        _speechLoad = null;
    }
}
