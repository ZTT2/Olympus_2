using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

// The testing dialog's kV waveform viewer (B3.26; Data menu › View kV waveform…).
public partial class TestSessionEditorViewModel
{
    /// <summary>Opens a meter's waveform export, shows it with its measures, and on Attach to Test saves it on the chosen test.</summary>
    [RelayCommand]
    private async Task ShowKvWaveform(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a kV waveform (CSV exported by the meter's software)",
            AllowMultiple = false,
            FileTypeFilter = new[] { ExportService.CsvFile, FilePickerFileTypes.All }
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        string text;
        try
        {
            text = await File.ReadAllTextAsync(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ValidationMessage = $"Could not read the file: {e.Message}";
            return;
        }
        if (KvWaveformPreview(text, Path.GetFileName(path), out var problem) is not { } preview)
        {
            ValidationMessage = problem;
            return;
        }
        InnerDialog.Register<Views.KvWaveformView, KvWaveformViewModel>();
        InnerDialog.CreateDialog(preview)
            .WithSuccessCallback(_ => AttachKvWaveform(preview, path))
            .Dismissible()
            .Show();
    }

    /// <summary>The viewer for a waveform file's text, or null with the reason when it cannot be read (also called by tests).</summary>
    internal KvWaveformViewModel? KvWaveformPreview(string text, string fileName, out string? problem)
    {
        problem = null;
        try
        {
            var wave = KvWaveforms.Parse(text);
            var targets = CanAddTestPhotos ? Tests.Where(t => !t.NotPerformed).ToList() : [];
            return new KvWaveformViewModel(InnerDialog, fileName, wave, targets);
        }
        catch (FormatException e)
        {
            problem = $"{fileName}: {e.Message}";
            return null;
        }
    }

    /// <summary>Saves the waveform file on the chosen test and adds its measures to the test's notes.</summary>
    internal void AttachKvWaveform(KvWaveformViewModel preview, string path)
    {
        if (preview.Target is not { } entry || !CanAddTestPhotos) return;
        AddTestPhotos(entry, [path]);
        entry.Notes = string.IsNullOrWhiteSpace(entry.Notes) ? preview.Summary : entry.Notes.TrimEnd() + Environment.NewLine + preview.Summary;
        InfoMessage = $"{preview.FileName} attached to {entry.Name}, with its measures in the notes.";
    }
}
