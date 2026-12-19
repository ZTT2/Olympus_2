using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.PhantomQa.Xray;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Compliance;

/// <summary>What a click or drag on the apron image sets.</summary>
public enum ApronPickMode { Marker, Apron, Thyroid, Critical }

/// <summary>One defect in the list: kept or left out (a fold, a seam or a label is not a defect), with its size and the limit of its region.</summary>
public sealed partial class ApronDefectRow(ApronDefect defect, string limitText, Action changed) : ObservableObject
{
    public ApronDefect Defect { get; } = defect;
    public string LimitText { get; } = limitText;

    [ObservableProperty] private bool _include = true;

    partial void OnIncludeChanged(bool value) => changed();

    public string Text => $"#{Defect.Index}  {Defect.Region}  {Defect.AreaCm2.ToString("0.###", CultureInfo.CurrentCulture)} cm²  " +
                          $"{Defect.LengthCm.ToString("0.##", CultureInfo.CurrentCulture)} cm long";
}

/// <summary>One editable row of the rejection criteria table (limits as text so a blank means "not checked").</summary>
public sealed partial class ApronCriterionRow : ObservableObject
{
    public ApronCriterionRow(ApronCriterion c)
    {
        Region = c.Region;
        MaxDefectArea = Show(c.MaxDefectAreaCm2);
        MaxTotalArea = Show(c.MaxTotalAreaCm2);
        MaxLength = Show(c.MaxLengthCm);
        Verify = c.Verify;
    }

    public string Region { get; }
    [ObservableProperty] private string? _maxDefectArea;
    [ObservableProperty] private string? _maxTotalArea;
    [ObservableProperty] private string? _maxLength;
    [ObservableProperty] private bool _verify;

    private static string? Show(double? v) => v?.ToString("0.###", CultureInfo.CurrentCulture);

    private static double? Read(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : null;

    public bool Unreadable => (!string.IsNullOrWhiteSpace(MaxDefectArea) && Read(MaxDefectArea) is null) || (!string.IsNullOrWhiteSpace(MaxTotalArea) && Read(MaxTotalArea) is null)
                              || (!string.IsNullOrWhiteSpace(MaxLength) && Read(MaxLength) is null);

    public ApronCriterion ToCriterion() => new(Region, Read(MaxDefectArea), Read(MaxTotalArea), Read(MaxLength), Verify);
}

/// <summary>
/// Defect measurement on the Lead aprons tab (B5.30): open a radiograph or fluoroscopy image of the apron (or a DICOM file), mark the scale
/// marker (two points of a known length lying on the apron), the apron area and the thyroid and critical organ regions, then Measure. Each
/// defect's area and length come from <see cref="ApronDefectAnalyzer"/>; the user can leave a fold or seam out; the verdict applies the
/// rejection criteria table (<see cref="ApronCriteria"/>, editable, defaults marked verify). Save as Check adds a fluoroscopic check on the
/// item (Pass or Reject, the findings written out) with the annotated image attached. Nothing is stored before that.
/// </summary>
public sealed partial class ApronDefectPanelViewModel : ObservableObject
{
    private readonly Func<DateTime> _today;
    private readonly Action _saved;
    private ApronDefectResult? _result;
    private (double X, double Y)? _markerA, _markerB;
    private int? _itemId;

    public ApronDefectPanelViewModel(Func<DateTime> today, Action saved)
    {
        (_today, _saved) = (today, saved);
        LoadCriteria();
    }

    public IReadOnlyList<string> ModeTexts { get; } = Enum.GetValues<ApronPickMode>().Select(ModeText).ToList();

    /// <summary>The index of <see cref="Mode"/> in <see cref="ModeTexts"/> (the picker's drop-down).</summary>
    public int ModeIndex
    {
        get => (int)Mode;
        set { if (value >= 0 && value < ModeTexts.Count) Mode = (ApronPickMode)value; }
    }

    partial void OnModeChanged(ApronPickMode value) => OnPropertyChanged(nameof(ModeIndex));

    public static string ModeText(ApronPickMode mode) => mode switch
    {
        ApronPickMode.Marker => "Scale marker (click both ends)",
        ApronPickMode.Apron => "Apron area (drag a rectangle)",
        ApronPickMode.Thyroid => "Thyroid region (drag)",
        _ => "Critical organs region (drag)"
    };

    [ObservableProperty] private ApronPickMode _mode = ApronPickMode.Marker;
    [ObservableProperty] private string? _itemLabel;
    [ObservableProperty] private ApronImage? _image;
    [ObservableProperty] private string? _markerLengthText = "10";
    [ObservableProperty] private string? _sigmasText = "5";
    [ObservableProperty] private string? _minContrastText = "10";
    [ObservableProperty] private bool _noCriticalArea;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private string _verdictText = "";

    [ObservableProperty] private ApronRect? _apron;
    [ObservableProperty] private ApronRect? _thyroid;
    [ObservableProperty] private ApronRect? _critical;

    /// <summary>The polarity choices: worked out from the direct beam in the image (the default), or forced by hand.</summary>
    public IReadOnlyList<string> PolarityTexts { get; } = ["Automatic (from the direct beam)", "Defects are brighter", "Defects are darker"];

    [ObservableProperty] private int _polarityIndex;

    partial void OnPolarityIndexChanged(int value) => ClearResult();

    partial void OnNoCriticalAreaChanged(bool value)
    {
        ClearResult();
        OnPropertyChanged(nameof(CriticalDefaultText));
    }

    /// <summary>Said whenever no critical organs region is tagged: the whole apron is then held to the critical limit unless the item has no critical organ area.</summary>
    public string CriticalDefaultText => Critical is not null ? ""
        : NoCriticalArea ? "No critical organs area: only the thyroid region and the rest of the apron are limited."
        : "No critical organs region is tagged, so the whole apron is held to the critical organs limit (the strictest after the thyroid region). Tick “No critical organ area” if this item has none.";

    /// <summary>The summed defect area per region against its limit (the published limits are on the sum).</summary>
    [ObservableProperty] private string _regionTotalsText = "";

    public bool HasImage => Image is not null;
    public bool HasItem => _itemId is not null;
    public bool HasResult => _result is not null;
    public bool CanSave => HasResult && HasItem && Rows.Count >= 0;

    public ObservableCollection<ApronDefectRow> Rows { get; } = [];
    public ObservableCollection<ApronCriterionRow> Criteria { get; } = [];

    /// <summary>The scale marker's points as the picker draws them (null until both are set).</summary>
    public (double X1, double Y1, double X2, double Y2)? MarkerLine => _markerA is { } a && _markerB is { } b ? (a.X, a.Y, b.X, b.Y) : null;

    public (double X, double Y)? MarkerFirst => _markerA;

    public const string Lead = "Open an image of the apron (PNG, JPEG or DICOM) with a ruler or marker of known length lying on it. Click both ends of the marker, drag the apron area " +
                               "(inside the apron only, not the beam around it) and the thyroid and critical organ regions, then Measure. A fold, a seam or a label can look like a defect: untick it. " +
                               "Whether a hole is brighter or darker is worked out from the direct beam around the apron; set it by hand if that fails.";

    public void SetItem(int? itemId, string? label)
    {
        _itemId = itemId;
        ItemLabel = label;
        Message = null;
        OnPropertyChanged(nameof(HasItem));
        OnPropertyChanged(nameof(CanSave));
    }

    partial void OnImageChanged(ApronImage? value)
    {
        OnPropertyChanged(nameof(HasImage));
        ClearMarks();
    }

    private void ClearMarks()
    {
        _markerA = _markerB = null;
        Apron = Thyroid = Critical = null;
        ClearResult();
        OnPropertyChanged(nameof(MarkerLine));
        OnPropertyChanged(nameof(Overlay));
    }

    private void ClearResult()
    {
        _result = null;
        Rows.Clear();
        VerdictText = "";
        RegionTotalsText = "";
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(Overlay));
    }

    /// <summary>Raised for the picker so it redraws the marks and defect boxes.</summary>
    public object Overlay => new();

    partial void OnApronChanged(ApronRect? value) => OnPropertyChanged(nameof(Overlay));
    partial void OnThyroidChanged(ApronRect? value) => OnPropertyChanged(nameof(Overlay));
    partial void OnCriticalChanged(ApronRect? value)
    {
        OnPropertyChanged(nameof(Overlay));
        OnPropertyChanged(nameof(CriticalDefaultText));
    }

    /// <summary>The defects the picker draws and the criteria are applied to: the kept ones in the list, plus every piece too small to be listed (they always count in the totals).</summary>
    public IReadOnlyList<ApronDefect> KeptDefects =>
        Rows.Where(r => r.Include).Select(r => r.Defect).Concat(_result is null ? [] : _result.Defects.Except(_result.ListedDefects)).ToList();

    /// <summary>The number of small pieces counted in the totals but not listed.</summary>
    public int UnlistedCount => _result is null ? 0 : _result.Defects.Count - _result.ListedDefects.Count;

    /// <summary>A click (marker mode) or a drag from <paramref name="x0"/>,<paramref name="y0"/> to <paramref name="x1"/>,<paramref name="y1"/> on the image, in image pixels.</summary>
    public void Pick(double x0, double y0, double x1, double y1)
    {
        if (Image is null) return;
        var image = Image;
        double cx(double v) => Math.Clamp(v, 0, image.Width);
        double cy(double v) => Math.Clamp(v, 0, image.Height);
        if (Mode == ApronPickMode.Marker)
        {
            // Two clicks make a marker; a third starts again.
            if (_markerA is null || _markerB is not null) { _markerA = (cx(x1), cy(y1)); _markerB = null; }
            else _markerB = (cx(x1), cy(y1));
            OnPropertyChanged(nameof(MarkerLine));
            OnPropertyChanged(nameof(Overlay));
            ClearResult();
            return;
        }

        if (Math.Abs(x1 - x0) < 3 || Math.Abs(y1 - y0) < 3) return;
        var rect = new ApronRect((int)cx(Math.Min(x0, x1)), (int)cy(Math.Min(y0, y1)), (int)cx(Math.Max(x0, x1)), (int)cy(Math.Max(y0, y1)));
        switch (Mode)
        {
            case ApronPickMode.Apron: Apron = rect; break;
            case ApronPickMode.Thyroid: Thyroid = rect; break;
            default: Critical = rect; break;
        }

        ClearResult();
    }

    private static double? Number(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : null;

    /// <summary>
    /// The tagged regions, strictest first (a defect takes the strictest region any of its pixels touches, so an overlap goes to the
    /// stricter one). With no critical organs region drawn the whole apron counts as critical, unless the user ticked "No critical organ area".
    /// </summary>
    private IReadOnlyList<ApronTaggedRegion> Tagged()
    {
        var list = new List<ApronTaggedRegion>();
        if (Thyroid is { } t) list.Add(new ApronTaggedRegion(ApronCriteria.ThyroidRegion, t));
        if (Critical is { } c) list.Add(new ApronTaggedRegion(ApronCriteria.CriticalRegion, c));
        else if (!NoCriticalArea && Apron is { } a) list.Add(new ApronTaggedRegion(ApronCriteria.CriticalRegion, a));
        return list;
    }

    private bool WholeApronCritical => Critical is null && !NoCriticalArea;

    [RelayCommand]
    private async Task OpenImage(Control? anchor)
    {
        var top = (anchor is null ? null : TopLevel.GetTopLevel(anchor))
                  ?? (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (top is null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open an image of the apron", AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images and DICOM") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp", "*.dcm", "*.dicom"] }]
        });
        if (files.FirstOrDefault() is not { } file) return;
        try
        {
            await using var stream = await file.OpenReadAsync();
            if (stream.CanSeek && stream.Length > ApronImageFile.MaxBytes) { Message = "The image is over 60 MB."; return; }
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            Load(file.Name, memory.ToArray());
        }
        catch (IOException ex) { Message = "Could not read the file: " + ex.Message; }
    }

    /// <summary>Reads an image from bytes (the open dialog, and tests).</summary>
    public void Load(string name, byte[] data)
    {
        Message = null;
        try
        {
            Image = ApronImageFile.Read(name, data);
        }
        catch (InvalidDataException e)
        {
            Image = null;
            Message = e.Message.Length > 0 ? e.Message : "That file could not be read as an image.";
        }
    }

    [RelayCommand]
    private void Measure()
    {
        Message = null;
        ClearResult();
        if (Image is null) return;
        if (_markerA is not { } a || _markerB is not { } b) { Message = "Click both ends of the scale marker first."; return; }
        var length = Number(MarkerLengthText);
        if (length is not > 0) { Message = "Enter the marker's length in centimetres."; return; }
        if (Apron is not { } apron) { Message = "Drag the apron area first."; return; }
        var sigmas = Number(SigmasText) is > 0 and var s ? s : 5;
        var contrast = Number(MinContrastText) is >= 0 and var m ? m : 10;
        try
        {
            _result = ApronDefectAnalyzer.Measure(Image.Values, Image.Width, Image.Height, apron, new ApronScaleMarker(a.X, a.Y, b.X, b.Y, length.Value), Tagged(),
                new ApronDefectSettings(sigmas, contrast, PolarityIndex switch { 1 => true, 2 => false, _ => null }));
        }
        catch (ArgumentException e)
        {
            Message = e.Message;
            return;
        }

        var criteria = CurrentCriteria();
        foreach (var d in _result.ListedDefects)
        {
            var row = criteria.FirstOrDefault(c => c.Region == d.Region);
            var limit = row?.MaxDefectAreaCm2;
            Rows.Add(new ApronDefectRow(d, limit is { } l ? $"single defect limit {l.ToString("0.###", CultureInfo.CurrentCulture)} cm²; counts in the {d.Region} total" : $"counts in the {d.Region} total", Reassess));
        }

        var notes = _result.Notes.ToList();
        if (UnlistedCount > 0) notes.Add($"{UnlistedCount} piece{(UnlistedCount == 1 ? "" : "s")} under {_result.MinListedAreaCm2.ToString("0.###", CultureInfo.CurrentCulture)} cm² not listed but counted in the totals.");
        if (WholeApronCritical) notes.Add(CriticalDefaultText);
        if (notes.Count > 0) Message = string.Join(" ", notes);
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(CanSave));
        Reassess();
    }

    private IReadOnlyList<ApronCriterion> CurrentCriteria() => Criteria.Count > 0 && !Criteria.Any(c => c.Unreadable)
        ? Criteria.Select(c => c.ToCriterion()).ToList() : ApronCriteria.Load();

    private void Reassess()
    {
        OnPropertyChanged(nameof(Overlay));
        if (_result is null) return;
        var assessment = ApronCriteria.Assess(KeptDefects, CurrentCriteria());
        RegionTotalsText = string.Join(Environment.NewLine, ApronCriteria.RegionTotals(KeptDefects, CurrentCriteria()));
        VerdictText = (assessment.Reject ? "Reject: " : "Pass: ") + (assessment.Defects == 0 ? "no defects kept."
            : $"{assessment.Defects} defect{(assessment.Defects == 1 ? "" : "s")}, total {assessment.TotalAreaCm2.ToString("0.###", CultureInfo.CurrentCulture)} cm². ") +
            (assessment.Reject ? string.Join("; ", assessment.Reasons) : "");
    }

    [RelayCommand]
    private void SaveAsCheck()
    {
        Message = null;
        if (_result is null || _itemId is not { } itemId || Image is null || Apron is not { } apron) return;
        var criteria = CurrentCriteria();
        var assessment = ApronCriteria.Assess(KeptDefects, criteria);
        var extra = new List<string> { _result.PolarityText };
        if (WholeApronCritical) extra.Add("No critical organs region was tagged, so the whole apron was held to the critical organs limit.");
        else if (Critical is null) extra.Add("The item has no critical organ area (ticked by the user).");
        var findings = ApronCriteria.Findings(assessment, KeptDefects, Image.Name, criteria, extra);
        var markerLength = Number(MarkerLengthText) ?? 0;
        var line = MarkerLine!.Value;
        try
        {
            var png = ApronImageFile.Annotated(Image, apron, new ApronScaleMarker(line.X1, line.Y1, line.X2, line.Y2, markerLength), Tagged(), KeptDefects, _result.CmPerPixel);
            var checkId = LeadApron.AddCheck(itemId, LeadApron.Fluoroscopic, assessment.Verdict, _today(), findings, GlobalConfig.currentUser?.DisplayName);
            RecordAttachments.Add(LeadApron.CheckTable, checkId, "defect-measurement.png", png, DateTime.UtcNow);
        }
        catch (ArgumentException e) { Message = e.Message; return; }
        catch (InvalidOperationException e) { Message = e.Message; return; }
        catch (UnauthorizedAccessException e) { Message = e.Message; return; }

        Message = $"Saved a fluoroscopic check: {assessment.Verdict}.";
        _saved();
    }

    // ------------------------------------------------------------------ the criteria table

    private void LoadCriteria()
    {
        Criteria.Clear();
        foreach (var c in ApronCriteria.Load()) Criteria.Add(Watch(new ApronCriterionRow(c)));
    }

    private ApronCriterionRow Watch(ApronCriterionRow row)
    {
        row.PropertyChanged += (_, _) => Reassess();
        return row;
    }

    [RelayCommand]
    private void SaveCriteria()
    {
        Message = null;
        if (Criteria.Any(c => c.Unreadable)) { Message = "A limit in the table is not a number."; return; }
        try
        {
            ApronCriteria.Save(Criteria.Select(c => c.ToCriterion()));
            Message = "Saved the rejection criteria.";
        }
        catch (UnauthorizedAccessException e) { Message = e.Message; }
        LoadCriteria();
        Reassess();
    }

    [RelayCommand]
    private void ResetCriteria()
    {
        try { ApronCriteria.Reset(); }
        catch (UnauthorizedAccessException e) { Message = e.Message; return; }
        LoadCriteria();
        Message = "The rejection criteria are back to the shipped values (marked verify).";
        Reassess();
    }
}
