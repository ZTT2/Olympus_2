using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Views;

namespace Olympus_2.ViewModels;

/// <summary>
/// One record in a Daily QC check's history, with the image series attached to it. The commands live on the row so the
/// row's menu (a flyout outside the page's visual tree) can reach them.
/// </summary>
public sealed partial class QcHistoryRow : ObservableObject
{
    private readonly QualityControlViewModel? _owner;

    public QcHistoryRow(QcRecord record, IReadOnlyList<ImageSeries> images, QualityControlViewModel? owner = null)
    {
        Record = record;
        Images = images;
        _owner = owner;
    }

    public QcRecord Record { get; }
    public IReadOnlyList<ImageSeries> Images { get; }
    public int ImageCount => Images.Count;
    public bool HasImages => Images.Count > 0;
    public bool IsPass => Record.Status == QualityControl.Pass;
    public bool IsFail => Record.Status == QualityControl.Fail;
    public bool IsOtherStatus => !IsPass && !IsFail;
    public bool CanAttach => _owner?.CanEdit == true && !HasImages;

    /// <summary>The record is on the day picked in the QC page's day grid (its history row is highlighted).</summary>
    [ObservableProperty] private bool _isHighlighted;

    [RelayCommand]
    private Task AttachFiles() => _owner?.AttachImageSeries(this, folder: false) ?? Task.CompletedTask;

    [RelayCommand]
    private Task AttachFolder() => _owner?.AttachImageSeries(this, folder: true) ?? Task.CompletedTask;

    /// <summary>*Open images*: the first series attached to this record.</summary>
    [RelayCommand]
    private Task OpenImages() => Images.FirstOrDefault() is { } series ? DicomViewerWindow.OpenAsync(series) : Task.CompletedTask;
}

// Daily QC: attach an image series (e.g. the daily water scan) to a record.
public partial class QualityControlViewModel
{
    /// <summary>*Attach image series…*: picks files (or a folder), then saves a test series linked to the QC record.</summary>
    internal Task AttachImageSeries(QcHistoryRow row, bool folder)
    {
        if (!CanEdit) return Task.CompletedTask;
        var context = new SaveSeriesContext(row.Record.UnitId, null, SeriesKinds.Test, QcRecordId: row.Record.Id);
        return ImageSeriesPicker.AddAsync(Dialog, context, folder, _ => LoadHistory(), (_, message, success) => NotifyUser("QC", message, success));
    }
}
