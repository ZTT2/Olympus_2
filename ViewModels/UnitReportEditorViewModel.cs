using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Attach a report file (survey, acceptance test …) to a unit. The file is copied into Olympus.</summary>
public partial class UnitReportEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Units _unit;

    public UnitReportEditorViewModel(DialogManager dialog, Units unit)
    {
        _dialog = dialog;
        _unit = unit;
    }

    public string DialogTitle => "Add Report";

    public string Subtitle =>
        $"Attach a report to the {ExportService.UnitLabel(_unit)}. The file is copied into Olympus, and client " +
        "accounts assigned to this site can view it.";

    public IReadOnlyList<string> ReportTypes => UnitReportTypes.All;

    [ObservableProperty] private string? _title;
    [ObservableProperty] private string _reportType = UnitReportTypes.All[0];
    /// <summary>The report's date; null for none.</summary>
    [ObservableProperty] private DateTime? _reportDate = DateTime.Today;
    [ObservableProperty] private string? _notes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileDisplay), nameof(HasFile))]
    private string? _file;

    public bool HasFile => File is not null;
    public string FileDisplay => File ?? "No file chosen";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _fileError;
    [ObservableProperty] private string? _titleError;

    partial void OnFileChanged(string? value) => FileError = null;
    partial void OnTitleChanged(string? value) => TitleError = null;

    public UnitReport? Result { get; private set; }

    /// <summary>Q5: an image pasted from the clipboard is used as the file (a new file only).</summary>
    [RelayCommand]
    private void PasteImage(PastedImage? image)
    {
        if (image is not null) UseFile(image.WriteTemporaryFile());
    }

    /// <summary>Uses a file chosen outside the picker (tests, drag and drop).</summary>
    public void UseFile(string path)
    {
        File = path;
        if (string.IsNullOrWhiteSpace(Title)) Title = Path.GetFileNameWithoutExtension(path);
    }

    [RelayCommand]
    private async Task BrowseFile(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the report file",
            AllowMultiple = false,
            FileTypeFilter = AttachableFileTypes.PickerFilter()
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) UseFile(path);
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = FileError = TitleError = null;
        if (File is null)
        {
            ValidationMessage = FileError = "Choose the report file.";
            return;
        }

        var report = new UnitReport
        {
            UnitID = _unit.id,
            Title = Title?.Trim(),
            ReportType = ReportType,
            ReportDate = ReportDate?.Date,
            Notes = Notes
        };

        ValidationMessage = Attempt(() => UnitReportManager.AddReport(report, File), "Could not add the report.");
        if (ValidationMessage is not null)
        {
            // AddReport refuses a blank title first ("Enter a title for the report."): show it under the title too.
            if (string.IsNullOrWhiteSpace(report.Title)) TitleError = ValidationMessage;
            return;
        }

        Result = report;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
