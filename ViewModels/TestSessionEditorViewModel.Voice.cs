using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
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

    /// <summary>The Data Entry reading cell, or null.</summary>
    public PageCellViewModel? PageCell => _pageCell;

    /// <summary>The number boxes after this one in its row (the test's next readings, or the page row's next cells): a dictated sequence fills them (TST.11).</summary>
    public IReadOnlyList<VoiceField> Following { get; private init; } = [];

    /// <summary>This field with the boxes a dictated sequence goes on into.</summary>
    public VoiceField WithFollowing(IReadOnlyList<VoiceField> following) =>
        new(Label, Reading, _getNotes, _setNotes) { _pageCell = _pageCell, _pageText = _pageText, Following = following };

    /// <summary>True for a box that takes a number (a reading or a page reading cell).</summary>
    public bool TakesNumber => Reading is not null || _pageCell is not null;

    /// <summary>Puts what was heard in the field: a reading takes the number in it, notes get it added at the end. Returns what to show.</summary>
    public string Fill(string heard)
    {
        var text = heard.Trim().TrimEnd('.');
        // TST.11: a whole row said at once ("twelve point one, twelve point three") goes into this box and the ones after it.
        if (TakesNumber && Following.Count > 0 && SpokenSequence.Parse(text) is { Count: > 1 } sequence)
        {
            var boxes = new[] { this }.Concat(Following.Where(f => f.TakesNumber)).ToList();
            var filled = new List<string>();
            for (var i = 0; i < sequence.Count && i < boxes.Count; i++)
                filled.Add(boxes[i].Put(sequence[i]));
            var extra = sequence.Count > boxes.Count ? $" {(sequence.Count - boxes.Count).Plural("number")} left over: the row has no more boxes." : string.Empty;
            return $"Filled {filled.Count.Plural("box", "boxes")}: {string.Join(", ", filled)} (heard \"{text}\").{extra}";
        }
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

    /// <summary>Puts one number of a sequence in this box (a box that can't be changed keeps its value); returns the value shown.</summary>
    private string Put(decimal value)
    {
        var shown = value.ToString(CultureInfo.CurrentCulture);
        if (_pageCell is { } cell)
        {
            if (!cell.CanEdit) return $"{Label} unchanged";
            cell.Text = shown;
            cell.Leave();
            return cell.Text ?? shown;
        }
        if (Reading is { CanEdit: true } reading) reading.Value = shown;
        return shown;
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
        if (!IsListening) _voiceField = field is null ? null : field.WithFollowing(FollowingBoxes(field));
    }

    /// <summary>
    /// The number boxes after <paramref name="field"/> in its row (TST.11): the test's next readings (across its inputs) for a reading,
    /// the next cells of its table row for a page cell.
    /// </summary>
    private IReadOnlyList<VoiceField> FollowingBoxes(VoiceField field)
    {
        if (field.Reading is { } reading)
        {
            var all = reading.Input.Entry.Inputs.SelectMany(i => i.Readings).ToList();
            var at = all.IndexOf(reading);
            return at < 0 ? [] : all.Skip(at + 1).Select(VoiceField.ForReading).ToList();
        }
        if (field.PageCell is { } cell)
            foreach (var row in InputPages.SelectMany(p => p.Tables).SelectMany(t => t.Rows))
            {
                var at = IndexOf(row.Cells, cell);
                if (at >= 0) return row.Cells.Skip(at + 1).Select(VoiceField.ForPageCell).OfType<VoiceField>().ToList();
            }
        return [];

        static int IndexOf(IReadOnlyList<PageCellViewModel> cells, PageCellViewModel cell)
        {
            for (var i = 0; i < cells.Count; i++) if (ReferenceEquals(cells[i], cell)) return i;
            return -1;
        }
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
