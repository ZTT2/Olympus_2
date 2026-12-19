using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>*Edit details* of an image series: scan setting, description and notes (audited by the manager).</summary>
public sealed partial class ImageSeriesDetailsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly ImageSeries _series;

    public ImageSeriesDetailsViewModel(DialogManager dialog, ImageSeries series)
    {
        _dialog = dialog;
        _series = series;
        _scanSetting = series.ScanSetting;
        _description = series.Description;
        _notes = series.Notes;
        _isSignedTest = ImageSeriesManager.IsLinkedToSignedSession(series.Id);
        ScanSettingOptions = ImageSeriesManager.ForUnit(series.UnitId).Select(s => s.ScanSetting)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(s => s, StringComparer.CurrentCultureIgnoreCase).ToList();
        try
        {
            RecycledFindings = RecycledImageGuard.CheckStored(series.Id, includeAcknowledged: true).Select(f => f.Text).ToList();
            _storedRecycleNote = ImageSeriesManager.RecycleNoteOf(series.Id);
            _recycleNote = _storedRecycleNote;
        }
        catch (SqliteException)
        {
            RecycledFindings = Array.Empty<string>();   // the guard is a hint: the details still open
        }
        Subtitle = $"{series.KindText} · {(series.AcquisitionDate ?? series.CreatedAt).ToIsoDay()} · {series.ImageCount} images";
    }

    public string Subtitle { get; }

    /// <summary>What the recycled image guard finds about this series (B4.13); empty when nothing.</summary>
    public IReadOnlyList<string> RecycledFindings { get; } = Array.Empty<string>();

    public bool HasRecycledFindings => RecycledFindings.Count > 0;

    private readonly string? _storedRecycleNote;

    /// <summary>The note that acknowledges the recycled image warning; saved with the other details.</summary>
    [ObservableProperty] private string? _recycleNote;
    public IReadOnlyList<string> ScanSettingOptions { get; }

    private readonly bool _isSignedTest;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAmendmentReason))]
    private string _scanSetting;

    /// <summary>The series is linked to a signed test: renaming its scan setting needs an amendment reason (M03-4).</summary>
    public bool ShowAmendmentReason => _isSignedTest && !string.Equals(ScanSetting?.Trim(), _series.ScanSetting, StringComparison.Ordinal);

    [ObservableProperty] private string? _amendmentReason;
    [ObservableProperty] private string? _amendmentReasonError;

    partial void OnAmendmentReasonChanged(string? value) => AmendmentReasonError = null;
    [ObservableProperty] private string? _description;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private string? _validationMessage;

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _scanSettingError;

    partial void OnScanSettingChanged(string value) => ScanSettingError = null;

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = ScanSettingError = AmendmentReasonError = null;
        if (string.IsNullOrWhiteSpace(ScanSetting))
        {
            ValidationMessage = ScanSettingError = "Enter a scan setting.";
            return;
        }
        if (ShowAmendmentReason && string.IsNullOrWhiteSpace(AmendmentReason))
        {
            ValidationMessage = AmendmentReasonError = "Enter an amendment reason: this test is signed.";
            return;
        }
        try
        {
            ImageSeriesManager.UpdateDetails(_series.Id, ScanSetting.Trim(), Description.NullIfBlank(), Notes.NullIfBlank(),
                ShowAmendmentReason ? AmendmentReason!.Trim() : null);
            if (HasRecycledFindings && !string.IsNullOrWhiteSpace(RecycleNote) && RecycleNote.Trim() != _storedRecycleNote?.Trim())
                ImageSeriesManager.AcknowledgeRecycled(_series.Id, RecycleNote);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or ArgumentException or SqliteException)
        {
            ValidationMessage = e.Message;
            return;
        }
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });

}
