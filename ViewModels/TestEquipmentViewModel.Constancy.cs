using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

// Test Equipment: a check source's Constancy chart (measured against decay-corrected expected activity, ± 5 % and ± 10 % limits)
// and its constancy readings (Record Reading, Delete).
public partial class TestEquipmentViewModel
{
    /// <summary>The selected instrument is a check source: the detail pane shows its Constancy section.</summary>
    public bool SelectedIsCheckSource => Selected?.IsCheckSource == true;

    /// <summary>The selected check source's readings with their expected activity, newest first (the list under the chart).</summary>
    public BulkObservableCollection<ConstancyPoint> ConstancyPoints { get; } = new();

    public bool HasConstancyReadings => ConstancyPoints.Count > 0;

    [ObservableProperty] private ISeries[] _constancySeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _constancyXAxes = { ChartStyle.Axis() };
    [ObservableProperty] private Axis[] _constancyYAxes = { ChartStyle.Axis() };
    [ObservableProperty] private IReadOnlyList<ChartKey> _constancyKey = Array.Empty<ChartKey>();

    /// <summary>Under the chart: what the chart shows, or why there is nothing to show.</summary>
    [ObservableProperty] private string _constancyNote = string.Empty;

    private void LoadConstancy()
    {
        OnPropertyChanged(nameof(SelectedIsCheckSource));
        var source = Selected;
        var readings = new List<ConstancyReading>();
        if (source is { IsCheckSource: true, Id: { } id })
            Try("Test equipment", () => readings = CheckSourceConstancy.ReadingsOf(id), failure: "Could not read the constancy readings.");
        var points = source is null ? new List<ConstancyPoint>() : CheckSourceConstancy.Points(source, readings);
        ConstancyPoints.ReplaceAll(Enumerable.Reverse(points).ToList());
        OnPropertyChanged(nameof(HasConstancyReadings));
        BuildConstancyChart(points);
    }

    private void BuildConstancyChart(List<ConstancyPoint> points)
    {
        ConstancySeries = Array.Empty<ISeries>();
        ConstancyKey = Array.Empty<ChartKey>();
        var charted = points.Where(p => p.PercentDifference is not null).ToList();
        ConstancyNote = points.Count == 0
            ? "No constancy readings yet. Record the activity you measure (in a dose calibrator, say) to see it against the certificate activity decayed to that day."
            : charted.Count == 0
                ? "No expected activity: record the source's activity, reference date and nuclide (Edit) to compare readings with it."
                : $"Measured against expected activity (decay-corrected), % difference. Limits ± {CheckSourceConstancy.WarningPercent:0} % and ± {CheckSourceConstancy.ActionPercent:0} %.";
        if (charted.Count == 0) return;

        var count = charted.Count;
        var series = new List<ISeries> { ChartStyle.Line("Difference", charted.Select(p => p.PercentDifference)) };
        var key = new List<ChartKey> { new("Measured vs expected (%)", ChartStyle.Primary) };
        series.Add(ChartStyle.LimitLine("+5 %", CheckSourceConstancy.WarningPercent, count, ChartStyle.Warning, 1));
        series.Add(ChartStyle.LimitLine("−5 %", -CheckSourceConstancy.WarningPercent, count, ChartStyle.Warning, 1));
        series.Add(ChartStyle.LimitLine("+10 %", CheckSourceConstancy.ActionPercent, count, ChartStyle.Error, 1));
        series.Add(ChartStyle.LimitLine("−10 %", -CheckSourceConstancy.ActionPercent, count, ChartStyle.Error, 1));
        key.Add(new ChartKey($"± {CheckSourceConstancy.WarningPercent:0} %", ChartStyle.Warning, Dashed: true));
        key.Add(new ChartKey($"± {CheckSourceConstancy.ActionPercent:0} %", ChartStyle.Error, Dashed: true));
        ConstancySeries = series.ToArray();
        ConstancyKey = key;
        ConstancyXAxes = new[] { ChartStyle.Axis(charted.Select(p => p.DateText).ToArray()) };
        ConstancyYAxes = new[] { ChartStyle.Axis(labeler: v => CheckSourceConstancy.FormatPercent(v)) };
    }

    /// <summary>Record Reading: a constancy reading of the selected check source.</summary>
    [RelayCommand]
    private void RecordConstancyReading()
    {
        if (!CanEdit || Selected is not { IsCheckSource: true, Id: not null } source) return;
        var meters = Items.Where(i => !i.IsRetired && !i.IsCheckSource).ToList();
        var editor = new ConstancyReadingViewModel(Dialog, source, meters);
        Dialog.CreateDialog(editor)
            .WithSuccessCallback(_ =>
            {
                LoadConstancy();
                NotifyUser("Test equipment", "Constancy reading recorded");
            })
            .Show();
    }

    [RelayCommand]
    private void DeleteConstancyReading(ConstancyPoint? point)
    {
        if (!CanEdit || point?.Reading.Id is not { } id) return;
        Dialog.CreateDialog("Delete this constancy reading?", point.Summary)
            .WithPrimaryButton("Delete", () =>
                {
                    Dialog.Close(true);
                    if (Try("Test equipment", () => CheckSourceConstancy.Delete(id), "Reading deleted", "Could not delete the reading.")) LoadConstancy();
                },
                DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel", () => Dialog.Close(false))
            .Dismissible()
            .Show();
    }
}
