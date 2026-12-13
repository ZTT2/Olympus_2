namespace Olympus_2.ViewModels;

/// <summary>TST.07: the input's readings with the ticked instrument's calibration factors applied, shown beside the raw values.</summary>
public partial class TestInputViewModel
{
    private (string Text, string Tip)? Correction => _entry.Owner.CorrectionFor(this);

    /// <summary>"Corrected 1.024 mGy"; empty when nothing is corrected.</summary>
    public string CorrectedText => Correction?.Text ?? string.Empty;

    /// <summary>The factors applied and what could not be applied.</summary>
    public string? CorrectedTip => Correction?.Tip;

    public bool HasCorrected => CorrectedText.Length > 0;

    internal void RefreshCorrection()
    {
        OnPropertyChanged(nameof(CorrectedText));
        OnPropertyChanged(nameof(CorrectedTip));
        OnPropertyChanged(nameof(HasCorrected));
    }
}
