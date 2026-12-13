using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;
using Olympus_2.Models.Qc;


namespace Olympus_2.ViewModels;

/// <summary>
/// A QC check's procedure card (QC.13) where a value is recorded: its numbered steps and, once the card is opened, its
/// reference photo (the check's first picture file, <see cref="QcProcedure.Photo"/>). Folded by default: opening it is the
/// option, so the row looks as before for anyone who does not need it.
/// </summary>
public sealed partial class QcProcedureCard : ViewModelBase
{
    /// <summary>The width the reference photo is decoded to.</summary>
    private const int PhotoWidth = 480;

    private readonly int? _checkId;
    private bool _photoRead;

    public QcProcedureCard(QcCheck check)
    {
        _checkId = check.Id;
        var steps = new List<string>();
        var number = 1;
        foreach (var step in check.ProcedureSteps) steps.Add($"{number++}. {step}");
        Steps = steps;
    }

    /// <summary>"1. Centre the phantom at isocentre", one per step.</summary>
    public IReadOnlyList<string> Steps { get; }

    public bool HasSteps => Steps.Count > 0;

    /// <summary>The card is unfolded: the photo is read the first time.</summary>
    [ObservableProperty] private bool _isOpen;

    partial void OnIsOpenChanged(bool value)
    {
        if (value) _ = ReadPhotoAsync();
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPhoto))]
    private Bitmap? _photo;

    public bool HasPhoto => Photo is not null;

    /// <summary>Reads the reference photo once (none for an unsaved check or a check without a picture). A failure leaves no photo.</summary>
    public async Task ReadPhotoAsync()
    {
        if (_photoRead || _checkId is not { } id) return;
        _photoRead = true;
        Bitmap? bitmap = null;
        if (await AttemptAsync(async () => bitmap = await Loader.Heavy(() =>
            {
                if (QcProcedure.Photo(id) is not { } file || RecordAttachments.Data(file.Id) is not { } bytes) return (Bitmap?)null;
                using var stream = new MemoryStream(bytes);
                return Bitmap.DecodeToWidth(stream, PhotoWidth);
            }), "The reference photo could not be read.") is null)
            Photo = bitmap;
    }
}
