using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>A reconstruction job of the study on screen that failed: its name, the error and how it was to be made (null when not known).</summary>
public sealed record FailedReconstruction(string StudyUid, string Name, string Message, ReconstructionSettings? Settings);

/// <summary>
/// The failed-row state of the Reconstructions list (plan step 8.7, addendum §3 States): a reconstruction job that fails (the I-kernel
/// refused the kernel on these pixels, out of memory, a disk error…) leaves a row under the list with its message, <b>Copy Details</b> and
/// <b>Retry</b> (the same settings, queued again) and a dismiss button. Nothing is stored for it: the row lasts while the study is on screen.
/// </summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>How each reconstruction this screen queued is made, by its name (Retry needs them after the job is gone).</summary>
    private readonly Dictionary<string, ReconstructionSettings> _queuedReconstructionSettings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The last failed reconstruction of the study on screen, until it is retried or dismissed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailedReconstruction), nameof(FailedReconstructionTitle), nameof(FailedReconstructionMessage))]
    [NotifyCanExecuteChangedFor(nameof(RetryReconstructionCommand))]
    private FailedReconstruction? _failedReconstruction;

    /// <summary>The failed row shows (a reconstruction of this study failed and was not dismissed).</summary>
    public bool HasFailedReconstruction => FailedReconstruction is { } f && f.StudyUid == _stored?.Uid;

    /// <summary>"SAFIRE-style 3 Br40f failed".</summary>
    public string FailedReconstructionTitle => FailedReconstruction is { } f ? $"{f.Name} failed" : string.Empty;

    /// <summary>The error, as the job reported it.</summary>
    public string FailedReconstructionMessage => FailedReconstruction?.Message ?? string.Empty;

    /// <summary>Called when a job of the study fails: a reconstruction job leaves the failed row.</summary>
    private void RecordJobFailure(SimulationJobInfo info, string error)
    {
        if (_disposed || info.Kind != SimulationJobKind.Reconstruction || _stored?.Uid != info.StudyUid) return;
        var name = info.ReconstructionName ?? "The reconstruction";
        _queuedReconstructionSettings.TryGetValue(name, out var settings);
        FailedReconstruction = new FailedReconstruction(info.StudyUid, name, string.IsNullOrWhiteSpace(error) ? "No reason was given." : error, settings);
    }

    private bool CanRetryReconstruction() => HasFailedReconstruction && FailedReconstruction?.Settings is not null && CanReconstruct();

    /// <summary>Retry (the failed row): the same reconstruction settings, queued again; the row goes.</summary>
    [RelayCommand(CanExecute = nameof(CanRetryReconstruction))]
    private void RetryReconstruction()
    {
        if (FailedReconstruction?.Settings is not { } settings) return;
        if (QueueReconstruction(settings)) FailedReconstruction = null;
    }

    /// <summary>Copy Details (the failed row): the reconstruction, how it was made, the error, the study and its recipe and seed.</summary>
    [RelayCommand]
    private Task CopyReconstructionDetails()
    {
        if (FailedReconstruction is not { } failed) return Task.CompletedTask;
        var lines = new List<string> { $"Study: {Name}", $"Reconstruction: {failed.Name}" };
        if (failed.Settings is { } s) lines.Add($"Settings: {s.MethodText} · {s.ImageText}");
        lines.Add($"Error: {failed.Message}");
        lines.Add("Recipe: " + string.Join(" · ", RecipeParts.Select(p => p.Text)));
        lines.Add($"Seed: {_stored?.Seed.ToString(CultureInfo.InvariantCulture)}");
        var text = string.Join(Environment.NewLine, lines);
        return TryAsync("Copy Details", async () =>
        {
            await CopyToClipboard(text);
            NotifyUser("Copy Details", "The error details are on the clipboard.");
        }, failure: "The details could not be copied.");
    }

    /// <summary>Dismiss (the failed row's ×).</summary>
    [RelayCommand]
    private void DismissFailedReconstruction() => FailedReconstruction = null;
}
