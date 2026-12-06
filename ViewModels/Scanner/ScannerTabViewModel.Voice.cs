using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.SimRad;

namespace Olympus_2.ViewModels.Scanner;

// The scanner room's voices (D280): the voice model is downloaded once from here; with it, each console speaks its captions.
public sealed partial class ScannerTabViewModel
{
    private CancellationTokenSource? _voiceDownload;
    private KokoroScannerVoice? _voice;

    /// <summary>Where the voice model is (tests point it at a folder of their own).</summary>
    internal string VoiceModelFolder { get; set; } = ScannerVoiceModel.ModelFolder;

    /// <summary>Makes the voice over a model folder (tests pass a fake).</summary>
    internal Func<string, IScannerVoice> VoiceFactory { get; set; } = folder => new KokoroScannerVoice(folder);

    /// <summary>Downloads the model into a folder (tests pass a fake); null when done, else what went wrong.</summary>
    internal Func<IProgress<double>, CancellationToken, string, Task<string?>> DownloadVoice { get; set; } =
        (progress, ct, folder) => ScannerVoiceModel.DownloadAsync(progress, ct, folder: folder);

    [ObservableProperty] private double _voiceDownloadProgress;
    [ObservableProperty] private string _voiceStatus = string.Empty;

    public bool HasVoiceModel => ScannerVoiceModel.IsComplete(VoiceModelFolder);
    public bool CanDownloadVoiceModel => !HasVoiceModel && _voiceDownload is null;
    public bool IsDownloadingVoiceModel => _voiceDownload is not null;

    private IScannerVoice? _voiceInUse;

    /// <summary>The voice the consoles speak with, or null (captions only) before the model is here.</summary>
    public IScannerVoice? RoomVoice
    {
        get
        {
            if (!HasVoiceModel) return null;
            if (_voiceInUse is null)
            {
                _voiceInUse = VoiceFactory(VoiceModelFolder);
                _voice = _voiceInUse as KokoroScannerVoice;
            }
            return _voiceInUse;
        }
    }

    private void VoiceChanged()
    {
        OnPropertyChanged(nameof(HasVoiceModel));
        OnPropertyChanged(nameof(CanDownloadVoiceModel));
        OnPropertyChanged(nameof(IsDownloadingVoiceModel));
        if (_voiceDownload is null) RefreshVoiceStatus();
    }

    /// <summary>Says whether the room has voices, or what the download is.</summary>
    public void RefreshVoiceStatus() => VoiceStatus = HasVoiceModel
        ? "Voices on: the scanner gives breathing commands and the patient answers aloud."
        : $"Captions only. The voice model ({ScannerVoiceModel.ArchiveBytes / 1_000_000} MB, Kokoro) downloads once; speech is made on this computer.";

    [RelayCommand]
    private async Task DownloadVoiceModel()
    {
        if (!CanDownloadVoiceModel) return;
        _voiceDownload = new CancellationTokenSource();
        VoiceDownloadProgress = 0;
        VoiceStatus = "Downloading the voice model…";
        VoiceChanged();
        string? problem = null;
        try
        {
            var progress = new Progress<double>(p => VoiceDownloadProgress = p);
            problem = await DownloadVoice(progress, _voiceDownload.Token, VoiceModelFolder).ConfigureAwait(true);
        }
        finally
        {
            _voiceDownload.Dispose();
            _voiceDownload = null;
            VoiceChanged();
            if (problem is not null) VoiceStatus = problem;
        }
    }

    [RelayCommand]
    private void CancelVoiceDownload() => _voiceDownload?.Cancel();

    private void CloseVoice()
    {
        _voiceDownload?.Cancel();
        _voice?.Dispose();
        _voice = null;
        _voiceInUse = null;
    }
}
