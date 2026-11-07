using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// <summary>The report's date as typed (year-month-day); blank for none.</summary>
    [ObservableProperty] private string? _reportDate = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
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

    public UnitReport? Result { get; private set; }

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
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Reports") { Patterns = new[] { "*.pdf", "*.docx", "*.doc", "*.xlsx", "*.txt" } },
                FilePickerFileTypes.ImageAll,
                FilePickerFileTypes.All
            }
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) UseFile(path);
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (File is null)
        {
            ValidationMessage = "Choose the report file.";
            return;
        }

        DateTime? date = null;
        if (!string.IsNullOrWhiteSpace(ReportDate))
        {
            if (!DateTime.TryParseExact(ReportDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact) &&
                !DateTime.TryParse(ReportDate.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.None, out exact))
            {
                ValidationMessage = "Enter the report date as year-month-day, e.g. 2026-11-06.";
                return;
            }

            date = exact.Date;
        }

        var report = new UnitReport
        {
            UnitID = _unit.id,
            Title = Title?.Trim(),
            ReportType = ReportType,
            ReportDate = date,
            Notes = Notes
        };

        try
        {
            new UnitReportManager().AddReport(report, File);
        }
        catch (Exception e) when (e is ArgumentException or UnauthorizedAccessException)
        {
            ValidationMessage = e.Message;
            return;
        }
        catch (Exception e)
        {
            ValidationMessage = $"Could not add the report: {e.Message}";
            return;
        }

        Result = report;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
