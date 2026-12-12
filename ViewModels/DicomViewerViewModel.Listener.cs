using System;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;

namespace Olympus_2.ViewModels;

// Images received by the DICOM listener (DCM.19): the page shows the listening state and imports each series once it has settled.
public sealed partial class DicomViewerViewModel
{
    private DicomListener? _listener;

    /// <summary>The listener's state for the page header pill: empty while it is off.</summary>
    [ObservableProperty] private string _listenerStatus = string.Empty;

    /// <summary>True while the listener receives images (Info pill); false when off or failed.</summary>
    [ObservableProperty] private bool _isListenerListening;

    /// <summary>True when the listener could not start (Warn pill).</summary>
    [ObservableProperty] private bool _isListenerFailed;

    /// <summary>
    /// Follows <paramref name="listener"/> (the page follows <see cref="DicomListener.Shared"/>; a hosted viewer follows none): its state,
    /// and every settled series, which is imported as if dropped on the page.
    /// </summary>
    public void FollowListener(DicomListener? listener)
    {
        if (_listener is not null)
        {
            _listener.StateChanged -= OnListenerStateChanged;
            _listener.SeriesSettled -= OnListenerSeriesSettled;
        }
        _listener = listener;
        if (listener is not null)
        {
            listener.StateChanged += OnListenerStateChanged;
            listener.SeriesSettled += OnListenerSeriesSettled;
        }
        RefreshListenerState();
    }

    /// <summary>Follows the app's own listener (the sidebar page); returns this page.</summary>
    public DicomViewerViewModel WithSharedListener()
    {
        FollowListener(DicomListener.Shared);
        return this;
    }

    private void OnListenerStateChanged() => Dispatcher.UIThread.Post(RefreshListenerState);

    private void RefreshListenerState()
    {
        if (IsDisposed) return;
        var state = _listener?.State ?? DicomListenerState.Off;
        IsListenerListening = state == DicomListenerState.Listening;
        IsListenerFailed = state == DicomListenerState.Failed;
        ListenerStatus = state == DicomListenerState.Off ? string.Empty : _listener!.StatusText;
    }

    private void OnListenerSeriesSettled(DicomSeriesSettled settled) => Dispatcher.UIThread.Post(() => _ = ImportReceivedAsync(settled));

    /// <summary>Imports a series the listener received (grouped by series as it arrived); nothing while the page is read-only or gone.</summary>
    public async System.Threading.Tasks.Task ImportReceivedAsync(DicomSeriesSettled settled)
    {
        if (IsDisposed || IsReadOnly || IsHosted) return;
        try
        {
            await ImportPathsAsync([settled.SeriesFolder]);
            NotifyUser("DICOM listener", $"Received {settled.InstanceCount} images from a scanner");
        }
        catch (System.IO.IOException e) { LogService.Warn("Could not import a received series.", e); }
        catch (UnauthorizedAccessException e)
        {
            LogService.Warn("Could not import a received series.", e);
        }
    }
}
