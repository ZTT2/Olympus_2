using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;

namespace Olympus_2.ViewModels;

/// <summary>One scan position row: its label, distance along the barrier and reading box.</summary>
public partial class ScanPositionViewModel : ObservableObject
{
    private readonly ScanLaneViewModel _lane;
    private bool _showing;

    public ScanPositionViewModel(ScanLaneViewModel lane, int index)
    {
        _lane = lane;
        Index = index;
    }

    public int Index { get; }

    [ObservableProperty] private string _label = "";
    [ObservableProperty] private string _alongText = "";
    [ObservableProperty] private string? _readingText;
    [ObservableProperty] private bool _isAbove;

    public bool IsReadOnly => _lane.IsReadOnly;

    internal void Show(ScanPosition p, bool keepText)
    {
        _showing = true;
        Label = p.Label;
        AlongText = p.AlongText;
        if (!keepText) ReadingText = VerificationText.Format(p.Reading);
        IsAbove = p.IsAbove;
        _showing = false;
    }

    partial void OnReadingTextChanged(string? value)
    {
        if (!_showing) _lane.SetReading(Index, VerificationText.Parse(value));
    }

    internal void RefreshAccess() => OnPropertyChanged(nameof(IsReadOnly));
}

/// <summary>
/// The scan lane of a barrier's void test (SHD.12): Generate lays out numbered positions at a spacing along the barrier, the reading
/// boxes take one value each (Tab moves on), and a heat-map strip colours the positions above the void threshold. Record Voids adds a
/// void for every position above it (at its place on the wall when the barrier is drawn). Stored on the barrier as JSON.
/// </summary>
public partial class ScanLaneViewModel : ObservableObject
{
    private readonly BarrierVoidTestViewModel _voidTest;
    private readonly VerificationSectionContext _context;
    private ScanLane? _lane;
    private double? _threshold;
    private string? _unit;

    public ScanLaneViewModel(BarrierVoidTestViewModel voidTest, VerificationSectionContext context)
    {
        _voidTest = voidTest;
        _context = context;
        _lane = ScanLane.Parse(voidTest.Barrier.ScanLane);
        var length = Wall?.Length;
        SpacingText = VerificationText.Format(_lane?.Spacing ?? 0.3);
        StartText = VerificationText.Format(_lane?.Start ?? 0);
        HeightText = VerificationText.Format(_lane?.Height ?? 1.0);
        CountText = (_lane?.Count ?? (length is { } l ? ScanLane.CountFor(l, 0.3) : 10)).ToString(CultureInfo.CurrentCulture);
        Rebuild();
    }

    public ObservableCollection<ScanPositionViewModel> Positions { get; } = new();

    [ObservableProperty] private string? _countText;
    [ObservableProperty] private string? _spacingText;
    [ObservableProperty] private string? _startText;
    [ObservableProperty] private string? _heightText;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private HeatMapData _strip = HeatMapData.Empty;

    public HeatMapScale StripScale => ScanLane.StripScale;
    public bool IsReadOnly => _context.IsReadOnly;
    public bool HasLane => _lane is not null;

    /// <summary>"3 of 12 positions above the threshold", or what is missing.</summary>
    public string SummaryText
    {
        get
        {
            if (_lane is null) return "No scan lane. Set the positions and press Generate.";
            var positions = _lane.Positions(_threshold);
            var read = positions.Count(p => p.Reading is not null);
            if (_threshold is null) return $"{read} of {positions.Count} positions read. No void threshold yet: enter a baseline or measure the points.";
            var above = positions.Count(p => p.IsAbove);
            return $"{read} of {positions.Count} positions read · {above} above the threshold";
        }
    }

    public bool HasAbove => _lane?.Positions(_threshold).Any(p => p.IsAbove) == true;

    private FloorplanWall? Wall => _context.FindWall?.Invoke(_voidTest.Barrier.BarrierKey);

    /// <summary>"Wall 4.2 m long" when the barrier is drawn, so the count can be checked.</summary>
    public string? WallLengthText => Wall?.Length is { } l and > 0 ? $"Barrier {l.ToString("0.##", CultureInfo.CurrentCulture)} m long" : null;

    [RelayCommand]
    private void Generate()
    {
        if (IsReadOnly) return;
        Message = null;
        var spacing = VerificationText.Parse(SpacingText);
        var start = VerificationText.Parse(StartText) ?? 0;
        var height = VerificationText.Parse(HeightText);
        if (spacing is not > 0)
        {
            Message = "Enter the spacing between positions in metres (e.g. 0.3).";
            return;
        }

        if (!int.TryParse(CountText, NumberStyles.Integer, CultureInfo.CurrentCulture, out var count) || count < 1)
        {
            if (Wall?.Length is { } l and > 0) count = ScanLane.CountFor(l, spacing.Value, start);
            else
            {
                Message = "Enter how many positions to scan.";
                return;
            }
        }

        _lane = ScanLane.Generate(count, spacing.Value, start, height, _lane);
        CountText = _lane.Count.ToString(CultureInfo.CurrentCulture);
        Store();
        Rebuild();
    }

    /// <summary>Fits the count to the drawn barrier at the current spacing.</summary>
    [RelayCommand]
    private void FitToBarrier()
    {
        if (Wall?.Length is not { } l || l <= 0 || VerificationText.Parse(SpacingText) is not { } spacing || spacing <= 0) return;
        CountText = ScanLane.CountFor(l, spacing, VerificationText.Parse(StartText) ?? 0).ToString(CultureInfo.CurrentCulture);
    }

    [RelayCommand]
    private void Clear()
    {
        if (IsReadOnly || _lane is null) return;
        _lane = null;
        Store();
        Rebuild();
    }

    /// <summary>Records a void at every position above the threshold that has no void yet.</summary>
    [RelayCommand]
    private void RecordVoids()
    {
        if (IsReadOnly || _lane is null) return;
        var wall = Wall;
        var added = 0;
        foreach (var p in _lane.Positions(_threshold).Where(p => p.IsAbove))
        {
            var description = $"Scan lane {p.Label} at {p.AlongText}";
            if (_voidTest.Voids.Any(v => v.Void.Description == description)) continue;
            Point? at = wall is null ? null : _lane.PointOn(wall.Start, wall.End, p.Number - 1);
            var row = _voidTest.AddVoid(at?.X, at?.Y, p.Reading, description);
            row.Void.HeightAboveFloor = _lane.Height;
            added++;
        }

        Message = added == 0 ? "Every position above the threshold already has a void." : $"{added} void{(added == 1 ? "" : "s")} recorded.";
    }

    internal void SetReading(int index, double? reading)
    {
        if (_lane is null || IsReadOnly) return;
        _lane = _lane.WithReading(index, reading);
        Store();
        Refresh(keepText: true);
    }

    /// <summary>The void threshold and reading unit of the latest evaluation.</summary>
    internal void Show(double? threshold, string? unit)
    {
        _threshold = threshold;
        _unit = unit;
        Refresh(keepText: true);
    }

    internal void RefreshAccess()
    {
        OnPropertyChanged(nameof(IsReadOnly));
        foreach (var p in Positions) p.RefreshAccess();
    }

    private void Store()
    {
        _voidTest.Barrier.ScanLane = _lane?.ToJson();
        _context.Changed();
    }

    private void Rebuild()
    {
        Positions.Clear();
        if (_lane is not null)
            for (var i = 0; i < _lane.Count; i++) Positions.Add(new ScanPositionViewModel(this, i));
        Refresh(keepText: false);
    }

    private void Refresh(bool keepText)
    {
        var positions = _lane?.Positions(_threshold) ?? [];
        for (var i = 0; i < Positions.Count && i < positions.Count; i++) Positions[i].Show(positions[i], keepText);
        Strip = _lane?.Strip(_threshold, _unit) ?? HeatMapData.Empty;
        OnPropertyChanged(nameof(HasLane));
        OnPropertyChanged(nameof(HasAbove));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(WallLengthText));
    }
}
