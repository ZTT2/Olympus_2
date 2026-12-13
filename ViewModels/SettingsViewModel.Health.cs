using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Settings › About Olympus › Computer health (SET.16): data folder writable, free disk space, GPU, last backup and sync age, each
/// with a fix hint. Read when About is first opened and on Check Again; nothing is changed.
/// </summary>
public partial class SettingsViewModel
{
    /// <summary>Reads the facts; tests give their own.</summary>
    internal Func<HealthCheckFacts> ReadHealthFacts { get; set; } = () => ComputerHealth.Read();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HealthSummary))]
    private IReadOnlyList<HealthCheckItem> _healthItems = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckHealthCommand))]
    [NotifyPropertyChangedFor(nameof(HealthSummary))]
    private bool _isCheckingHealth;

    /// <summary>"All 5 checks are fine." or "2 need attention."</summary>
    public string HealthSummary
    {
        get
        {
            if (IsCheckingHealth) return "Checking…";
            if (HealthItems.Count == 0) return "Not checked yet.";
            var needs = HealthItems.Count(i => i.Tone is Controls.StatusBadgeCell.Warn or Controls.StatusBadgeCell.Bad);
            return needs == 0 ? "Nothing needs attention." : $"{needs} {(needs == 1 ? "check needs" : "checks need")} attention.";
        }
    }

    private bool CanCheckHealth() => !IsCheckingHealth;

    /// <summary>Check Again: reads the facts off the UI thread and shows each line.</summary>
    [RelayCommand(CanExecute = nameof(CanCheckHealth))]
    private async Task CheckHealth()
    {
        if (IsCheckingHealth) return;
        IsCheckingHealth = true;
        try
        {
            var read = ReadHealthFacts;
            var facts = await Loader.Heavy(() => read());
            HealthItems = ComputerHealth.Evaluate(facts);
        }
        finally
        {
            IsCheckingHealth = false;
        }
    }
}
