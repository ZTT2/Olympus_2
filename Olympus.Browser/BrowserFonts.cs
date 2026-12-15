using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace Olympus.Browser;

/// <summary>The desktop app's UI font (IBM Plex Sans), bundled in the page: a browser gives Avalonia no system fonts.</summary>
public static class BrowserFonts
{
    public const string FamilyName = "fonts:IBMPlexSans#IBM Plex Sans";

    public static AppBuilder WithOlympusFonts(this AppBuilder builder) => builder
        .ConfigureFonts(fonts => fonts.AddFontCollection(new EmbeddedFontCollection(
            new Uri("fonts:IBMPlexSans", UriKind.Absolute),
            new Uri($"avares://{typeof(BrowserFonts).Assembly.GetName().Name}/Assets/Fonts", UriKind.Absolute))))
        .With(new FontManagerOptions { DefaultFamilyName = FamilyName });
}
