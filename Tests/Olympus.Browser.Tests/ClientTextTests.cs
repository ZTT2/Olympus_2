using Olympus.Look;
using Olympus.Sync.Contracts;

namespace Olympus.Browser.Tests;

/// <summary>The text of the client pages (B3.10): every language has every English key, and a gap or an unknown key still shows something.</summary>
public sealed class ClientTextTests
{
    [Fact]
    public void Every_language_has_exactly_the_english_keys_and_no_empty_text()
    {
        var english = ClientText.Table(ClientText.English);
        Assert.True(english.Count > 100);
        foreach (var (code, _) in ClientLanguages.All)
        {
            var table = ClientText.Table(code);
            Assert.Empty(english.Keys.Except(table.Keys));
            Assert.Empty(table.Keys.Except(english.Keys));
            Assert.DoesNotContain(table, t => string.IsNullOrWhiteSpace(t.Value));
        }
        Assert.Equal(ClientLanguages.All.Select(l => l.Code), ClientText.Available);
    }

    [Fact]
    public void A_language_text_keeps_the_placeholders_of_the_english_one()
    {
        var english = ClientText.Table(ClientText.English);
        foreach (var (key, text) in ClientText.Table(ClientLanguages.Spanish))
            for (var i = 0; i < 4; i++)
                Assert.True(english[key].Contains($"{{{i}}}", StringComparison.Ordinal) == text.Contains($"{{{i}}}", StringComparison.Ordinal), key);
    }

    [Fact]
    public void Spanish_text_and_an_unknown_key()
    {
        Assert.Equal("Equipos", ClientText.In("es", "Nav.Units"));
        Assert.Equal("Units", ClientText.In("en", "Nav.Units"));
        Assert.Equal("Units", ClientText.In("xx", "Nav.Units"));   // a language without a file: English
        Assert.Equal("No.Such.Key", ClientText.In("es", "No.Such.Key"));
        Assert.Equal(ClientText.English, ClientText.Language);
        Assert.False(ClientText.Use("xx"));   // unknown: English, which is already shown
    }

    [Fact]
    public void Dates_use_the_month_and_day_names_of_the_language()
    {
        Assert.Equal("8 Nov 2026", ClientText.Date(new DateOnly(2026, 11, 8)));
        try
        {
            Assert.True(ClientText.Use("es"));
            Assert.Equal("8 nov 2026", ClientText.Date(new DateOnly(2026, 11, 8)));
            Assert.Equal("dom 8 nov 2026", ClientText.LongDate(new DateOnly(2026, 11, 8)));
            Assert.Equal("1 equipo", ClientText.Count(1, "Count.Unit", "Count.Units"));
            Assert.Equal("3 equipos", ClientText.Count(3, "Count.Unit", "Count.Units"));
        }
        finally
        {
            ClientText.Use(null);
        }
    }
}
