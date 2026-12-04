using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Voice orders (D158): the mic button beside the order bar records while on; pressing it again stops, recognises the
/// speech offline and puts the text in the order bar for the instructor to check and run with Enter. Never runs an
/// order by itself. The model is downloaded once from Prepare › Devices.
/// </summary>
public sealed partial class SimMedViewModel
{
    private IVoiceRecorder? _voiceRecorder;
    private ISpeechToText? _speech;
    private Task<ISpeechToText>? _speechLoad;
    private CancellationTokenSource? _voiceDownload;

    [ObservableProperty] private bool _isListening;
    [ObservableProperty] private bool _isVoiceBusy;
    [ObservableProperty] private double _voiceDownloadProgress;
    [ObservableProperty] private string _voiceStatus = string.Empty;

    /// <summary>Makes the microphone (tests pass a fake).</summary>
    internal Func<IVoiceRecorder?> RecorderFactory { get; set; } = SimMedVoice.CreateRecorder;

    /// <summary>Makes the recogniser over a model file (tests pass a fake).</summary>
    internal Func<string, ISpeechToText> RecognizerFactory { get; set; } = SimMedVoice.CreateRecognizer;

    /// <summary>Where the model is (tests point it at a file of their own).</summary>
    internal string VoiceModelPath { get; set; } = SimMedVoice.ModelPath;

    /// <summary>Whether this computer can take voice orders at all (Windows, for now).</summary>
    internal bool VoiceSupported { get; set; } = SimMedVoice.IsSupported;

    public bool HasVoiceModel => System.IO.File.Exists(VoiceModelPath);
    public bool CanTalk => VoiceSupported && HasVoiceModel && !IsVoiceBusy;
    public bool CanDownloadVoiceModel => VoiceSupported && !HasVoiceModel && _voiceDownload is null;
    public bool IsDownloadingVoiceModel => _voiceDownload is not null;

    public string VoiceTipText => !VoiceSupported ? "Voice orders need Windows for now."
        : !HasVoiceModel ? "Voice orders: download the voice model in Prepare › Devices first."
        : IsListening ? "Listening. Press again to stop; the words go into the order bar."
        : "Voice order: press, say the order, press again. Check it, then press Enter.";

    partial void OnIsListeningChanged(bool value) => VoiceChanged();
    partial void OnIsVoiceBusyChanged(bool value) => VoiceChanged();

    private void VoiceChanged()
    {
        OnPropertyChanged(nameof(HasVoiceModel));
        OnPropertyChanged(nameof(CanTalk));
        OnPropertyChanged(nameof(CanDownloadVoiceModel));
        OnPropertyChanged(nameof(IsDownloadingVoiceModel));
        OnPropertyChanged(nameof(VoiceTipText));
        if (string.IsNullOrEmpty(VoiceStatus)) RefreshVoiceStatus();
    }

    private void RefreshVoiceStatus() => VoiceStatus =
        !VoiceSupported ? "Voice orders need Windows for now."
        : HasVoiceModel ? "Ready. Press the microphone beside the order bar, say the order, press it again."
        : $"The voice model isn't on this computer yet ({SimMedVoice.ModelBytesApprox / 1_000_000} MB, downloaded once from Hugging Face). Speech stays on this computer.";

    /// <summary>Starts listening, or stops and recognises what was said.</summary>
    [RelayCommand]
    private async Task Talk()
    {
        if (IsDisposed || !CanTalk) return;
        if (!IsListening)
        {
            _voiceRecorder ??= RecorderFactory();
            if (_voiceRecorder is null)
            {
                VoiceStatus = "No microphone.";
                return;
            }
            _voiceRecorder.Start();
            IsListening = true;
            LoadSpeech();
            return;
        }

        var samples = _voiceRecorder!.Stop();
        IsListening = false;
        if (samples.Length < SimMedVoice.SampleRate / 4)
        {
            VoiceStatus = "Didn't hear anything. Press, speak, then press again.";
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
                if (IsDisposed) return;
            }
            var heard = await Task.Run(() => _speech.TranscribeAsync(samples)).ConfigureAwait(true);
            var text = VoiceOrderText.Clean(heard);
            if (IsDisposed) return;
            if (text.Length == 0)
            {
                VoiceStatus = "Didn't catch that. Try again.";
                return;
            }
            OrderText = text;
            VoiceStatus = $"Heard \"{text}\". Check it in the order bar, then press Enter.";
        }
        finally
        {
            IsVoiceBusy = false;
        }
    }

    /// <summary>Loads the model in the background while the instructor is still talking, so it is ready on stop.</summary>
    private void LoadSpeech()
    {
        if (_speech is not null || _speechLoad is not null) return;
        var factory = RecognizerFactory;
        var path = VoiceModelPath;
        _speechLoad = Task.Run(() => factory(path));
    }

    [RelayCommand]
    private async Task DownloadVoiceModel()
    {
        if (IsDisposed || !CanDownloadVoiceModel) return;
        _voiceDownload = new CancellationTokenSource();
        VoiceDownloadProgress = 0;
        VoiceStatus = "Downloading the voice model…";
        VoiceChanged();
        try
        {
            var progress = new Progress<double>(p => VoiceDownloadProgress = p);
            var problem = await SimMedVoice.DownloadModelAsync(progress, _voiceDownload.Token, target: VoiceModelPath).ConfigureAwait(true);
            VoiceStatus = problem ?? "Voice model ready. Press the microphone beside the order bar to talk.";
        }
        finally
        {
            _voiceDownload.Dispose();
            _voiceDownload = null;
            VoiceChanged();
        }
    }

    [RelayCommand]
    private void CancelVoiceDownload() => _voiceDownload?.Cancel();

    private void CloseVoice()
    {
        _voiceDownload?.Cancel();
        _voiceRecorder?.Dispose();
        _voiceRecorder = null;
        _speech?.Dispose();
        _speech = null;
        _speechLoad?.ContinueWith(t =>
        {
            if (t.IsCompletedSuccessfully) t.Result.Dispose();
        }, TaskScheduler.Default);
        _speechLoad = null;
    }
}
