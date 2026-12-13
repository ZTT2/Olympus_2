using System;
using System.Collections.Generic;
using Olympus_2.Models.Qc;

namespace Olympus_2.ViewModels;

// QC.15: the unit's QC trend beside a test that has a QC twin (water CT number, noise, uniformity …), for the year before the test.
public partial class TestEntryViewModel
{
    private QcTwinTrend? _qcTwin;

    /// <summary>The twin check's trend over the year before the test; null when the test has no twin or too few QC values.</summary>
    internal void SetQcTwin(QcTwinTrend? trend)
    {
        _qcTwin = trend;
        RefreshQcTwin();
    }

    /// <summary>The trend shows: there is one and the dialog's "Show QC beside matching tests" option is on.</summary>
    public bool HasQcTwin => _qcTwin is not null && _owner.ShowQcTwins;

    public IReadOnlyList<double> QcTwinPoints => _qcTwin?.Points ?? Array.Empty<double>();

    /// <summary>"QC: Water phantom: mean CT number · 238 values … · mean 0.8 HU (SD 0.6) · none out of limit".</summary>
    public string QcTwinText => _qcTwin?.Text ?? string.Empty;

    internal void RefreshQcTwin()
    {
        OnPropertyChanged(nameof(HasQcTwin));
        OnPropertyChanged(nameof(QcTwinPoints));
        OnPropertyChanged(nameof(QcTwinText));
    }
}
