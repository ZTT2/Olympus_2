using Avalonia.Headless.XUnit;
using Olympus_2.Models.Imaging;
using Olympus_2.Services;

namespace Olympus_2.Tests.Imaging;

/// <summary>A04-30 (WP-75): a failed load of the standard palettes logs one warning, the first time, and the fallback list still works.</summary>
public class ColourLutLoadWarningTests
{
    [AvaloniaFact]
    public void A_failed_standard_palette_load_logs_one_warning_only()
    {
        var saved = ColourLuts.StandardPalettes;
        var marker = $"forced failure {Guid.NewGuid():N}";
        try
        {
            ColourLuts.ResetAllCache();
            ColourLuts.StandardPalettes = () => throw new InvalidOperationException(marker);
            Assert.Contains(ColourLuts.All, lut => lut.Name == "Hot Iron");
            _ = ColourLuts.All;   // retried, failed again: no second warning
            _ = ColourLuts.ByName("PET");

            using var stream = new FileStream(LogService.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var text = new StreamReader(stream).ReadToEnd();
            var at = text.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(at >= 0, "no warning was logged");
            Assert.Equal(-1, text.IndexOf(marker, at + marker.Length, StringComparison.Ordinal));
            Assert.Contains("[WARN] The standard colour palettes could not be loaded", text);
        }
        finally
        {
            ColourLuts.StandardPalettes = saved;
            ColourLuts.ResetAllCache();
        }
    }
}
