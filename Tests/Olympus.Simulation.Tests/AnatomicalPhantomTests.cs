using Olympus.Simulation.Materials.Tissues;
using Olympus.Simulation.Phantoms.Anatomy;

namespace Olympus.Simulation.Tests;

/// <summary>The built-in anatomical phantom (BodyParts3D 4.0 + generated anatomy): format, closed meshes, tissues and body sense.</summary>
public class AnatomicalPhantomTests
{
    private static readonly AnatomicalPhantom Male = AnatomicalPhantom.AdultMale;
    private static readonly TissueLibrary Tissues = TissueLibrary.BuiltIn;

    [Fact]
    public void Built_in_adult_male_loads()
    {
        Assert.Equal("bp3d-adult-male@1", Male.KeyAtVersion);
        Assert.Contains("CC BY 4.0", Male.SourceTag, StringComparison.Ordinal);
        Assert.True(Male.Structures.Count > 2000, $"Only {Male.Structures.Count} structures.");
    }

    [Fact]
    public void Every_structure_has_a_known_tissue_class()
    {
        var unknown = Male.Structures.Where(s => !Tissues.Contains(s.TissueKey)).Select(s => $"{s.Name}: {s.TissueKey}").ToList();
        Assert.Empty(unknown);
    }

    [Fact]
    public void Every_structure_is_a_closed_outward_mesh()
    {
        var bad = Male.Structures.Where(s => !s.IsClosed || !(s.VolumeMl > 0)).Select(s => s.Name).ToList();
        Assert.Empty(bad);
    }

    [Fact]
    public void Body_and_lungs_have_adult_volumes()
    {
        double body = Male.Structures.Where(s => s.TissueKey == "adipose" && s.Name.StartsWith("Body", StringComparison.Ordinal)).Sum(s => s.VolumeMl);
        Assert.InRange(body, 60_000, 85_000);   // reference adult male: 73 kg at about 1.05 g/ml (ICRP 89)
        var lungs = Male.Structures.Where(s => s.TissueKey == "lung").ToList();
        Assert.Equal(2, lungs.Count);
        Assert.InRange(lungs.Sum(s => s.VolumeMl), 2_500, 4_500);
        Assert.True(lungs.Single(s => s.Name == "Right lung").VolumeMl > lungs.Single(s => s.Name == "Left lung").VolumeMl);
    }

    [Theory]
    // ICRP Publication 89 adult male reference masses (g); BodyParts3D is one man, so ±40 % is the sanity band, not a fit.
    [InlineData("liver", 1800)]
    [InlineData("spleen", 150)]
    [InlineData("pancreas", 140)]
    public void Organ_masses_are_near_the_ICRP_reference_man(string tissue, double referenceGrams)
    {
        double grams = Male.Structures.Where(s => s.TissueKey == tissue).Sum(s => s.VolumeMl) * Tissues.Get(tissue).DensityGPerCm3.Value;
        Assert.InRange(grams, 0.6 * referenceGrams, 1.4 * referenceGrams);
    }

    [Fact]
    public void Kidneys_are_cortex_around_a_medulla()
    {
        double cortex = Male.Structures.Where(s => s.TissueKey == "kidney-cortex").Sum(s => s.VolumeMl);
        double medulla = Male.Structures.Where(s => s.TissueKey == "kidney-medulla").Sum(s => s.VolumeMl);
        Assert.True(medulla > 0 && medulla < cortex, $"cortex {cortex:0} ml, medulla {medulla:0} ml");
    }

    [Fact]
    public void Winning_order_puts_skin_last_and_body_fat_first()
    {
        var order = Male.InWinningOrder();
        Assert.Equal("adipose", order[0].TissueKey);
        Assert.Equal(90, order[^1].Priority);
    }

    [Fact]
    public void Format_round_trips_within_the_quantisation_step()
    {
        var cube = Cube("cube", 10, 20);
        using var ms = new MemoryStream();
        AnatomyFormat.Write(ms, "test", 3, "source", "2026-12-02", [cube]);
        ms.Position = 0;
        AnatomicalPhantom p = AnatomicalPhantom.Read(ms);
        Assert.Equal("test@3", p.KeyAtVersion);
        AnatomyStructure s = Assert.Single(p.Structures);
        Assert.Equal(cube.Triangles, s.Triangles);
        for (int i = 0; i < cube.Vertices.Length; i++) Assert.Equal(cube.Vertices[i], s.Vertices[i], 0.001f);
        Assert.True(s.IsClosed);
        Assert.Equal(8.0, s.VolumeMl, 6); // 20 mm cube
    }

    [Fact]
    public void A_corrupt_file_is_refused()
    {
        using var ms = new MemoryStream();
        AnatomyFormat.Write(ms, "test", 1, "source", "2026-12-02", [Cube("cube", 0, 5)]);
        byte[] bytes = ms.ToArray();
        bytes[^3] ^= 0x5A;
        Assert.Throws<InvalidDataException>(() => AnatomicalPhantom.Read(new MemoryStream(bytes)));
    }

    private static AnatomyStructure Cube(string name, float at, float size)
    {
        float a = at, b = at + size;
        float[] v = [a, a, a, b, a, a, b, b, a, a, b, a, a, a, b, b, a, b, b, b, b, a, b, b];
        int[] t = [0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7, 0, 1, 5, 0, 5, 4, 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 3, 0, 4, 3, 4, 7];
        return new AnatomyStructure(name, "", "liver", 40, "test", v, t);
    }
}
