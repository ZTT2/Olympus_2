using System.Globalization;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus.Simulation.Pipeline;

namespace Olympus.Simulation.Tests;

/// <summary>
/// Chest lesions on Sim Rad's chest films (D223, explicit, about a minute a film): each lesion's film against the same view without it.
/// A right pneumothorax darkens the right upper zone; a left 500 mL haemothorax lightens the left lower zone, erect (PA) and supine
/// (portable AP). Images (12-bit, little-endian, width/height header) and a report go to %TEMP%/olympus-dx-chest-*.
/// </summary>
public class DxChestLesionsPhysicsTests(ITestOutputHelper output)
{
    public static TheoryData<string, RadiographView, string> Films => new()
    {
        { "pa-ptx-right", RadiographView.ChestPa, "ptx" },
        { "pa-htx-left", RadiographView.ChestPa, "htx" },
        { "portable-htx-left", RadiographView.ChestApPortable, "htx" },
    };

    private sealed record Zones(double RightUpper, double LeftUpper, double RightLower, double LeftLower);

    [Theory(Explicit = true)]
    [MemberData(nameof(Films))]
    public void A_chest_lesion_shows_on_its_side(string name, RadiographView view, string lesion)
    {
        ChestLesion[] lesions = lesion == "ptx" ? [ChestLesion.Pneumothorax(patientLeft: false)] : [ChestLesion.Haemothorax(patientLeft: true)];
        Zones normal = Film(view.ToString().ToLowerInvariant() + "-normal", view, []);
        Zones with = Film(name, view, lesions);

        if (lesion == "ptx") Assert.True(with.RightUpper < normal.RightUpper - 100, "the pneumothorax side should darken");
        else Assert.True(with.LeftLower - normal.LeftLower > with.RightLower - normal.RightLower + 100, "the haemothorax side should lighten low down");
    }

    // Mean presentation value in the upper and lower halves of each lung field (a quarter of the panel width either side of the middle).
    // Display orientation: PA and AP films both show the patient's right on the viewer's left.
    private Zones Film(string name, RadiographView view, ChestLesion[] lesions)
    {
        RadiographResult r = new RadiographPipeline().Run(new RadiographRequest(AnatomicalPhantom.AdultMale, view) { ChestLesions = lesions },
            TestContext.Current.CancellationToken);
        double Mean(int c0, int c1, int r0, int r1)
        {
            double s = 0; long n = 0;
            for (int y = r0; y < r1; y++) for (int x = c0; x < c1; x++) { s += r.ForPresentation[y * r.Columns + x]; n++; }
            return s / n;
        }
        int w = r.Columns, h = r.Rows;
        var z = new Zones(Mean(w / 8, w * 3 / 8, h / 4, h / 2), Mean(w * 5 / 8, w * 7 / 8, h / 4, h / 2),
            Mean(w / 8, w * 3 / 8, h / 2, h * 3 / 4), Mean(w * 5 / 8, w * 7 / 8, h / 2, h * 3 / 4));
        string line = string.Create(CultureInfo.InvariantCulture,
            $"{name}: {r.Mas:F2} mAs, EI {r.ExposureIndex:F0}; right/left upper {z.RightUpper:F0}/{z.LeftUpper:F0}, lower {z.RightLower:F0}/{z.LeftLower:F0}; {r.Seconds.Values.Sum():F0} s");
        output.WriteLine(line);
        File.AppendAllLines(Path.Combine(Path.GetTempPath(), "olympus-dx-chest-report.txt"), [line]);
        using var bw = new BinaryWriter(File.Create(Path.Combine(Path.GetTempPath(), $"olympus-dx-chest-{name}.raw")));
        bw.Write(r.Columns);
        bw.Write(r.Rows);
        foreach (ushort px in r.ForPresentation) bw.Write(px);
        return z;
    }
}
