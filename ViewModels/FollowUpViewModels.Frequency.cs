using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// The Frequency view (FUP.14): which tests fail most, per modality and make and model, across every site and every follow-up ever
// opened (open and resolved). It informs test suite tolerances and advice to clients. The filter bar's search filters it.
public partial class FollowUpsViewModel
{
    public const string FrequencyMode = "Frequency";

    public bool IsFrequency => Filters.ViewMode == FrequencyMode;

    private List<FailureFrequency> _frequencies = new();

    /// <summary>The lines shown: the search applied, most failures first.</summary>
    public BulkObservableCollection<FailureFrequency> Frequencies { get; } = new();

    public bool HasNoFrequencies => Frequencies.Count == 0;

    private void LoadFrequencies() => _ = Loading.Run("the failure counts", TestIssues.FailureFrequencies, rows =>
    {
        _frequencies = rows;
        ApplyFrequencyFilter();
    });

    private void ApplyFrequencyFilter()
    {
        var query = Filters.Query;
        Frequencies.ReplaceAll(_frequencies.Where(f => query.Matches(f.TestName, f.Modality, f.MakeModel)));
        OnPropertyChanged(nameof(HasNoFrequencies));
    }

    /// <summary>The frequency lines as a spreadsheet (Export List… in the Frequency view).</summary>
    public static string FrequencyCsv(IEnumerable<FailureFrequency> rows) => Services.CsvWriter.Build(
        ["Modality", "Make and model", "Failed test", "Failures", "Open now", "Units", "Sites", "Last opened"],
        rows.Select(f => new[]
        {
            f.Modality, f.MakeModel, f.TestName, f.Failures.ToString(System.Globalization.CultureInfo.InvariantCulture),
            f.OpenNow.ToString(System.Globalization.CultureInfo.InvariantCulture), f.Units.ToString(System.Globalization.CultureInfo.InvariantCulture),
            f.Sites.ToString(System.Globalization.CultureInfo.InvariantCulture), f.LastOpened?.ToLocalTime().ToIsoDay()
        }));
}
