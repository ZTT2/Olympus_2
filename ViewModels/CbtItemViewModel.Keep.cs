using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;

namespace Olympus_2.ViewModels;

/// <summary>A section kept on this computer (CBT.18): the Ready pill once all its files are here, else how many are still to come.</summary>
public sealed partial class CbtItemViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsReady), nameof(ShowsKeptMissing), nameof(KeptMissingText), nameof(KeepTip))]
    private bool _isKept;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsReady), nameof(ShowsKeptMissing), nameof(KeptMissingText), nameof(KeepTip))]
    private CbtKeepState _keepState;

    /// <summary>Kept, and every file is on this computer.</summary>
    public bool ShowsReady => IsSection && IsKept && KeepState.IsReady;

    /// <summary>Kept, but some files are still to download.</summary>
    public bool ShowsKeptMissing => IsSection && IsKept && !KeepState.IsReady;

    /// <summary>"2 files to download".</summary>
    public string KeptMissingText => $"{KeepState.Missing.Plural("file")} to download";

    public string KeepTip => !IsKept ? string.Empty
        : KeepState.IsReady ? $"Kept on this computer: all {KeepState.Files.Plural("file")} are here, so it opens without a connection"
        : $"Kept on this computer: {KeepState.Present} of {KeepState.Files} files are here; the rest download with the next sync or offline pack";
}
