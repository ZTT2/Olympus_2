using System.Security.Cryptography;
using Avalonia.Headless.XUnit;
using Olympus_2.Services.Imaging;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// The DICOM standard palettes packaged under Assets/Luts (loaded through the Avalonia asset loader, hence
/// [AvaloniaFact]). Expected entries are literals from DICOM PS3.6 Annex B, Tables B.1.1.2-2 (Hot Iron),
/// B.1.2.2 (PET), B.1.3.2 (Hot Metal Blue) and B.1.4.2 (PET 20 Step):
/// https://dicom.nema.org/medical/dicom/current/output/html/part06.html (sections B.1.1.2 to B.1.4.2).
/// The standard's tables are 8-bit already, so the files hold its values unscaled.
/// </summary>
public class LutFilesTests
{
    // name, first row, second row, last row (all as 0xFFRRGGBB)
    public static TheoryData<string, uint, uint, uint> Entries => new()
    {
        { "HotIron", 0xFF000000, 0xFF020000, 0xFFFFFFFF },
        { "Pet", 0xFF000000, 0xFF000201, 0xFFFFFFFF },
        { "HotMetalBlue", 0xFF000000, 0xFF000002, 0xFFFFFFFF },
        { "Pet20Step", 0xFF000000, 0xFF000000, 0xFFFFFFFF },
    };

    public static TheoryData<string, string> Hashes => new()
    {
        { "HotIron", "0BDC75140314249799C6540591C09312AD513C0289E64E11D7EF6426177C6CA2" },
        { "Pet", "AC7C26F3412C45AFB03B2196EE238087041B097414C765D9A1286A13D777CD1F" },
        { "HotMetalBlue", "43DA08B45F9637D974039D00726BB60E29DC78898419C65D0A160FA39F8AD62A" },
        { "Pet20Step", "C589A7C69B5B07713E5550A141187FCC3CC38DD54EA35E5F1D8C585C126A772C" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Entries))]
    public void Each_palette_has_256_rows_and_the_published_first_and_last_entries(
        string name, uint first, uint second, uint last)
    {
        var lut = LutFiles.Load(name);

        Assert.Equal(256, lut.Length);
        Assert.Equal(first, lut[0]);
        Assert.Equal(second, lut[1]);
        Assert.Equal(last, lut[255]);
        Assert.All(lut, v => Assert.Equal(0xFFu, v >> 24));
    }

    [AvaloniaTheory]
    [MemberData(nameof(Hashes))]
    public void Each_palette_file_has_the_pinned_hash(string name, string sha256)
    {
        using var stream = LutFiles.Open(name);
        using var ms = new MemoryStream();
        stream.CopyTo(ms);

        Assert.Equal(sha256, Convert.ToHexString(SHA256.HashData(ms.ToArray())));
    }

    [Fact]
    public void A_malformed_file_is_refused_with_a_clear_message()
    {
        Assert.Contains("expected 256", Assert.Throws<FormatException>(() => LutFiles.Parse("X", "0 0 0\r\n")).Message);
        var rows = string.Concat(Enumerable.Repeat("1 2 3\r\n", 255)) + "1 2\r\n";
        Assert.Contains("row 256", Assert.Throws<FormatException>(() => LutFiles.Parse("X", rows)).Message);
        rows = string.Concat(Enumerable.Repeat("1 2 3\r\n", 255)) + "1 2 300\r\n";
        Assert.Contains("300", Assert.Throws<FormatException>(() => LutFiles.Parse("X", rows)).Message);
    }
}
