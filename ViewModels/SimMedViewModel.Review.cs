using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Services;
using Olympus_2.ViewModels.SimMed;

namespace Olympus_2.ViewModels;

/// <summary>
/// Plan › Review of a saved run (D152): its expected actions and team events from the stored events, its team label and
/// notes (changeable by its owner or staff), the PDF debrief and the CSV of its events and trend. Prepare › scenario files:
/// export the chosen scenario, import one (with the saved drugs and comorbidities it carries).
/// </summary>
public sealed partial class SimMedViewModel
{
    public static readonly FilePickerFileType ScenarioFile = new("Olympus scenario")
    {
        Patterns = ["*" + SimMedJson.FileExtension], MimeTypes = ["application/json"], AppleUniformTypeIdentifiers = ["public.json"]
    };

    /// <summary>The saved run Plan › Review shows; null for the run going on now.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsReviewingSavedRun), nameof(ReviewTitle))] private SimRunRecord? _reviewedRun;
    [ObservableProperty] private string _reviewTeamLabel = string.Empty;
    [ObservableProperty] private string _reviewNotes = string.Empty;
    [ObservableProperty] private bool _canEditReviewedRun;
    [ObservableProperty] private string _reviewMessage = string.Empty;

    public bool IsReviewingSavedRun => ReviewedRun is not null;

    public string ReviewTitle => ReviewedRun is { } r
        ? $"Reviewing {r.Title}, {r.StartedAt.ToLocalTime():d MMM yyyy HH:mm} ({SimMedText.Clock(r.DurationSeconds)})"
        : "The run going on now";

    /// <summary>Opens a saved run in Plan › Review.</summary>
    [RelayCommand]
    private void ReviewRun(SavedRunRow? row)
    {
        if (row is null || SimMedStore.Run(row.Id) is not { } run)
        {
            RunMessage = SimMedStore.NotFoundMessage;
            return;
        }

        ReviewedRun = run;
        ReviewTeamLabel = run.TeamLabel ?? string.Empty;
        ReviewNotes = run.Notes ?? string.Empty;
        CanEditReviewedRun = SimMedAccess.CanEdit(run.OwnerUserId);
        ReviewMessage = string.Empty;
        ReviewExpectations.ReplaceAll(SimRunReview.Expectations(run).Select(ExpectationRow.Of));
        ReviewTeamEvents.ReplaceAll(SimRunReview.TeamEvents(run).Select(EventRow.Of));
        LoadReviewReadings(run.Id);
        LoadReviewRecordings(run);   // SMD.17
        PlanView = SimMedPlanView.Review;
    }

    [RelayCommand]
    private void BackToLiveRun()
    {
        ReviewedRun = null;
        _seenEvents = -1;
        ReviewExpectations.ReplaceAll([]);
        LoadReviewReadings(null);
        LoadReviewRecordings(null);
        Tick();
        RefreshLiveReview();
    }

    /// <summary>Saves the reviewed run's team label and notes (the record of what happened never changes).</summary>
    [RelayCommand]
    private void SaveReviewedRun()
    {
        if (ReviewedRun is not { } run) return;
        run.TeamLabel = ReviewTeamLabel;
        run.Notes = ReviewNotes;
        try
        {
            SimMedStore.Save(run);
            ReviewMessage = "Saved.";
            RefreshSavedRuns();
        }
        catch (UnauthorizedAccessException e)
        {
            ReviewMessage = e.Message;
        }
    }

    [RelayCommand]
    private Task ExportDebrief(Control? anchor) => ReviewedRun is not { } run
        ? Task.CompletedTask
        : TryAsync("Debrief", async () =>
        {
            var saved = await ExportService.SaveAsync(anchor, "Save the debrief", SimRunReview.FileName(run, "pdf"), ExportService.PdfFile,
                () => Task.Run(() => SimMedDebriefService.GeneratePdf(run, PracticeBrandManager.LoadLetterhead())));
            if (saved is not null) ReviewMessage = $"Debrief saved to {saved}";
        }, failure: "Could not save the debrief.");

    [RelayCommand]
    private Task ExportRunCsv(Control? anchor) => ReviewedRun is not { } run
        ? Task.CompletedTask
        : TryAsync("Events and trend", async () =>
        {
            // A byte-order mark lets Excel read °C and the like correctly.
            var saved = await ExportService.SaveAsync(anchor, "Save the events and trend", SimRunReview.FileName(run, "csv"), ExportService.CsvFile,
                () => Task.Run(() => Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(CsvWriter.Build(SimRunReview.CsvHeaders, SimRunReview.CsvRows(run)))).ToArray()));
            if (saved is not null) ReviewMessage = $"Events and trend saved to {saved}";
        }, failure: "Could not save the CSV.");

    // ------------------------------------------------------------------ scenario files

    [RelayCommand]
    private Task ExportScenario(Control? anchor) => TryAsync("Export scenario", async () =>
    {
        var scenario = SelectedScenario;
        var saved = await ExportService.SaveAsync(anchor, "Export scenario", GlobalConfig.SafeFileName(scenario.Name, "Scenario") + SimMedJson.FileExtension,
            ScenarioFile, () => Task.FromResult(Encoding.UTF8.GetBytes(SimMedJson.WriteFile(scenario))));
        if (saved is not null) PrepareMessage = $"Exported to {saved}";
    }, failure: "Could not export the scenario.");

    [RelayCommand]
    private Task ImportScenario(Control? anchor) => TryAsync("Import scenario", async () =>
    {
        if ((anchor is null ? null : TopLevel.GetTopLevel(anchor))?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Import scenario", AllowMultiple = false, FileTypeFilter = [ScenarioFile] });
        if (files.FirstOrDefault() is not { } file) return;
        await using var stream = await file.OpenReadAsync();
        using var reader = new StreamReader(stream);
        ImportScenarioText(await reader.ReadToEndAsync());
    }, failure: "Could not import the scenario.");

    /// <summary>
    /// Imports a scenario file's text: its saved drugs and comorbidities this installation lacks are saved (under their own
    /// keys, so the scenario's references hold), then the scenario as a new saved scenario owned by the signed-in account.
    /// </summary>
    public void ImportScenarioText(string text)
    {
        SimMedJson.ScenarioFile file;
        try
        {
            file = SimMedJson.ReadFile(text);
        }
        catch (JsonException e)
        {
            PrepareMessage = e.Message;
            return;
        }

        if (GlobalConfig.currentUser is null)
        {
            PrepareMessage = SimMedAccess.SignInMessage;
            return;
        }

        foreach (var drug in (file.Drugs ?? []).Where(d => SimDrugs.Find(d.Key) is null))
            SimMedStore.Save(new SavedDrug { Drug = drug });
        foreach (var c in (file.Comorbidities ?? []).Where(c => Comorbidities.FindCustom(c.Key) is null))
            SimMedStore.Save(new SavedComorbidity { Comorbidity = c });
        LibraryChanged();
        var problems = file.Scenario.Problems();
        if (problems.Count > 0)
        {
            PrepareMessage = "The scenario in this file can't be used: " + problems[0];
            return;
        }

        var id = SimMedStore.Save(new SavedScenario { Scenario = file.Scenario });
        RefreshScenarios(id);
        PrepareMessage = $"Imported \"{file.Scenario.Name}\".";
    }
}
