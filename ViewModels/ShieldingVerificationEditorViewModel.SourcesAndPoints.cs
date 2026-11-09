using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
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

public partial class ShieldingVerificationEditorViewModel
{
    // ------------------------------------------------------------------ check sources

    [RelayCommand]
    private void AddCheckSource() => OpenCheckSourceEditor(null);

    [RelayCommand]
    private void EditCheckSource()
    {
        if (SelectedCheckSource is { } source) OpenCheckSourceEditor(source);
    }

    private void OpenCheckSourceEditor(TestInstrument? existing)
    {
        if (!IsEditable) return;
        var editor = InstrumentEditorViewModel.ForCheckSource(Dialog, existing);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ => CheckSourceSaved(editor.Result))
            .Dismissible()
            .Show();
    }

    /// <summary>After the check-source dialog saves: reload the inventory and use the saved source.</summary>
    public void CheckSourceSaved(TestInstrument? saved)
    {
        LoadInventory();
        if (saved?.Id is not { } id) return;
        var source = CheckSources.FirstOrDefault(s => s.Id == id);
        if (source is null) return;
        if (SelectedCheckSource?.Id == id)
        {
            _v.UseCheckSource(source);         // edited: take the new snapshot
            _suppressSelection = true;
            SelectedCheckSource = source;
            _suppressSelection = false;
            UpdateInstrumentTexts();
            Changed(setup: true);
        }
        else
        {
            SelectedCheckSource = source;
        }
    }

    // ------------------------------------------------------------------ points

    [RelayCommand]
    private void Pick(FloorplanPick? pick)
    {
        if (pick is null) return;
        if (pick.Wall is not { } wall)
        {
            if (IsPlacingPoints && IsEditable) InfoMessage = "Click on a wall to place a point there.";
            return;
        }

        var barrier = Barriers.FirstOrDefault(b => b.Key == wall.Id);
        if (barrier is null)
        {
            InfoMessage = $"\"{wall.Name}\" has no barrier on this verification. Save the design so the wall becomes a barrier, then start a new verification.";
            return;
        }

        SelectedBarrier = barrier;
        if (IsPlacingPoints && IsEditable) AddPointTo(barrier, pick.World.X, pick.World.Y);
        else if (IsPlacingVoids && IsEditable) AddVoidTo(barrier, pick.World.X, pick.World.Y);
    }

    [RelayCommand]
    private void AddVoid()
    {
        if (SelectedBarrier is { } barrier && IsEditable) AddVoidTo(barrier, null, null);
    }

    /// <summary>Records a void on a barrier (at a floorplan position for walls) and shows it on the Void Test tab.</summary>
    public VoidViewModel AddVoidTo(VerificationBarrierViewModel barrier, double? x, double? y)
    {
        var row = barrier.VoidTest.AddVoid(x, y);
        SelectedBarrier = barrier;
        BarrierTabIndex = VoidTestTab;
        InfoMessage = null;
        return row;
    }

    [RelayCommand]
    private void RemoveVoid()
    {
        if (!IsEditable || SelectedBarrier?.VoidTest is not { SelectedVoid: { } gap } voidTest) return;
        voidTest.RemoveVoid(gap);
    }

    [RelayCommand]
    private void AddPoint()
    {
        if (SelectedBarrier is { } barrier && IsEditable) AddPointTo(barrier, null, null);
    }

    /// <summary>Adds a point to a barrier (at a floorplan position for walls), with the planner's distances.</summary>
    public VerificationPointViewModel AddPointTo(VerificationBarrierViewModel barrier, double? x, double? y)
    {
        var point = new ShieldingVerificationPoint
        {
            BarrierKey = barrier.Key, X = x, Y = y,
            Label = $"{barrier.Label} {(barrier.Points.Count + 1).ToString(CultureInfo.CurrentCulture)}",
            SourceDistance = VerificationText.Parse(PlannerSourceDistanceText) ?? SurveyPlanner.DefaultSourceDistance,
            DetectorDistance = VerificationText.Parse(PlannerDetectorDistanceText) ?? SurveyPlanner.DefaultDetectorDistance
        };
        var row = new VerificationPointViewModel(point, barrier, () => Changed(), () => IsReadOnly);
        barrier.Points.Add(row);
        Changed();
        SelectedBarrier = barrier;
        SelectedPoint = row;
        InfoMessage = null;
        return row;
    }

    [RelayCommand]
    private void RemovePoint()
    {
        if (SelectedPoint is not { } point || !IsEditable) return;
        point.Photos.RemoveAll();
        point.Barrier.Points.Remove(point);
        SelectedPoint = null;
        Changed();
    }
}
