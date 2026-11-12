using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The Make and Model dropdown choices of the suite screens (from the Resources page's reference models).</summary>
public class MakeModelChoicesTests
{
    private static MakeModelChoices Sample() => new(new[]
    {
        ("Siemens", "SOMATOM go.Up"), ("GE", "Revolution EVO"), ("Siemens", "SOMATOM Definition AS"),
        (" GE ", "Revolution EVO"), ("", "Orphan"), ("Canon", "")
    });

    [Fact]
    public void Makes_are_sorted_trimmed_and_unique()
        => Assert.Equal(new[] { "Canon", "GE", "Siemens" }, Sample().Makes);

    [Fact]
    public void Models_are_filtered_by_the_make()
    {
        var choices = Sample();
        Assert.Equal(new[] { "SOMATOM Definition AS", "SOMATOM go.Up" }, choices.ModelsOf("siemens"));
        Assert.Equal(new[] { "Revolution EVO" }, choices.ModelsOf("GE"));
        Assert.Empty(choices.ModelsOf("Canon"));
        Assert.Empty(choices.ModelsOf(null));
    }

    [Fact]
    public void All_models_comes_first_when_asked()
        => Assert.Equal(new[] { MakeModelChoices.AllModels, "Revolution EVO" }, Sample().ModelsOfWithAll("GE"));

    [Fact]
    public void HasMake_ignores_case_and_spaces()
    {
        Assert.True(Sample().HasMake(" ge "));
        Assert.False(Sample().HasMake("Philips"));
    }
}
