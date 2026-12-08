using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels;

public partial class AdminViewModel
{
    // ------------------------------------------------------------- phantom analysis validation (ADD-015 Phase 5, D303)

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanValidatePhantomAnalysis))]
    private bool _isValidatingPhantomAnalysis;

    public bool CanValidatePhantomAnalysis => !IsValidatingPhantomAnalysis;

    /// <summary>"Olympus phantom analysis check 2026-12-08.csv".</summary>
    internal static string PhantomValidationName(DateTime now) =>
        $"Olympus phantom analysis check {now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.csv";

    /// <summary>
    /// *Check Phantom Analysis…*: runs the phantom analyses over the series of every signed test, compares them with the readings
    /// typed there, and saves the comparison as a spreadsheet you choose. Nothing in the database is changed.
    /// </summary>
    [RelayCommand]
    private async Task ValidatePhantomAnalysis(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the phantom analysis check",
            SuggestedFileName = PhantomValidationName(DateTime.Now),
            DefaultExtension = "csv",
            FileTypeChoices = new[] { new FilePickerFileType("CSV spreadsheet") { Patterns = new[] { "*.csv" } } }
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        await ValidatePhantomAnalysisTo(path);
    }

    /// <summary>Runs the check off the UI thread, writes the CSV and says how many readings agree.</summary>
    internal async Task ValidatePhantomAnalysisTo(string path)
    {
        IsValidatingPhantomAnalysis = true;
        try
        {
            var problem = await AttemptAsync(async () =>
            {
                var report = await Task.Run(() => PhantomValidationRunner.RunAsync());
                await File.WriteAllTextAsync(path, PhantomValidation.Csv(report.Checks));
                NotifyUser("Phantom analysis check", PhantomValidationSummary(report, Path.GetFileName(path)));
            }, "The phantom analysis check could not finish.");
            if (problem is not null) NotifyUser("Phantom analysis check", problem, success: false);
        }
        finally
        {
            IsValidatingPhantomAnalysis = false;
        }
    }

    internal static string PhantomValidationSummary(PhantomValidationReport report, string fileName)
    {
        if (report.Checks.Count == 0)
            return report.Tests == 0
                ? $"No signed test has a phantom series that could be analysed. Saved {fileName} with the headings only."
                : $"Analysed {report.Series.Plural("series", "series")} in {report.Tests.Plural("signed test")}, but none of their typed readings could be compared. Saved {fileName}.";
        int differ = report.Checks.Count - report.Agree;
        string skipped = report.Notes.Count == 0 ? "" : $" {report.Notes.Count.Plural("series", "series")} could not be analysed.";
        return $"Compared {report.Checks.Count.Plural("reading")} in {report.Tests.Plural("signed test")}: {report.Agree} agree (within 1 or 3 %), "
            + $"{differ} differ.{skipped} Saved {fileName}.";
    }
}
