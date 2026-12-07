using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One corner of the selected occupied area, in metres, as the properties panel lists it.</summary>
public sealed partial class ZoneCornerRow : ObservableObject
{
    private readonly Action _edited;
    private bool _syncing;

    public ZoneCornerRow(Action edited) => _edited = edited;

    [ObservableProperty] private int _number;
    [ObservableProperty] private double _x;
    [ObservableProperty] private double _y;

    partial void OnXChanged(double value) => Edited();
    partial void OnYChanged(double value) => Edited();

    private void Edited()
    {
        if (!_syncing) _edited();
    }

    /// <summary>Shows the area's value without writing it back. Tiny differences are ignored so a box being typed in keeps its text.</summary>
    internal void Show(int number, Point p)
    {
        _syncing = true;
        try
        {
            Number = number;
            var x = Math.Round(p.X, 4);
            var y = Math.Round(p.Y, 4);
            if (Math.Abs(X - x) > 1e-9) X = x;
            if (Math.Abs(Y - y) > 1e-9) Y = y;
        }
        finally
        {
            _syncing = false;
        }
    }
}

/// <summary>The selected area's corner list: type exact corners, add one after any corner, remove one, or go back to a rectangle.</summary>
public partial class ShieldingDesignEditorViewModel
{
    private FloorplanZone? _cornerZone;

    /// <summary>The selected area's corners (empty for a plain rectangle, whose x, y, width and height say it all).</summary>
    public ObservableCollection<ZoneCornerRow> ZoneCorners { get; } = new();

    public bool HasZoneCorners => SelectedZone is { IsPolygon: true };
    public bool IsZoneRectangle => SelectedZone is { IsPolygon: false };

    /// <summary>Follows the selected area: rows are updated in place so a corner being typed keeps its box.</summary>
    private void SyncZoneCorners()
    {
        var zone = SelectedZone;
        if (!ReferenceEquals(zone, _cornerZone))
        {
            if (_cornerZone is not null) _cornerZone.PropertyChanged -= OnCornerZoneChanged;
            _cornerZone = zone;
            if (zone is not null) zone.PropertyChanged += OnCornerZoneChanged;
        }

        var corners = zone is { IsPolygon: true } ? zone.Corners() : Array.Empty<Point>();
        while (ZoneCorners.Count > corners.Length) ZoneCorners.RemoveAt(ZoneCorners.Count - 1);
        while (ZoneCorners.Count < corners.Length) ZoneCorners.Add(new ZoneCornerRow(ApplyZoneCorners));
        for (var i = 0; i < corners.Length; i++) ZoneCorners[i].Show(i + 1, corners[i]);
        OnPropertyChanged(nameof(HasZoneCorners));
        OnPropertyChanged(nameof(IsZoneRectangle));
    }

    private void OnCornerZoneChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is FloorplanZone { IsReshaping: true }) return;
        if (e.PropertyName is nameof(FloorplanZone.X) or nameof(FloorplanZone.Y) or nameof(FloorplanZone.Width)
            or nameof(FloorplanZone.Height) or nameof(FloorplanZone.Outline))
            SyncZoneCorners();
    }

    /// <summary>A corner typed in the panel: the area takes the whole list.</summary>
    private void ApplyZoneCorners()
    {
        if (SelectedZone is not { IsPolygon: true } z || ZoneCorners.Count < 3) return;
        z.SetCorners(ZoneCorners.Select(r => new Point(r.X, r.Y)).ToList());
    }

    /// <summary>Adds a corner halfway along the edge after <paramref name="row"/>.</summary>
    [RelayCommand]
    private void AddZoneCorner(ZoneCornerRow? row)
    {
        if (SelectedZone is not { IsPolygon: true } z || row is null) return;
        var list = z.Corners().ToList();
        var i = ZoneCorners.IndexOf(row);
        if (i < 0) return;
        var a = list[i];
        var b = list[(i + 1) % list.Count];
        list.Insert(i + 1, new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2));
        z.SetCorners(list);
    }

    [RelayCommand]
    private void RemoveZoneCorner(ZoneCornerRow? row)
    {
        if (SelectedZone is not { IsPolygon: true } z || row is null) return;
        var list = z.Corners().ToList();
        var i = ZoneCorners.IndexOf(row);
        if (i < 0 || list.Count <= 3) return;
        list.RemoveAt(i);
        z.SetCorners(list);
    }

    /// <summary>Turns a rectangle into a shape with four corners that can be moved one by one.</summary>
    [RelayCommand]
    private void EditZoneCorners()
    {
        if (SelectedZone is { IsPolygon: false } z) z.SetCorners(z.Corners());
    }

    /// <summary>Back to the area's bounding rectangle.</summary>
    [RelayCommand]
    private void MakeZoneRectangle() => SelectedZone?.MakeRectangle();
}
