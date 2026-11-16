using Olympus.Simulation.Physics.Ct;

namespace Olympus.Simulation.Tests;

/// <summary>Step 5.9g: the names an iterative image carries (profile, Convolution Kernel value, series description), all ASCII.</summary>
public class SiemensStyleIrNamesTests
{
    [Theory]
    [InlineData("Br40f-style", "Br40f-style")]
    [InlineData("Br40f", "Br40f-style")]
    [InlineData("Hr56", "Hr56-style")]
    [InlineData("B30f", "I30f-style")]
    [InlineData("H40s", "J40s-style")]
    [InlineData("I30f", "I30f-style")]
    public void The_convolution_kernel_keeps_a_current_name_and_turns_an_older_one_into_its_iterative_twin(string kernel, string expected)
    {
        string value = SiemensStyleIrNames.ConvolutionKernel(kernel);
        Assert.Equal(expected, value);
        Assert.True(value.Length <= 16 && value.All(c => c is >= ' ' and <= '~'), value); // Convolution Kernel is SH, ASCII
    }

    [Fact]
    public void A_name_that_is_not_a_kernel_is_refused()
    {
        Assert.Throws<ArgumentException>(() => SiemensStyleIrNames.ConvolutionKernel("Xx99"));
    }

    [Fact]
    public void The_series_suffix_and_profile_names_are_ascii()
    {
        Assert.Equal("Br40 S3 SAFIRE-style", SiemensStyleIrNames.SeriesSuffix("Br40", 3, IrProfile.SafireStyle));
        Assert.Equal("Hr56 S5 ADMIRE-style", SiemensStyleIrNames.SeriesSuffix("Hr56", 5, IrProfile.AdmireStyle));
        Assert.Throws<ArgumentOutOfRangeException>(() => SiemensStyleIrNames.SeriesSuffix("Br40", 6, IrProfile.SafireStyle));
        Assert.All(new[] { SiemensStyleIrNames.MethodFamily, SiemensStyleIrNames.ProfileName(IrProfile.AdmireStyle) }, s => Assert.True(s.All(c => c is >= ' ' and <= '~')));
    }
}
