using System.Globalization;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// SUI.16: typical minutes per test, totalled per suite for visit planning.
public sealed partial class TestEditorViewModel
{
    /// <summary>The typical minutes box: blank for not set; a number above 0 and at most one day, else the box keeps the old value.</summary>
    public string MinutesText
    {
        get => Test.Minutes is { } m ? m.ToString("0.##", CultureInfo.CurrentCulture) : string.Empty;
        set
        {
            var text = value?.Trim() ?? string.Empty;
            double? minutes = null;
            if (text.Length > 0)
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var parsed) || parsed <= 0 || parsed > SuiteJson.MaxTestMinutes) return;
                minutes = parsed;
            }
            Set(Test.Minutes, minutes, v => Test.Minutes = v);
        }
    }

    /// <summary>The suite's estimate with this test's minutes: "Suite: about 4.5 h"; empty without any minutes set.</summary>
    public string SuiteMinutesText =>
        _context?.Definition is { } d && SuiteMinutes.Estimate(d) is { HasEstimate: true } e ? "Suite: " + e.Text : string.Empty;
}
