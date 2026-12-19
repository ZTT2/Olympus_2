using System;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.FloorMaps;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Simplify (glossary: Simplify) and Set Scale: how the drawing is shown, and how long a pixel is. Editors only; the drawing file
// itself never changes, and markers stay where they are because they are kept in fractions of the original.
public sealed partial class FloorMapsViewModel
{
    /// <summary>The Simplify panel is open: its settings are a draft shown on the drawing until Save or Cancel.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSidePanelUnits), nameof(IsSidePanelFree))]
    private bool _isSimplifying;

    private FloorMapAdjustments _draft = FloorMapAdjustments.None;

    /// <summary>Show Original: the import as it is, while the button is held on (compare).</summary>
    [ObservableProperty] private bool _showOriginal;

    public bool DraftGrayscale
    {
        get => _draft.Grayscale;
        set => ChangeDraft(_draft with { Grayscale = value });
    }

    public bool DraftCleanUp
    {
        get => _draft.CleanUp;
        set => ChangeDraft(_draft with { CleanUp = value });
    }

    public bool DraftDarkFriendly
    {
        get => _draft.DarkFriendly;
        set => ChangeDraft(_draft with { DarkFriendly = value });
    }

    public double DraftFade
    {
        get => _draft.Fade;
        set => ChangeDraft(_draft with { Fade = (int)Math.Round(value) });
    }

    public double DraftAngle
    {
        get => _draft.Angle;
        set => ChangeDraft(_draft with { Angle = value });
    }

    public string DraftAngleText => _draft.Angle.ToString("+0.0°;−0.0°;0°", CultureInfo.CurrentCulture);
    public string DraftFadeText => $"{_draft.Fade} %";
    public bool HasCrop => _draft.Crop is not null;
    public bool HasBlanks => _draft.Blanks.Count > 0;
    public string BlanksText => _draft.Blanks.Count.Plural("area") + " blanked out";

    /// <summary>The side panel shows neither a form nor a tool panel.</summary>
    public bool IsSidePanelFree => !IsFloorFormOpen && !IsSimplifying && !IsSettingScale && !IsWritingNote && !IsTracing;

    partial void OnIsFloorFormOpenChanged(bool value)
    {
        if (value && IsSimplifying) CancelSimplify();
        if (value && IsSettingScale) CancelSetScale();
        if (value && IsWritingNote) CancelNote();
        if (value && IsTracing) CloseTrace();
        OnPropertyChanged(nameof(IsSidePanelFree));
    }

    private void ChangeDraft(FloorMapAdjustments next)
    {
        _draft = next.Normalized();
        OnPropertyChanged(nameof(DraftGrayscale));
        OnPropertyChanged(nameof(DraftCleanUp));
        OnPropertyChanged(nameof(DraftDarkFriendly));
        OnPropertyChanged(nameof(DraftFade));
        OnPropertyChanged(nameof(DraftAngle));
        OnPropertyChanged(nameof(DraftAngleText));
        OnPropertyChanged(nameof(DraftFadeText));
        OnPropertyChanged(nameof(HasCrop));
        OnPropertyChanged(nameof(HasBlanks));
        OnPropertyChanged(nameof(BlanksText));
        RenderDrawing();
        RaiseScene();
    }

    partial void OnShowOriginalChanged(bool value)
    {
        RenderDrawing();
        RaiseScene();
    }

    partial void OnFloorChanged(SiteFloorMap? value)
    {
        if (value?.Id != _toolFloorId)
        {
            IsSimplifying = false;
            IsSettingScale = false;
            IsWritingNote = false;
            IsTracing = false;
            ClearProposals();
            IsStackView = false;
            _scalePoints = null;
            MeasureText = null;
        }

        _toolFloorId = value?.Id;
        OnPropertyChanged(nameof(ScaleText));
        RaiseTrace();
        OnPropertyChanged(nameof(ShowsFlatFloor));
        OnPropertyChanged(nameof(CanStack));
    }

    private int? _toolFloorId;

    partial void OnToolChangedMore(FloorMapTool value)
    {
        MeasureText = null;
        if (value != FloorMapTool.SetScale)
        {
            _scalePoints = null;
            IsSettingScale = false;
        }

        OnPropertyChanged(nameof(HasScalePoints));
        OnPropertyChanged(nameof(IsMeasuring));
    }

    public bool IsMeasuring => Tool == FloorMapTool.Measure;

    [RelayCommand]
    private void StartSimplify()
    {
        if (!CanEdit || Floor is not { } map) return;
        IsFloorFormOpen = false;
        IsSettingScale = false;
        _draft = map.Adjustments;
        ShowOriginal = false;
        IsSimplifying = true;
        ChangeDraft(_draft);
    }

    [RelayCommand]
    private void TurnLeft() => ChangeDraft(_draft with { QuarterTurns = _draft.QuarterTurns + 3 });

    [RelayCommand]
    private void TurnRight() => ChangeDraft(_draft with { QuarterTurns = _draft.QuarterTurns + 1 });

    [RelayCommand]
    private void StartCrop() => Tool = Tool == FloorMapTool.Crop ? FloorMapTool.Select : FloorMapTool.Crop;

    [RelayCommand]
    private void ClearCrop() => ChangeDraft(_draft with { Crop = null });

    [RelayCommand]
    private void StartBlankOut() => Tool = Tool == FloorMapTool.BlankOut ? FloorMapTool.Select : FloorMapTool.BlankOut;

    [RelayCommand]
    private void UndoBlank()
    {
        if (_draft.Blanks.Count == 0) return;
        var blanks = new System.Collections.Generic.List<MapRect>(_draft.Blanks);
        blanks.RemoveAt(blanks.Count - 1);
        ChangeDraft(_draft with { Blanks = blanks });
    }

    /// <summary>Reset to Original: every Simplify setting off (still a draft until Save).</summary>
    [RelayCommand]
    private void ResetSimplify() => ChangeDraft(FloorMapAdjustments.None);

    [RelayCommand]
    private void SaveSimplify()
    {
        if (!CanEdit || Floor?.Id is not { } id) return;
        var settings = _draft;
        if (!Try("Simplify", () => FloorMapManager.SaveAdjustments(id, settings))) return;
        IsSimplifying = false;
        Tool = FloorMapTool.Select;
        Reload();
    }

    [RelayCommand]
    private void CancelSimplify()
    {
        IsSimplifying = false;
        ShowOriginal = false;
        if (Tool is FloorMapTool.Crop or FloorMapTool.BlankOut) Tool = FloorMapTool.Select;
        RenderDrawing();
        RaiseScene();
    }

    /// <summary>A box drawn with Crop or Blank Out, in view pixels of the drawing as it is shown now.</summary>
    private void SimplifyDragged(ViewPoint from, ViewPoint to)
    {
        if (_transform is not { } t || !IsSimplifying) return;
        if (Math.Abs(from.X - to.X) < 4 || Math.Abs(from.Y - to.Y) < 4) return;
        if (Tool == FloorMapTool.Crop)
        {
            var crop = t.CropFor(from, to);
            Tool = FloorMapTool.Select;
            ChangeDraft(_draft with { Crop = crop });
        }
        else if (Tool == FloorMapTool.BlankOut)
        {
            var blanks = new System.Collections.Generic.List<MapRect>(_draft.Blanks) { t.ToOriginal(from, to) };
            ChangeDraft(_draft with { Blanks = blanks });
        }
    }

    // ------------------------------------------------------------------ Set Scale and Measure

    /// <summary>Set Scale is open: two clicks on a known length, then its length typed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSidePanelUnits), nameof(IsSidePanelFree))]
    private bool _isSettingScale;

    [ObservableProperty] private string? _scaleLength;
    [ObservableProperty] private string? _scaleMessage;

    public bool HasScalePoints => Tool == FloorMapTool.SetScale && ToolPoints.Count == 2 || _scalePoints is not null;
    private (MapPoint A, MapPoint B)? _scalePoints;

    public string ScaleText => Floor?.MetresPerPixel is { } mpp && Floor.PixelWidth > 0
        ? $"Scale set: the drawing is {Floor.PixelWidth * mpp:0.#} m across."
        : "No scale yet: Set Scale lets markers show distances and the walking route its length.";

    [RelayCommand]
    private void StartSetScale()
    {
        if (!CanEdit || Floor is null) return;
        IsFloorFormOpen = false;
        IsSimplifying = false;
        _scalePoints = null;
        ScaleLength = null;
        ScaleMessage = null;
        Tool = FloorMapTool.SetScale;
        IsSettingScale = true;
        OnPropertyChanged(nameof(HasScalePoints));
    }

    [RelayCommand]
    private void SaveScale()
    {
        if (!CanEdit || Floor is not { Id: { } id } map) return;
        if (_scalePoints is not { } points)
        {
            ScaleMessage = "Click the two ends of a length you know on the drawing.";
            return;
        }

        if (LengthParser.ParseMetres(ScaleLength) is not { } metres)
        {
            ScaleMessage = "Type the length between the two points, such as 4.5 m, 450 cm or 15 ft.";
            return;
        }

        var pixels = FloorMapGeometry.Pixels(points.A, points.B, map.PixelWidth, map.PixelHeight);
        if (pixels < 1)
        {
            ScaleMessage = "The two points are too close. Click the ends of a longer length.";
            return;
        }

        if (!Try("Set Scale", () => FloorMapManager.SaveScale(id, metres / pixels))) return;
        IsSettingScale = false;
        Tool = FloorMapTool.Select;
        Reload();
        OnPropertyChanged(nameof(ScaleText));
    }

    [RelayCommand]
    private void ClearScale()
    {
        if (!CanEdit || Floor?.Id is not { } id) return;
        if (!Try("Clear scale", () => FloorMapManager.SaveScale(id, null))) return;
        IsSettingScale = false;
        Tool = FloorMapTool.Select;
        Reload();
        OnPropertyChanged(nameof(ScaleText));
    }

    [RelayCommand]
    private void CancelSetScale()
    {
        IsSettingScale = false;
        _scalePoints = null;
        if (Tool == FloorMapTool.SetScale) Tool = FloorMapTool.Select;
    }

    /// <summary>Measure: two clicks show the distance (needs a scale). Everyone may measure.</summary>
    [RelayCommand]
    private void StartMeasure() => Tool = Tool == FloorMapTool.Measure ? FloorMapTool.Select : FloorMapTool.Measure;

    /// <summary>What Measure shows after its second click.</summary>
    [ObservableProperty] private string? _measureText;

    private void TwoPointClicked(MapPoint point)
    {
        if (ToolPoints.Count >= 2) ToolPoints.Clear();
        ToolPoints.Add(point);
        if (ToolPoints.Count == 2 && Floor is { } map)
        {
            if (Tool == FloorMapTool.SetScale) _scalePoints = (ToolPoints[0], ToolPoints[1]);
            else MeasureText = map.Metres(ToolPoints[0], ToolPoints[1]) is { } m
                ? $"{m:0.0} m ({m / 0.3048:0.#} ft)"
                : "Set the scale first to measure.";
        }

        OnPropertyChanged(nameof(HasScalePoints));
        RaiseScene();
    }
}
