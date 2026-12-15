using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

public partial class ShieldingDesignEditorViewModel
{
    // ------------------------------------------------------------- exports

    /// <summary>Saves the floorplan as a PNG (print colours; grid lines follow the Grid toggle).</summary>
    [RelayCommand]
    private async Task ExportFloorplanPng(Control? anchor)
    {
        ValidationMessage = null;
        InfoMessage = null;
        var png = ExportService.RenderFloorplanPng(Floorplan, UnderlayImage, ShowGrid);
        if (png is null)
        {
            ValidationMessage = "Draw the floorplan (or import a drawing) before exporting it.";
            return;
        }

        var failure = await AttemptAsync(async () =>
        {
            var path = await ExportService.SaveAsync(anchor, "Save Floorplan Image",
                ExportService.DefaultFileName(_site, _unit, "Floorplan", CurrentRevision, ".png"),
                ExportService.PngFile, () => Task.FromResult(png));
            if (path is not null) InfoMessage = $"Floorplan saved to {path}";
        }, "Could not save the floorplan image.");
        if (failure is not null) ValidationMessage = failure;   // only on failure: a message set meanwhile stays
    }

    /// <summary>
    /// Generates the PDF shielding report from what is currently in the dialog (saved or not): design
    /// details, workload, barrier results with their working, and the floorplan without grid lines.
    /// </summary>
    [RelayCommand]
    private async Task GenerateReport(Control? anchor)
    {
        ValidationMessage = null;
        InfoMessage = null;
        if (IsExporting) return;

        // Everything that touches Avalonia (rendering) happens here on the UI thread.
        var design = CurrentDesignSnapshot();
        var image = ExportService.RenderFloorplanPng(Floorplan, UnderlayImage, showGrid: false)
                    ?? ExportService.ToPng(_storedImage);
        var data = new ShieldingReportData(_site, _unit, design, Floorplan.IsEmpty ? null : Floorplan, image);

        var failure = await AttemptAsync(async () =>
        {
            try
            {
                IsExporting = true;
                var path = await ExportService.SaveAsync(anchor, "Save Shielding Report",
                    ExportService.DefaultFileName(_site, _unit, "Shielding Design", CurrentRevision, ".pdf"),
                    ExportService.PdfFile,
                    // QuestPDF layout is CPU-bound: build the PDF off the UI thread.
                    () => Task.Run(() => ShieldingReportService.GeneratePdf(data with { Letterhead = PracticeBrandManager.LoadLetterhead() })),
                    ExportContext.For(_site, _unit, "Shielding Design", null, "Report"));
                if (path is not null) InfoMessage = $"Report saved to {path}";
            }
            finally
            {
                IsExporting = false;
            }
        }, "Could not create the report.");
        if (failure is not null) ValidationMessage = failure;   // only on failure: a message set meanwhile stays
    }

    private int? CurrentRevision =>
        int.TryParse(RevisionText, NumberStyles.Integer, CultureInfo.CurrentCulture, out var r) ? r : _design.Revision;

    /// <summary>
    /// The design as currently entered, without changing the stored copy. Lenient: a blank name becomes "Untitled design", a revision
    /// that isn't a number keeps the stored one, and a number that isn't one is null, so an invalid form still has a snapshot (the
    /// unsaved-changes check and the PDF report). It carries no floorplan files; those belong to a save.
    /// </summary>
    internal ShieldingDesign CurrentDesignSnapshot()
    {
        if (!IsReadOnly) SyncBarriersFromFloorplan();
        var snapshot = new ShieldingDesign
        {
            DesignID = _design.DesignID,
            UnitID = _design.UnitID,
            CreatedDate = _design.CreatedDate,
            ModifiedDate = _design.ModifiedDate
        };
        ApplyTo(snapshot, Name.TextOr("Untitled design"), CurrentRevision, Workload.PatientsPerWeek, Workload.WorkloadPerPatient);
        return snapshot;
    }

    /// <summary>
    /// The one mapping from the form to a design: <see cref="Save"/> passes the validated name, revision and workload numbers, the
    /// snapshot its lenient ones. Everything else is read from the form here, so a new design field is added once. Leaves the
    /// floorplan files, the id and the dates as <paramref name="target"/> has them; the barrier rows are those as they are now.
    /// </summary>
    private void ApplyTo(ShieldingDesign target, string? name, int? revision, double? patients, double? workload)
    {
        target.Name = name;
        target.Revision = revision;
        target.DesignType = DesignType;
        target.CalculationMethod = CalculationMethod;
        target.Status = Status;
        target.Designer = Designer?.Trim();
        target.WorkloadDistribution = Workload.WorkloadDistribution;
        target.PatientsPerWeek = patients;
        target.WorkloadPerPatient = workload;
        target.BeamKvp = Workload.BeamKvp;
        target.TubeOutput = Workload.TubeOutput;
        target.HeadProceduresPerWeek = MethodInputs.HeadProcedures;
        target.BodyProceduresPerWeek = MethodInputs.BodyProcedures;
        target.HeadDlp = MethodInputs.HeadDlp;
        target.BodyDlp = MethodInputs.BodyDlp;
        target.CtKvp = MethodInputs.CtKvp;
        target.CtContrastRepeatPercent = MethodInputs.CtContrastPercent;
        target.NmHourlyCheck = MethodInputs.NmHourlyCheck;
        target.OutsideDesigner = MethodInputs.OutsideDesigner?.Trim();
        target.OutsideCompany = MethodInputs.OutsideCompany?.Trim();
        target.OutsideReportReference = MethodInputs.OutsideReportReference?.Trim();
        target.Notes = Notes;
        target.Barriers = Barriers.Select(b => b.ToModel()).ToList();
    }

    /// <summary>Imports an image (e.g. an architect's drawing). It is shown on the design and traced over in the editor.</summary>
    [RelayCommand]
    private async Task ImportFloorplanImage(Control? anchor)
    {
        if (IsReadOnly) return;
        var bitmap = await ImageService.PickImageAsync(anchor, "Select Floorplan Image");
        if (bitmap is null) return;

        DrawingImport.ForgetPdfDrawing();
        UnderlayImage = bitmap;
        _underlayChanged = true;
        RefreshPreview();
    }

    [RelayCommand]
    private void RemoveFloorplanImage()
    {
        if (IsReadOnly) return;
        DrawingImport.ForgetPdfDrawing();
        UnderlayImage = null;
        _underlayChanged = true;
        _storedImage = null;
        OnPropertyChanged(nameof(CanRemoveFloorplanImage));
        RefreshPreview();
    }

    [RelayCommand]
    private void Save()
    {
        if (IsReadOnly) return;
        // Refused before anything is copied into the design: the stored NM results stay as they were (A14-22).
        if (IsNmMethod && RadionuclideDataService.BlockedMessage is { } blocked)
        {
            ValidationMessage = blocked;
            return;
        }

        var error = Validate(out var revision, out var patients, out var workload);
        if (error is not null)
        {
            ValidationMessage = error;
            return;
        }

        // The form is written onto a copy; the copy replaces the live design only once the manager has saved it.
        SyncBarriersFromFloorplan();
        var copy = _design.Clone();
        ApplyTo(copy, Name!.Trim(), revision, patients, workload);

        // Approved since it was opened (D127): refused before the floorplan files, which are rewritten in place, are touched.
        if (_design.DesignID is { } storedId)
        {
            string? storedStatus = null;
            var readProblem = Attempt(() => storedStatus = ShieldingManager.GetDesign(storedId)?.Status, "Could not save the design.");
            if (readProblem is not null || ShieldingManager.IsLockedStatus(storedStatus))
            {
                ValidationMessage = readProblem ?? ShieldingManager.LockMessage(storedStatus);
                return;
            }
        }

        var underlayPath = Floorplan.UnderlayPath;
        var underlayChanged = _underlayChanged;
        var written = new List<WrittenFile>();
        if (SaveFloorplanFiles(copy, written) is { } fileError)
        {
            ValidationMessage = UndoFloorplanFiles(written, underlayPath, underlayChanged, fileError);
            return;
        }

        var saveFailure = Attempt(() =>
        {
            if (copy.DesignID is null)
                ShieldingManager.AddDesign(copy);
            else
                ShieldingManager.UpdateDesign(copy);
        }, "Could not save the design.");
        if (saveFailure is not null)
        {
            // The live design and the form stay as they were.
            ValidationMessage = UndoFloorplanFiles(written, underlayPath, underlayChanged, saveFailure);
            return;
        }

        ValidationMessage = null;

        _design = copy;
        OnPropertyChanged(nameof(HeaderLine));   // "saved <time>"
        MarkSaved();
        Close(saved: true);
    }

    /// <summary>
    /// Back To Designs, Cancel and Esc (with Select active): leaves the editor. With unsaved changes it asks first
    /// (Save, Discard or Cancel); see <see cref="RequestClose"/>.
    /// </summary>
    [RelayCommand]
    private void Cancel() => RequestClose();
}
