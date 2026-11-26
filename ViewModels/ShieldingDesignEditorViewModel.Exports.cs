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
                    () => Task.Run(() => ShieldingReportService.GeneratePdf(data with { Letterhead = PracticeBrandManager.LoadLetterhead() })));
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

    /// <summary>The design as currently entered, without changing the stored copy.</summary>
    internal ShieldingDesign CurrentDesignSnapshot()
    {
        if (!IsReadOnly) SyncBarriersFromFloorplan();
        return new ShieldingDesign
        {
            DesignID = _design.DesignID,
            UnitID = _design.UnitID,
            Name = string.IsNullOrWhiteSpace(Name) ? "Untitled design" : Name.Trim(),
            Revision = CurrentRevision,
            DesignType = DesignType,
            CalculationMethod = CalculationMethod,
            Status = Status,
            Designer = Designer?.Trim(),
            WorkloadDistribution = WorkloadDistribution,
            PatientsPerWeek = ParseNumber(PatientsPerWeekText),
            WorkloadPerPatient = ParseNumber(WorkloadPerPatientText),
            BeamKvp = BeamKvp,
            TubeOutput = ParseNumber(TubeOutputText),
            HeadProceduresPerWeek = ParseNumber(MethodInputs.HeadProceduresText),
            BodyProceduresPerWeek = ParseNumber(MethodInputs.BodyProceduresText),
            HeadDlp = ParseNumber(MethodInputs.HeadDlpText),
            BodyDlp = ParseNumber(MethodInputs.BodyDlpText),
            CtKvp = MethodInputs.CtKvp,
            CtContrastRepeatPercent = ParseNumber(MethodInputs.CtContrastPercentText),
            NmHourlyCheck = MethodInputs.NmHourlyCheck,
            OutsideDesigner = MethodInputs.OutsideDesigner?.Trim(),
            OutsideCompany = MethodInputs.OutsideCompany?.Trim(),
            OutsideReportReference = MethodInputs.OutsideReportReference?.Trim(),
            Notes = Notes,
            CreatedDate = _design.CreatedDate,
            ModifiedDate = _design.ModifiedDate,
            Barriers = Barriers.Select(b => b.ToModel()).ToList()
        };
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

        _design.Name = Name!.Trim();
        _design.Revision = revision;
        _design.DesignType = DesignType;
        _design.CalculationMethod = CalculationMethod;
        _design.Status = Status;
        _design.Designer = Designer?.Trim();
        _design.WorkloadDistribution = WorkloadDistribution;
        _design.PatientsPerWeek = patients;
        _design.WorkloadPerPatient = workload;
        _design.Notes = Notes;
        _design.BeamKvp = BeamKvp;
        _design.TubeOutput = ParseNumber(TubeOutputText);
        _design.HeadProceduresPerWeek = ParseNumber(MethodInputs.HeadProceduresText);
        _design.BodyProceduresPerWeek = ParseNumber(MethodInputs.BodyProceduresText);
        _design.HeadDlp = ParseNumber(MethodInputs.HeadDlpText);
        _design.BodyDlp = ParseNumber(MethodInputs.BodyDlpText);
        _design.CtKvp = MethodInputs.CtKvp;
        _design.CtContrastRepeatPercent = ParseNumber(MethodInputs.CtContrastPercentText);
        _design.NmHourlyCheck = MethodInputs.NmHourlyCheck;
        _design.OutsideDesigner = MethodInputs.OutsideDesigner?.Trim();
        _design.OutsideCompany = MethodInputs.OutsideCompany?.Trim();
        _design.OutsideReportReference = MethodInputs.OutsideReportReference?.Trim();

        SyncBarriersFromFloorplan();
        _design.Barriers = Barriers.Select(b => b.ToModel()).ToList();

        // Approved since it was opened (D125): refused before the floorplan files, which are rewritten in place, are touched.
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

        if (SaveFloorplanFiles() is { } fileError)
        {
            ValidationMessage = fileError;
            return;
        }

        ValidationMessage = Attempt(() =>
        {
            if (_design.DesignID is null)
                ShieldingManager.AddDesign(_design);
            else
                ShieldingManager.UpdateDesign(_design);
        }, "Could not save the design.");
        if (ValidationMessage is not null) return;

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
