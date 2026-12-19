using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Administration › Practice › Benchmark Commons (B3.34, experimental): the switch (off by default), the commons address and key, and
/// Send Now. Administrators only (the Administration page and <see cref="FleetCommons.Save"/> both check). Nothing is sent while it is off.
/// </summary>
public sealed partial class BenchmarkCommonsSettingsViewModel : ViewModelBase
{
    private readonly BenchmarkCommonsClient _client;
    private bool _loading;

    public BenchmarkCommonsSettingsViewModel(BenchmarkCommonsClient? client = null) => _client = client ?? new BenchmarkCommonsClient();

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private string? _address;
    [ObservableProperty] private string? _key;
    [ObservableProperty] private string? _message;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SendNowCommand))] private bool _isSending;

    public string LastSentText => FleetCommons.LastSent() is { } when ? "Last sent " + when.ToLocalTime().ToString("d MMM yyyy HH:mm") : "Not sent yet.";

    public void Load()
    {
        _loading = true;
        var s = FleetCommons.Read();
        Enabled = s.Enabled;
        Address = s.Address;
        Key = s.Key;
        _loading = false;
        Message = null;
        OnPropertyChanged(nameof(LastSentText));
    }

    partial void OnEnabledChanged(bool value) => Save();

    [RelayCommand]
    private void SaveAddress() => Save();

    private void Save()
    {
        if (_loading) return;
        try
        {
            FleetCommons.Save(new CommonsSettings(Enabled, Address, Key));
            Message = Enabled && !new CommonsSettings(Enabled, Address, Key).CanSend
                ? "On, but nothing is sent until an https address and the commons key are set."
                : Enabled ? "On. Send Now sends the anonymised results; units then show their percentile on the Compare tab." : "Off. Nothing is sent.";
        }
        catch (UnauthorizedAccessException e)
        {
            Message = e.Message;
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            Message = "Could not save the benchmark commons setting.";
        }
    }

    private bool CanSendNow() => !IsSending;

    [RelayCommand(CanExecute = nameof(CanSendNow))]
    private async Task SendNow()
    {
        IsSending = true;
        try
        {
            var settings = FleetCommons.Read();
            var today = DateTime.Today;
            var result = await Task.Run(() => _client.SendAsync(settings, settings.CanSend ? FleetCommons.PracticeKey() : string.Empty,
                () => FleetCommons.Groups(FleetCommons.ReadResults(today))));
            if (result.Outcome == CommonsOutcome.Sent) FleetCommons.MarkSent(DateTime.UtcNow);
            Message = result.Message;
            OnPropertyChanged(nameof(LastSentText));
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            Message = "Could not send to the benchmark commons.";
        }
        finally
        {
            IsSending = false;
        }
    }
}
