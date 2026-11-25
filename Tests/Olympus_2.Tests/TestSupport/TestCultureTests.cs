using System.Globalization;

namespace Olympus_2.Tests.TestSupport;

/// <summary>The shared culture helper sets de-DE inside its scope and always restores the old culture.</summary>
public sealed class TestCultureTests
{
    [Fact]
    public void Use_sets_the_culture_and_the_UI_culture_inside_the_scope()
    {
        using (TestCulture.Use("de-DE"))
        {
            Assert.Equal("de-DE", CultureInfo.CurrentCulture.Name);
            Assert.Equal("de-DE", CultureInfo.CurrentUICulture.Name);
            Assert.Equal("1,5", 1.5.ToString(CultureInfo.CurrentCulture));
        }
    }

    [Fact]
    public void Both_cultures_are_restored_afterwards_also_when_the_body_throws()
    {
        var culture = CultureInfo.CurrentCulture;
        var uiCulture = CultureInfo.CurrentUICulture;

        Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            using (TestCulture.Use("de-DE"))
                throw new InvalidOperationException("body failed");
        }));

        Assert.Same(culture, CultureInfo.CurrentCulture);
        Assert.Same(uiCulture, CultureInfo.CurrentUICulture);
    }
}
