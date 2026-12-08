using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;

namespace Olympus_2.ViewModels;

// Send to reading (glossary): a measurement's value goes into the focused reading of the open testing dialog.
public sealed partial class DicomViewerViewModel
{
    private FocusedReadingService _focusedReadings = FocusedReadingService.Shared;

    /// <summary>The app-wide focused reading the viewer sends to; tests give their own.</summary>
    public FocusedReadingService FocusedReadings
    {
        get => _focusedReadings;
        set
        {
            if (ReferenceEquals(_focusedReadings, value)) return;
            _focusedReadings.Changed -= OnFocusedReadingChanged;
            _focusedReadings = value;
            _focusedReadings.Changed += OnFocusedReadingChanged;
            OnFocusedReadingChanged();
        }
    }

    /// <summary>True while a testing dialog has a focused reading that takes a value.</summary>
    public bool CanSendToReading => FocusedReadings.CanSend;

    /// <summary>The Send to reading tooltip: where the value goes, or "Click a reading in the testing dialog first".</summary>
    public string SendToReadingTip => FocusedReadings.Tip;

    private void OnFocusedReadingChanged()
    {
        OnPropertyChanged(nameof(CanSendToReading));
        OnPropertyChanged(nameof(SendToReadingTip));
        SendAnnotationToReadingCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Enters <paramref name="value"/> of <paramref name="annotation"/> in the focused reading; the target then moves on to the
    /// next reading as Enter does. Says what was entered where in the status line; false when nothing could be entered.
    /// </summary>
    public bool SendToReading(ViewerPaneViewModel pane, Annotation annotation, MeasurementValue value)
    {
        var what = annotation.Label.Length > 0 ? annotation.Label : annotation.Kind.ToString();
        var source = pane.HasSeries
            ? $"{pane.Title}, slice {pane.SliceIndex + 1}, {what} {value.Name.ToLowerInvariant()}"
            : $"{what} {value.Name.ToLowerInvariant()}";
        if (FocusedReadings.Send(value.Value, source) is not { } sent)
        {
            StatusText = FocusedReadingService.NoReadingTip;
            return false;
        }
        StatusText = $"Sent {value.Caption(CultureInfo.CurrentCulture)} to {sent.Filled.Description}"
                     + (sent.Next is { } next ? $". Next: {next.Description}" : ". That was the last reading.");
        return true;
    }

    /// <summary>The Measurements tab's Send button with one value: sends the measurement's first value (its mean, length or angle).</summary>
    [RelayCommand(CanExecute = nameof(CanSendAnnotation))]
    private void SendAnnotationToReading(Annotation? annotation)
    {
        if (annotation is { Values.Count: > 0 }) SendToReading(ActivePane, annotation, annotation.Values[0]);
    }

    private bool CanSendAnnotation(Annotation? annotation) => CanSendToReading && annotation is null or { Values.Count: > 0 };
}
