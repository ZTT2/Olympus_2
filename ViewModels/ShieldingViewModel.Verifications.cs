using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Models.TreeDataGrid;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class ShieldingViewModel
{
    // ------------------------------------------------------------- verifications

    [RelayCommand(CanExecute = nameof(DesignSelected))]
    private Task ViewDesignReport() => ShowReportPreview(CreateDesignReportPreviewAsync);

    /// <summary>Opens a verification's report in the viewer: the row's own (its "⋯" menu), else the selected one.</summary>
    [RelayCommand(CanExecute = nameof(CanUseVerification))]
    private Task ViewVerificationReport(VerificationListRow? row)
    {
        Choose(row);
        return ShowReportPreview(CreateVerificationReportPreviewAsync);
    }

    /// <summary>A row's own action works on that row; the toolbar and keyboard ones need a selected verification.</summary>
    private bool CanUseVerification(VerificationListRow? row) => (row ?? SelectedVerification) is not null;

    /// <summary>A row's action makes that row the selected verification first (with per-row actions, the row is the selection).</summary>
    private void Choose(VerificationListRow? row)
    {
        if (row is not null && !ReferenceEquals(row, SelectedVerification)) SelectedVerification = row;
    }

    private static VerificationListRow? RowOf(object? parameter) =>
        parameter as VerificationListRow ?? (parameter as Control)?.DataContext as VerificationListRow;

    internal Task<DocumentViewerViewModel?> CreateDesignReportPreviewAsync()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || SelectedDesign?.DesignID is not { } id)
            return Task.FromResult<DocumentViewerViewModel?>(null);
        var design = ShieldingManager.GetDesign(id)
            ?? throw new InvalidOperationException("The selected design no longer exists.");
        if (design.UnitID != unit.id) throw new InvalidOperationException("Select a design belonging to the current unit.");
        var data = ShieldingReportService.CreateData(site, unit, design);
        return CreateReportPreviewAsync($"{design.Name} ({design.RevisionDisplay})", () => ShieldingReportService.GeneratePdf(data));
    }

    internal Task<DocumentViewerViewModel?> CreateVerificationReportPreviewAsync()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || SelectedDesign?.DesignID is not { } designId
            || SelectedVerification?.Verification.Id is not { } id) return Task.FromResult<DocumentViewerViewModel?>(null);
        var design = ShieldingManager.GetDesign(designId)
            ?? throw new InvalidOperationException("The selected design no longer exists.");
        if (design.UnitID != unit.id) throw new InvalidOperationException("Select a design belonging to the current unit.");
        var verification = ShieldingVerificationManager.Get(id)
            ?? throw new InvalidOperationException("The selected verification no longer exists.");
        if (verification.DesignId != design.DesignID || verification.UnitId != unit.id)
            throw new InvalidOperationException("Select a verification belonging to the current design and unit.");
        var data = ShieldingVerificationReportService.CreateData(site, unit, design, verification);
        return CreateReportPreviewAsync($"Shielding verification · {verification.Date:d} · v{verification.Version}",
            () => ShieldingVerificationReportService.GeneratePdf(data));
    }

    private async Task<DocumentViewerViewModel?> CreateReportPreviewAsync(string title, Func<byte[]> generate)
    {
        var file = Path.Combine(Path.GetTempPath(), "Olympus", "Reports", $"shielding-preview-{Guid.NewGuid():N}.pdf");
        try
        {
            var pdf = await Task.Run(generate);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, pdf);
            return new DocumentViewerViewModel(Dialog, title, file, ownsTemporaryFile: true);
        }
        catch
        {
            try { File.Delete(file); }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException)
            {
                LogService.Warn($"ShieldingViewModel: could not remove temporary report {file}", cleanupError);
            }
            throw;
        }
    }

    private async Task ShowReportPreview(Func<Task<DocumentViewerViewModel?>> create)
    {
        DocumentViewerViewModel? viewer = null;
        if (!await TryAsync("Shielding report", async () =>
            {
                viewer = await create();
                if (viewer is null) return;
                Dialog.CreateDialog(viewer).Dismissible().Show();
                await viewer.LoadAsync();
            }, failure: "Could not open the report."))
            viewer?.Dispose();
    }

    /// <summary>Saves a verification as a PDF. The parameter is the row (its "⋯" menu) or the anchor control of the save dialog.</summary>
    [RelayCommand(CanExecute = nameof(CanGenerateVerificationReport))]
    private async Task GenerateVerificationReport(object? parameter)
    {
        Choose(RowOf(parameter));
        var anchor = parameter as Control;
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design
            || SelectedVerification?.Verification.Id is not { } id) return;
        await TryAsync("Shielding verification report", async () =>
        {
            var verification = ShieldingVerificationManager.Get(id)
                ?? throw new InvalidOperationException("The selected verification no longer exists.");
            if (verification.DesignId != design.DesignID || verification.UnitId != unit.id)
                throw new InvalidOperationException("Select a verification belonging to the current design and unit.");
            var data = ShieldingVerificationReportService.CreateData(site, unit, design, verification);
            var path = await ExportService.SaveAsync(anchor, "Save Shielding Verification Report",
                ExportService.DefaultFileName(site, unit, $"Shielding Verification {verification.Date.ToIsoDay()} ID {id}", verification.Version, ".pdf"),
                ExportService.PdfFile, () => Task.Run(() => ShieldingVerificationReportService.GeneratePdf(data)));
            if (path is not null)
                NotifyUser("Shielding verification report", $"Saved to {path}");
        }, failure: "Could not create the report.");
    }

    [RelayCommand]
    private void NewVerification()
    {
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design) return;
        if (design.Barriers.Count == 0)
        {
            NotifyUser("Shielding verification", "The design has no barriers to verify. Add barriers to the design first.", false);
            return;
        }

        // Ask for the date, surveyor, method and instruments first in the side sheet (SHD-08); the full-page editor opens only
        // after Start, and nothing is saved yet. The instruments are read off the UI thread, for their calibration pills.
        var unitTitle = SelectedUnitTitle ?? unit.Model ?? "Unit";
        _ = Loading.Run("the instrument inventory", () => InstrumentManager.GetInstruments(), inventory =>
        {
            var start = new ShieldingVerificationStartViewModel(Dialog, site.Name ?? "Unnamed site", unitTitle,
                design.Name ?? "Untitled design", design.Barriers.Count, inventory) { Sheet = StartSheet };
            StartSheet.Open(start, (chosen, started) =>
            {
                if (started) OpenVerificationEditor(site, unit, design, null, editor => UseStartChoices(editor, chosen));
            });
        });
    }

    /// <summary>The Start Verification side sheet (SHD-08) in place of the design summary.</summary>
    public SideSheetState<ShieldingVerificationStartViewModel> StartSheet { get; } = new();

    /// <summary>The new verification's editor starts with the sheet's date, surveyor, method and instruments.</summary>
    internal static void UseStartChoices(ShieldingVerificationEditorViewModel editor, ShieldingVerificationStartViewModel start)
    {
        editor.Date = start.ChosenDate;
        editor.Surveyor = start.ChosenSurveyor;
        editor.Method = start.Method;
        // The editor's own copies when its inventory is read already, so its drop-downs show them.
        if (start.ChosenCheckSource is { } source) editor.SelectedCheckSource = editor.CheckSources.FirstOrDefault(s => s.Id == source.Id) ?? source;
        if (start.ChosenMeter is { } meter) editor.SelectedMeter = editor.Meters.FirstOrDefault(m => m.Id == meter.Id) ?? meter;
    }

    private bool CanGenerateVerificationReport(object? parameter) => (RowOf(parameter) ?? SelectedVerification) is not null;

    [RelayCommand(CanExecute = nameof(CanUseVerification))]
    private void OpenVerification(VerificationListRow? row)
    {
        Choose(row);
        if (SelectedSite is not { } site || SelectedUnit is not { } unit || LoadSelectedDesign() is not { } design
            || SelectedVerification?.Verification.Id is not { } id) return;
        if (ShieldingVerificationManager.Get(id) is { } verification)
            OpenVerificationEditor(site, unit, design, verification);
    }

    [RelayCommand(CanExecute = nameof(CanUseVerification))]
    private void DeleteVerification(VerificationListRow? row)
    {
        Choose(row);
        if (SelectedVerification is not { } chosen || chosen.Verification.Id is not { } id) return;
        if (chosen.Verification.IsSigned)
        {
            NotifyUser("Shielding verification", "A signed verification can't be deleted; amend it instead.", false);
            return;
        }

        Dialog.CreateDialog($"Delete the verification of {chosen.DateText}?",
                "Its points and results will be permanently removed. This can't be undone.")
            .WithPrimaryButton("Delete Verification", () =>
                {
                    Try("Shielding verification", () => ShieldingVerificationManager.Delete(id),
                        "Verification deleted", "Could not delete the verification.");

                    Dialog.Close(true);
                    RefreshVerifications(SelectedDesign?.DesignID);
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }

    private void OpenVerificationEditor(Sites site, Units unit, ShieldingDesign design, ShieldingVerification? verification,
        Action<ShieldingVerificationEditorViewModel>? prepare = null)
    {
        var editor = new ShieldingVerificationEditorViewModel(Dialog, site, unit, design, verification);
        prepare?.Invoke(editor);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                RefreshVerifications(design.DesignID, editor.Verification.Id);
                LoadLens();
            })
            .Show();
    }
}
