using System;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Olympus_2.Models;
using ShadUI;
using SkiaSharp;

namespace Olympus_2.ViewModels;

public partial class DashboardViewModel : PageViewModel
{
    public ISeries[] Series { get; set; }
        = new ISeries[]
        {
            new PieSeries<double> { Values = new double[] { 2 } },
            new PieSeries<double> { Values = new double[] { 4 } },
            new PieSeries<double> { Values = new double[] { 1 } },
            new PieSeries<double> { Values = new double[] { 4 } },
            new PieSeries<double> { Values = new double[] { 3 } }
        };

    [ObservableProperty] private EquipmentManager _equipmentManager = new();
    [ObservableProperty] private int _subfacilityCount;
    public DashboardViewModel()
    {
    }
   
}
    
