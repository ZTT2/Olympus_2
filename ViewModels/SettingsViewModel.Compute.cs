using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Simulation.Compute;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels;

/// <summary>A choice in Settings › Compute.</summary>
public sealed record ComputeOption(ComputePolicy Policy, string Label, string Description)
{
    public override string ToString() => Label;
}

/// <summary>
/// Settings › Compute (step 7.1): where acquisitions run on this computer — Auto (the GPU when one is available) or CPU only, saved at
/// once — and the GPU's state: the adapter's name, or why there is none, with Try the GPU Again after a failed or lost GPU.
/// Opening the page starts the GPU check in the background when the choice is Auto; the state follows <see cref="ComputeSetup.Changed"/>
/// while the page is open (a GPU lost by a running job shows at once). Leaving the page disposes it, which stops following.
/// </summary>
public partial class SettingsViewModel : IDisposable
{
    private bool _loadingCompute, _followingCompute;

    /// <summary>Auto and CPU only, in menu order.</summary>
    public IReadOnlyList<ComputeOption> ComputeChoices { get; } =
    [
        new(ComputePolicy.Auto, "Auto", "Acquisitions use the GPU when this computer has one that works, otherwise the CPU."),
        new(ComputePolicy.CpuOnly, "CPU only", "Acquisitions always run on the CPU: slower, for comparing results or when the GPU misbehaves."),
    ];

    /// <summary>The choice in effect. Saved at once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ComputeChoiceDescription))]
    private ComputeOption? _computeChoice;

    public string ComputeChoiceDescription => ComputeChoice?.Description ?? string.Empty;

    /// <summary>"GPU: NVIDIA GeForce RTX 5080 (D3D12)", "Checking the GPU…" or why the GPU is not used.</summary>
    [ObservableProperty] private string _gpuStatusText = string.Empty;

    /// <summary>The GPU failed, timed out, crashed an earlier check or was lost: the user may try it again.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TryGpuAgainCommand))]
    private bool _canTryGpuAgain;

    /// <summary>The GPU check the page started (tests await it).</summary>
    internal Task ComputeProbeTask { get; private set; } = Task.CompletedTask;

    /// <summary>Stops following the compute state (the page was left).</summary>
    public void Dispose()
    {
        if (_followingCompute) ComputeSetup.Changed -= OnComputeChanged;
        _followingCompute = false;
        GC.SuppressFinalize(this);
    }

    private void LoadComputeSettings()
    {
        if (!_followingCompute)
        {
            ComputeSetup.Changed += OnComputeChanged;
            _followingCompute = true;
        }
        _loadingCompute = true;
        ComputeChoice = ComputeChoices.FirstOrDefault(c => c.Policy == ComputeSetup.Policy) ?? ComputeChoices[0];
        _loadingCompute = false;
        RefreshCompute();
        if (ComputeSetup.Policy == ComputePolicy.Auto) ComputeProbeTask = RefreshWhenDone(ComputeSetup.StartProbe());
    }

    partial void OnComputeChoiceChanged(ComputeOption? value)
    {
        if (_loadingCompute || value is null) return;
        if (!ComputeSetup.SetPolicy(value.Policy))
        {
            NotifyUser("Settings", "The compute choice could not be saved; it applies until Olympus closes.", success: false);
        }
        else
        {
            NotifyUser("Settings", value.Policy == ComputePolicy.CpuOnly ? "Acquisitions run on the CPU." : "Acquisitions use the GPU when one is available.");
        }
        RefreshCompute();
        if (value.Policy == ComputePolicy.Auto) ComputeProbeTask = RefreshWhenDone(ComputeSetup.StartProbe());
    }

    [RelayCommand(CanExecute = nameof(CanTryGpuAgain))]
    private Task TryGpuAgain()
    {
        var probing = ComputeSetup.TryAgain();
        RefreshCompute();
        ComputeProbeTask = RefreshWhenDone(probing);
        return ComputeProbeTask;
    }

    private async Task RefreshWhenDone(Task probing)
    {
        await probing;
        RefreshCompute();
    }

    /// <summary>The compute state changed (on any thread): refresh on the UI thread.</summary>
    private void OnComputeChanged()
    {
        if (Dispatcher.UIThread.CheckAccess()) RefreshCompute();
        else Dispatcher.UIThread.Post(RefreshCompute);
    }

    private void RefreshCompute()
    {
        var state = ComputeSetup.State;
        GpuStatusText = state == GpuState.Ready ? $"GPU: {ComputeSetup.StatusText}" : ComputeSetup.StatusText;
        CanTryGpuAgain = (state is GpuState.Unavailable or GpuState.TurnedOff) && ComputeSetup.Policy == ComputePolicy.Auto;
    }
}
