using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Imaging;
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
        Subtitle = $"{series.KindText} · {(series.AcquisitionDate ?? series.CreatedAt).ToIsoDay()} · {series.ImageCount} images";
    }

    public string Subtitle { get; }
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

    public bool Saved { get; private set; }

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
            ImageSeriesManager.UpdateDetails(_series.Id, ScanSetting.Trim(), Blank(Description), Blank(Notes),
                ShowAmendmentReason ? AmendmentReason!.Trim() : null);
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or ArgumentException or SqliteException)
        {
            ValidationMessage = e.Message;
            return;
        }
        Saved = true;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
