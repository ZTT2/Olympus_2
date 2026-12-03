using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// The testing dialog's meter file import (Data menu › Import meter file…).
public partial class TestSessionEditorViewModel
{
    /// <summary>Reads a CSV exported by the dosimeter's software and fills the matching readings.</summary>
    [RelayCommand]
    private async Task ImportMeterFile(Control? anchor)
    {
        if (!CanEdit || TopLevel.GetTopLevel(anchor) is not { } top) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Import meter readings (CSV)",
            AllowMultiple = false,
            FileTypeFilter = new[] { ExportService.CsvFile }
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new System.IO.StreamReader(stream);
            var text = await reader.ReadToEndAsync();
            InfoMessage = MeterImportMessage(text, files[0].Name);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            ValidationMessage = $"Could not read the file: {e.Message}";
        }
    }

    /// <summary>Fills the readings of a meter file's text and says what happened (<see cref="MeterReadingFill.Message"/>).</summary>
    public string MeterImportMessage(string text, string fileName) => MeterReadingFill.Message(Tests, text, fileName);

    /// <summary>Puts meter readings into the matching fields (<see cref="MeterReadingFill.Apply"/>).</summary>
    public MeterFill ApplyReadings(IEnumerable<MeterReading> readings) => MeterReadingFill.Apply(Tests, readings);
}
