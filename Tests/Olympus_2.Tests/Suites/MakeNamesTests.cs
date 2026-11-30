using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Tests.Suites;

/// <summary>A make's brand: catalogue spellings ("GE HealthCare") and short ones ("GE") are one manufacturer, so suite layers match both.</summary>
public class MakeNamesTests
{
    [Theory]
    [InlineData("GE HealthCare", "GE")]
    [InlineData("GE Healthcare", "GE")]
    [InlineData("GE Medical Systems", "GE")]
    [InlineData("Siemens Healthineers", "Siemens")]
    [InlineData("Canon Medical Systems", "Canon")]
    [InlineData("Toshiba", "Canon")]
    [InlineData("Philips", "Philips")]
    [InlineData("Fujifilm", "Fujifilm")]
    [InlineData("Samsung Medison", "Samsung")]
    [InlineData("Double Black Imaging", "Double Black Imaging")]
    [InlineData("Ziehm Imaging", "Ziehm Imaging")]
    [InlineData("  Hologic, Inc. ", "Hologic")]
    [InlineData("", "")]
    public void A_make_has_its_brand(string make, string brand) => Assert.Equal(brand, MakeNames.Brand(make));

    [Fact]
    public void A_make_layer_applies_to_every_spelling_of_its_brand()
    {
        var definition = new SuiteDefinition
        {
            Tests = { new SuiteTest { Id = "a", Name = "A", Formula = "1" } },
            Overrides = { new OverrideLayer { Make = "GE", Ops = { new OverrideOp { Op = "remove", Id = "a" } } } },
        };
        Assert.Empty(SuiteResolver.Resolve(definition, "GE HealthCare", "Revolution").TestList);
        Assert.Single(SuiteResolver.Resolve(definition, "Siemens Healthineers", "go.Top").TestList);
    }
}
