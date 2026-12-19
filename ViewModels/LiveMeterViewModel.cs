using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services.Meters;

namespace Olympus_2.ViewModels;

/// <summary>
/// The live meter link panel of the testing dialog (B3.27, b2 #12): connects to a meter and enters each exposure's value in the focused
/// reading (the one the DICOM Viewer's Send to reading uses), then moves on to the next reading as Enter does. Which value goes in is
/// <see cref="LiveMeterRouting.Pick"/>'s choice; a value that does not fit is not entered and the panel says why.
/// </summary>
public sealed partial class LiveMeterViewModel : ObservableObject
{
    public const int DefaultBaudRate = 9600;
    public static IReadOnlyList<int> BaudRates { get; } = [1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200];

    private readonly Func<FocusedReadingService> _readings;
    private readonly Func<MeterDriverKind, string?, int, IMeterDriver> _create;
    private CancellationTokenSource? _cancel;
    private IMeterDriver? _driver;

    public LiveMeterViewModel(Func<FocusedReadingService> readings, Func<MeterDriverKind, string?, int, IMeterDriver>? create = null)
    {
        _readings = readings;
        _create = create ?? MeterDrivers.Create;
        _kind = Kinds[0];
        RefreshPorts();
    }

    public IReadOnlyList<MeterDriverKind> Kinds => MeterDrivers.Kinds;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(KindNote), nameof(UsesPort))] [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    private MeterDriverKind _kind;

    public string KindNote => Kind.Note;
    public bool UsesPort => Kind.UsesPort;

    [ObservableProperty] private IReadOnlyList<string> _ports = [];
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(ConnectCommand))] private string? _port;
    [ObservableProperty] private int _baudRate = DefaultBaudRate;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsDisconnected))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand))]
    private bool _isConnected;

    public bool IsDisconnected => !IsConnected;

    /// <summary>What the link is doing or why it stopped.</summary>
    [ObservableProperty] private string _status = "Not connected.";

    /// <summary>The last exposure the meter sent ("kV 81.2 · Dose 1.234 mGy · Time 100.1 ms at 10:42:07").</summary>
    [ObservableProperty] private string? _lastExposure;

    /// <summary>Where the next value goes, or what to do first.</summary>
    public string TargetText => _readings().Tip;

    public bool CanConnect => !IsConnected && Kind.IsAvailable && (!Kind.UsesPort || !string.IsNullOrWhiteSpace(Port));

    [RelayCommand]
    private void RefreshPorts()
    {
        Ports = SerialMeterDriver.PortNames();
        if (Port is null || !Ports.Contains(Port)) Port = Ports.Count > 0 ? Ports[0] : null;
    }

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task Connect()
    {
        _cancel = new CancellationTokenSource();
        var cancel = _cancel.Token;
        _driver = _create(Kind, Port, BaudRate);
        IsConnected = true;
        Status = $"Connected to {_driver.Name}. Click a reading, then make an exposure.";
        try
        {
            await foreach (var exposure in _driver.ReadAsync(cancel).ConfigureAwait(false))
                await Dispatcher.UIThread.InvokeAsync(() => Deliver(exposure));
            await Dispatcher.UIThread.InvokeAsync(() => Stopped("The meter stopped sending."));
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            await Dispatcher.UIThread.InvokeAsync(() => Stopped("Disconnected."));
        }
        catch (UnauthorizedAccessException)
        {
            await Dispatcher.UIThread.InvokeAsync(() => Stopped("The port is in use by another program."));
        }
        catch (NotSupportedException e) { await Failed(e); }
        catch (System.IO.IOException e) { await Failed(e); }
        catch (InvalidOperationException e) { await Failed(e); }
        catch (ArgumentException e) { await Failed(e); }
    }

    /// <summary>The link stopped on an error: the panel shows its message.</summary>
    private async Task Failed(Exception e) => await Dispatcher.UIThread.InvokeAsync(() => Stopped(e.Message));

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private void Disconnect() => _cancel?.Cancel();

    /// <summary>Stops the link (the testing dialog closed).</summary>
    public void Close()
    {
        _cancel?.Cancel();
        if (_driver is { } driver) _ = driver.DisposeAsync().AsTask();
        _driver = null;
    }

    private void Stopped(string why)
    {
        IsConnected = false;
        Status = why;
        Close();
    }

    /// <summary>Enters <paramref name="exposure"/>'s value in the focused reading (UI thread; tests call it directly).</summary>
    internal void Deliver(MeterExposure exposure)
    {
        LastExposure = $"{MeterLine.Describe(exposure.Readings)} at {exposure.At.ToString("T", CultureInfo.CurrentCulture)}";
        var readings = _readings();
        if (readings.Current is not { CanFill: true } target)
        {
            Status = "Exposure received. " + FocusedReadingService.NoReadingTip + " to enter the next one.";
            return;
        }
        var label = target.Reading is { } r ? r.Input.Label : target.Cell?.Label;
        var pick = LiveMeterRouting.Pick(exposure.Readings, target.Unit, label);
        if (pick.Value is not { } value)
        {
            Status = $"Not entered in {target.Description}: {pick.Problem}";
            return;
        }
        var sent = readings.Send(value, $"{_driver?.Name ?? "meter"}, {pick.Reading!.Name}", "From meter");
        Status = sent is null ? "Not entered: the reading cannot take a value." : $"Entered {sent.Text} in {sent.Filled.Description}.";
        OnPropertyChanged(nameof(TargetText));
    }

    /// <summary>The focused reading changed: the target line follows it.</summary>
    internal void TargetChanged() => OnPropertyChanged(nameof(TargetText));
}
