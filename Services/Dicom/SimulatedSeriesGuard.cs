using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// Turns simulated series away from the places that would make a file into a real record (the DICOM Viewer
/// page's import and *Add image series*). Saving to a unit has its own backstop in the series saver.
/// </summary>
public static class SimulatedSeriesGuard
{
    /// <summary>The series that may be imported and how many simulated ones were turned away.</summary>
    public static (IReadOnlyList<ImportedSeries> Allowed, int Refused) Partition(IReadOnlyList<ImportedSeries> series)
    {
        var allowed = series.Where(s => !s.IsSimulated).ToList();
        return (allowed, series.Count - allowed.Count);
    }
}
