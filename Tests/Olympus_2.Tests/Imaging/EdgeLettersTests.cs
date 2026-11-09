using Olympus_2.Models.Imaging;
using Xunit;

namespace Olympus_2.Tests.Imaging;

public class EdgeLettersTests
{
    [Fact] public void Axial() => Assert.Equal(new EdgeLetters("R", "L", "A", "P"), ImageGeometry.EdgeLettersOf(new double[] { 1, 0, 0, 0, 1, 0 }, null));
    [Fact] public void Sagittal() => Assert.Equal(new EdgeLetters("A", "P", "H", "F"), ImageGeometry.EdgeLettersOf(new double[] { 0, 1, 0, 0, 0, -1 }, null));
    [Fact] public void Coronal() => Assert.Equal(new EdgeLetters("R", "L", "H", "F"), ImageGeometry.EdgeLettersOf(new double[] { 1, 0, 0, 0, 0, -1 }, null));
    [Fact] public void Oblique_has_two_letters() => Assert.Equal(new EdgeLetters("RA", "LP", "AL", "PR"), ImageGeometry.EdgeLettersOf(new double[] { 0.8, 0.6, 0, -0.6, 0.8, 0 }, null));
    [Fact] public void Patient_orientation_is_used_without_image_orientation() => Assert.Equal(new EdgeLetters("R", "L", "H", "F"), ImageGeometry.EdgeLettersOf(null, "L\\F"));
    [Fact] public void Image_orientation_wins() => Assert.Equal("L", ImageGeometry.EdgeLettersOf(new double[] { 1, 0, 0, 0, 1, 0 }, "A\\F")!.Right);
    [Theory] [InlineData(null)] [InlineData("")] [InlineData("X\\Y")] [InlineData("L")]
    public void Unknown_orientation_gives_none(string? text) => Assert.Null(ImageGeometry.EdgeLettersOf(null, text));
}
