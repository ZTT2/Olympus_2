using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.PhantomQa;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;

namespace Olympus_2.ViewModels.PhantomAnalysis;

/// <summary>A module's state pill of an accepted series ("Module 1: Ok"), with its tone for <c>Border.Pill</c>.</summary>
public sealed record WorksheetModulePill(string Text, string Tip, WorksheetModuleState State)
{
    public bool IsOk => State == WorksheetModuleState.Ok;
    public bool IsWarn => State == WorksheetModuleState.Confirm;
    public bool IsBad => State == WorksheetModuleState.Fail;
    public bool IsInfo => State == WorksheetModuleState.Info;
}

/// <summary>One accepted series in the Accreditation worksheet group: its label, description, module pills and Remove.</summary>
public sealed partial class WorksheetSeriesRow(AcceptedSeries series, IReadOnlyList<WorksheetModulePill> pills, PhantomAnalysisViewModel owner) : ObservableObject
{
    public AcceptedSeries Series { get; } = series;
    public string Label => Series.Label;
    public string Description => Series.Description;
    public IReadOnlyList<WorksheetModulePill> Pills { get; } = pills;
    public string RemoveTip => $"Remove {Label} from the worksheet";

    [RelayCommand]
    private void Remove() => owner.RemoveAccepted(Series);
}

/// <summary>
/// The QA tab's Accreditation worksheet group (glossary: Accreditation worksheet; DCM.20): Accept for worksheet snapshots the analysis
/// shown (values, verdicts, readings and the station slices with their ROIs) per series, held for the viewer's session; Create PDF… and
/// Export CSV… write the ACR CT or MRI worksheet of the accepted series.
/// </summary>
public sealed partial class PhantomAnalysisViewModel
{
    public const string AcceptedText = "Accepted for the worksheet";
    public const string NoWorksheetText = "No accreditation worksheet for this phantom (ACR CT phantom and ACR MRI phantom only).";

    private readonly List<AcceptedSeries> _accepted = [];

    /// <summary>The accepted series of the current phantom's worksheet, in the order accepted.</summary>
    public ObservableCollection<WorksheetSeriesRow> WorksheetSeries { get; } = new();

    /// <summary>The worksheet of the analyzer in use (ACR CT or ACR MRI), or null.</summary>
    public WorksheetDefinition? Worksheet => AccreditationWorksheet.ForAnalyzer(_analyzer?.Id);

    public bool HasWorksheet => Worksheet is not null;
    public bool HasAcceptedSeries => WorksheetSeries.Count > 0;
    public string WorksheetCaption => Worksheet?.FieldListCaption ?? NoWorksheetText;

    /// <summary>Writes a worksheet file through a save dialog (<see cref="ExportService.SaveAsync"/>; tests set their own).</summary>
    public Func<Control?, string, string, FilePickerFileType, Func<Task<byte[]>>, Task<string?>> SaveWorksheetFile { get; set; } = ExportService.SaveAsync;

    /// <summary>The practice letterhead of the PDF (tests set their own); read on the pool.</summary>
    public Func<ReportLetterhead> WorksheetLetterhead { get; set; } = PracticeBrandManager.LoadLetterhead;

    /// <summary>What the accepted series' images are scaled down to (pixels wide).</summary>
    public const int WorksheetImageWidth = 512;

    partial void OnHasResultsChanged(bool value) => NotifyWorksheetCommands();

    partial void OnIsWorkingChanged(bool value) => NotifyWorksheetCommands();

    private void NotifyWorksheetCommands()
    {
        AcceptForWorksheetCommand.NotifyCanExecuteChanged();
        CreateWorksheetPdfCommand.NotifyCanExecuteChanged();
        ExportWorksheetCsvCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Shows the accepted series of the current phantom's worksheet (called when the analyzer changes).</summary>
    private void RefreshWorksheet()
    {
        WorksheetSeries.Clear();
        if (Worksheet is { } definition)
        {
            var mine = _accepted.Where(a => a.AnalyzerId == definition.Analyzer).ToList();
            var statuses = AccreditationWorksheet.Statuses(definition, mine);
            foreach (var s in mine)
            {
                var pills = definition.Modules.Select(m =>
                {
                    var state = statuses.First(x => x.ModuleId == m.Id && x.Series == s.Label).State;
                    return new WorksheetModulePill($"{m.ShortName}: {AccreditationWorksheet.StateText(state)}", m.Title, state);
                }).ToList();
                WorksheetSeries.Add(new WorksheetSeriesRow(s, pills, this));
            }
        }
        OnPropertyChanged(nameof(Worksheet));
        OnPropertyChanged(nameof(HasWorksheet));
        OnPropertyChanged(nameof(HasAcceptedSeries));
        OnPropertyChanged(nameof(WorksheetCaption));
        NotifyWorksheetCommands();
    }

    internal void RemoveAccepted(AcceptedSeries series)
    {
        _accepted.Remove(series);
        RefreshWorksheet();
    }

    private bool CanAcceptForWorksheet() => HasResults && !IsWorking && HasWorksheet && _result is not null;

    /// <summary>
    /// Accept for worksheet: the analysis as shown now (values, the confirmed values read by eye, verdicts, readings) and the station
    /// slices with the ROIs, under the series' label (CT: the protocol family; MRI: ACR T1 or ACR T2). The same label again replaces it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAcceptForWorksheet))]
    private Task AcceptForWorksheetAsync() => TryAsync("Accept for worksheet", async () =>
    {
        if (_result is not { } result || _analyzer is not { } analyzer || Worksheet is not { } definition) return;
        var series = _series;
        string description = series?.Description ?? string.Empty;
        string label = WorksheetLabel(analyzer.Modality, SelectedFamily.Label, description, result.Readings);
        string criteria = HasCriteria ? $"{SelectedTable.Name} · {SelectedFamily.Label}" : string.Empty;
        var results = Snapshot(result, _confirmed, Lines, HasCriteria);
        var stations = definition.Modules.SelectMany(m => m.Stations).Distinct().ToList();
        IReadOnlyList<AcceptedImage> images = series is null ? [] : await Task.Run(() => RenderStations(series, result, stations, label));
        var accepted = new AcceptedSeries(label, analyzer.Id, description, criteria, DateTime.Now, results,
            new Dictionary<string, double>(result.Readings), images);
        _accepted.RemoveAll(a => a.AnalyzerId == analyzer.Id && a.Label == label);
        _accepted.Add(accepted);
        RefreshWorksheet();
        NotifyUser("Accept for worksheet", $"{label} is on the {definition.Name}.");
    });

    /// <summary>
    /// The label of an accepted series: CT, the protocol family ("Adult Head"); MRI, "ACR T2" when the description names T2 or the echo
    /// time is at least 50 ms, "ACR T1" when it names T1 or the echo time is shorter; else the description.
    /// </summary>
    public static string WorksheetLabel(string modality, string familyLabel, string? description, IReadOnlyDictionary<string, double> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);
        if (!string.Equals(modality, "MR", StringComparison.OrdinalIgnoreCase)) return familyLabel;
        var words = System.Text.RegularExpressions.Regex.Split((description ?? string.Empty).ToUpperInvariant(), "[^A-Z0-9]+");
        if (words.Contains("T2")) return "ACR T2";
        if (words.Contains("T1")) return "ACR T1";
        if (readings.TryGetValue(PhantomReadings.EchoTimeMs, out double te)) return te >= 50 ? "ACR T2" : "ACR T1";
        return string.IsNullOrWhiteSpace(description) ? "MR series" : description.Trim();
    }

    /// <summary>
    /// The accepted results: each metric's value (a line read by eye: the confirmed value, else none) and the verdict its line shows
    /// (Pass, also "must only"; Fail; Confirm for a line waiting for the user; Missing when not measured; none when no limit judged it).
    /// </summary>
    public static IReadOnlyList<AcceptedResult> Snapshot(PhantomAnalysisResult result, IReadOnlyDictionary<string, double> confirmed,
        IEnumerable<PhantomAnalysisLine> lines, bool hasCriteria)
    {
        ArgumentNullException.ThrowIfNull(result);
        var byTest = lines.GroupBy(l => l.Test).ToDictionary(g => g.Key, g => g.First());
        var list = new List<AcceptedResult>();
        foreach (var m in result.Metrics)
        {
            var line = byTest.GetValueOrDefault(m.Test);
            if (m.Missing is { } why)
            {
                list.Add(new AcceptedResult(m.Test, m.Label, m.Unit, null, WorksheetVerdict.Missing, string.Empty, why));
                continue;
            }
            if (m.Manual && !confirmed.ContainsKey(m.Test))
            {
                list.Add(new AcceptedResult(m.Test, m.Label, m.Unit, null, WorksheetVerdict.Confirm, string.Empty, m.Detail));
                continue;
            }
            double? value = m.Manual ? confirmed[m.Test] : m.Measured;
            WorksheetVerdict? verdict = !hasCriteria || line?.Verdict is not { } chip ? null
                : chip.IsPass || chip.IsWarning ? WorksheetVerdict.Pass
                : chip.IsFail ? WorksheetVerdict.Fail
                : null;
            list.Add(new AcceptedResult(m.Test, m.Label, m.Unit, value, verdict, verdict is null ? string.Empty : line!.LimitText, m.Detail));
        }
        return list;
    }

    /// <summary>Renders each station's slice with its ROIs (on the pool); a slice that can't be read is left out and logged.</summary>
    private static IReadOnlyList<AcceptedImage> RenderStations(ImportedSeries series, PhantomAnalysisResult result, IReadOnlyList<string> stations, string label)
    {
        var images = new List<AcceptedImage>();
        foreach (string station in stations)
        {
            if (result.Fit.Stations.FirstOrDefault(s => s.Station == station) is not { ViewerIndex: { } index } fit) continue;
            try
            {
                var (header, frameIndex) = series.FrameAt(index);
                var frame = DicomPixelLoader.Load(header, frameIndex);
                var rois = result.Rois.Where(r => r.Station == station).ToList();
                var shapes = rois.Select(r => RoiAnnotation(series, index, r)).OfType<Annotation>().ToList();
                foreach (var a in shapes) a.Measure(frame);
                var qaWindow = result.Metrics.FirstOrDefault(m => m.RoiId is { } id && rois.Any(r => r.Id == id))?.Window;
                var window = qaWindow is { Width: > 0 } w ? new WindowLevel(w.Level, w.Width) : WindowLevel.Default(frame);
                string counter = string.Create(CultureInfo.CurrentCulture, $"Image {index + 1} / {series.FrameCount}");
                var content = new ImageTextContent
                {
                    Title = $"{label} · {fit.Label}",
                    SliceCounter = counter,
                    WidestSliceCounter = counter,
                    Window = string.Create(CultureInfo.CurrentCulture, $"W {window.Width:0}  L {window.Centre:0}"),
                    MmPerPixel = header.Image?.ColumnSpacingMm,
                };
                var png = ImageRenderer.RenderPng(frame, window, false, shapes, content);
                images.Add(new AcceptedImage(station, $"{label} · {fit.Label} · image {index + 1}", ReportImages.CapWidth(png, WorksheetImageWidth)));
            }
            catch (System.IO.IOException e) { ImageFailed(fit.Label, index, e); }
            catch (InvalidOperationException e) { ImageFailed(fit.Label, index, e); }
            catch (ArgumentException e) { ImageFailed(fit.Label, index, e); }
            catch (NotSupportedException e) { ImageFailed(fit.Label, index, e); }
            catch (FellowOakDicom.DicomException e) { ImageFailed(fit.Label, index, e); }
        }
        return images;
    }

    private static void ImageFailed(string station, int index, Exception e) =>
        LogService.Warn($"The worksheet image of {station} (image {index + 1}) could not be drawn.", e);

    /// <summary>An analysis ROI as an ellipse annotation on its slice (pixel coordinates), or null when the slice has no geometry.</summary>
    private static Annotation? RoiAnnotation(ImportedSeries series, int index, QaRoi roi)
    {
        if (PhantomQaSeries.Geometry(series, index) is not { } g) return null;
        double[] origin = g.Position;
        double cs = g.ColumnSpacingMm, rs = g.RowSpacingMm, ry = roi.RadiusYMm ?? roi.RadiusMm;
        double cx = (roi.XMm - origin[0]) / cs + PixelCentre, cy = (roi.YMm - origin[1]) / rs + PixelCentre;
        var a = new Annotation(AnnotationKind.Ellipse) { Label = roi.Label, IsTransient = true };
        a.Points.Add(new PixelPoint(cx - roi.RadiusMm / cs, cy - ry / rs));
        a.Points.Add(new PixelPoint(cx + roi.RadiusMm / cs, cy + ry / rs));
        return a;
    }

    private IReadOnlyList<AcceptedSeries> AcceptedForWorksheet() =>
        Worksheet is { } definition ? _accepted.Where(a => a.AnalyzerId == definition.Analyzer).ToList() : [];

    private bool CanWriteWorksheet() => HasWorksheet && !IsWorking && AcceptedForWorksheet().Count > 0;

    /// <summary>Create PDF…: the worksheet of the accepted series (summary page, then one page per module).</summary>
    [RelayCommand(CanExecute = nameof(CanWriteWorksheet))]
    private Task CreateWorksheetPdfAsync(Control? anchor) => TryAsync("Create PDF", async () =>
    {
        if (Worksheet is not { } definition) return;
        var series = AcceptedForWorksheet();
        var made = DateTime.Now;
        var saved = await SaveWorksheetFile(anchor, "Save the accreditation worksheet", AccreditationWorksheetPdf.FileName(definition, made),
            ExportService.PdfFile, () => Task.Run(() => AccreditationWorksheetPdf.GeneratePdf(
                new AccreditationWorksheetDocument(WorksheetLetterhead(), definition, series, made))));
        if (saved is not null) NotifyUser("Create PDF", $"Saved to {saved}");
    }, failure: "The worksheet PDF could not be made.");

    /// <summary>Export CSV…: one row per module, series and field.</summary>
    [RelayCommand(CanExecute = nameof(CanWriteWorksheet))]
    private Task ExportWorksheetCsvAsync(Control? anchor) => TryAsync("Export CSV", async () =>
    {
        if (Worksheet is not { } definition) return;
        var series = AcceptedForWorksheet();
        var made = DateTime.Now;
        var saved = await SaveWorksheetFile(anchor, "Export the accreditation worksheet as CSV", AccreditationWorksheetCsv.FileName(definition, made),
            ExportService.CsvFile, () => Task.FromResult(new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(AccreditationWorksheetCsv.Build(definition, series))).ToArray()));
        if (saved is not null) NotifyUser("Export CSV", $"Saved to {saved}");
    }, failure: "The worksheet CSV could not be written.");
}
