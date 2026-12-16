using System;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace Olympus_2;

/// <summary>
/// The app's fonts, set up in one place so the running program and the headless test app measure text alike.
/// </summary>
internal static class AppFonts
{
    /// <summary>The default UI family: the bundled IBM Plex Sans (Regular, Medium, SemiBold).</summary>
    public const string DefaultFamilyName = "fonts:IBMPlexSans#IBM Plex Sans";

    /// <summary>The monospace stack for code, formulas and readouts: Cascadia Mono where installed, then the system fall-backs.</summary>
    public const string MonoFamilyNames = "Cascadia Mono, Consolas, Menlo, monospace";

    /// <summary>The bundled Inter, used for any character IBM Plex Sans does not cover.</summary>
    public const string FallbackFamilyName = "fonts:Inter#Inter";

    /// <summary>
    /// Registers the bundled IBM Plex Sans and Inter and makes IBM Plex Sans the default family, with Inter
    /// as the fallback (and the system font after that), so text metrics are identical on Windows, macOS and Ubuntu.
    /// </summary>
    public static AppBuilder WithOlympusFonts(this AppBuilder builder) => builder
        .WithInterFont()
        .ConfigureFonts(fontManager => fontManager.AddFontCollection(new EmbeddedFontCollection(
            new Uri("fonts:IBMPlexSans", UriKind.Absolute),
            new Uri("avares://Olympus.Look/Assets/Fonts", UriKind.Absolute))))
        .With(new FontManagerOptions
        {
            DefaultFamilyName = DefaultFamilyName,
            FontFallbacks = [new FontFallback { FontFamily = new FontFamily(FallbackFamilyName) }]
        });
}
