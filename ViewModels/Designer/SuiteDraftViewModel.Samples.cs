using System.Collections.Generic;

namespace Olympus_2.ViewModels;

/// <summary>The draft's sample results: the chip beside each test of the outline (redesign C1, stage 1).</summary>
public partial class SuiteDraftViewModel
{
    /// <summary>
    /// True when drafts work out their sample results (the app turns it on with the designer timers; tests leave it off, or turn it
    /// on for the tests about the chips, because each pass builds a whole trial testing dialog).
    /// </summary>
    public static bool SampleResultsEnabled { get; set; }

    private bool _samplesStale = true;
    private bool _showsSamples = true;

    /// <summary>The sample result of each test by id, as of the last pass; empty before the first.</summary>
    public IReadOnlyDictionary<string, SampleResult> SampleResults { get; private set; } = new Dictionary<string, SampleResult>();

    /// <summary>
    /// True while the outline with its chips is on screen (the page sets it from the screen shown). While false a pass is only marked
    /// due, so typing on Edit Test or Input Pages never pays for chips nobody sees; it runs when the outline shows again.
    /// </summary>
    public bool ShowsSamples
    {
        get => _showsSamples;
        set
        {
            _showsSamples = value;
            if (value && _samplesStale) RefreshSampleResults();
        }
    }

    /// <summary>Called whenever the suite was validated again (every edit reaches it, early or at the pause): the chips are due too.</summary>
    private void OnRevalidated()
    {
        _samplesStale = true;
        if (_showsSamples) RefreshSampleResults();
    }

    /// <summary>Works the sample results out again and shows them on the outline; does nothing while <see cref="SampleResultsEnabled"/> is off.</summary>
    public void RefreshSampleResults()
    {
        if (!SampleResultsEnabled || _stopped) return;
        _samplesStale = false;
        IReadOnlyDictionary<string, SampleResult>? results = null;
        // A suite the engine cannot work out is logged and keeps the chips of the last good pass.
        if (Attempt(() => results = SuiteSampleResults.Compute(Definition, _modality), "The sample results of the suite draft could not be worked out.") is not null || results is null) return;
        SampleResults = results;
        Outline.SetSamples(results);
        OnPropertyChanged(nameof(SampleResults));
    }
}
