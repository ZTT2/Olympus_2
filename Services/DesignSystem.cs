namespace Olympus_2.Services;

/// <summary>
///     The design system version (D-NEW-DS): the look Olympus starts with is the Crystal style with Balanced colour coding,
///     in Light and Dark. An install or account last saved under an older version is moved to that look once (Mode and Colours
///     are kept); after that, the person's own choices stand. The version is kept beside each saved appearance: the display
///     settings (<see cref="DisplaySettings.DesignSystem" />), each account's colour coding
///     (<see cref="ColourCodingState.DesignSystem" />) and a Follow My Account appearance (<see cref="RoamingAppearance.Values" />).
/// </summary>
public static class DesignSystem
{
    /// <summary>The current version. 0 (or missing) is anything saved before it.</summary>
    public const int Version = 1;

    /// <summary>Moves display settings saved before <see cref="Version" /> to the Crystal style, once. True when it changed them.</summary>
    public static bool Migrate(DisplaySettings settings)
    {
        if (settings.DesignSystem >= Version) return false;
        settings.Style = UiStyleService.DefaultName;
        settings.DesignSystem = Version;
        return true;
    }

    /// <summary>Moves an account's colour coding saved before <see cref="Version" /> to Balanced, once. True when it changed it.</summary>
    public static bool Migrate(ColourCodingState state)
    {
        if (state.DesignSystem >= Version) return false;
        state.Level = ColourCodingService.Balanced;
        state.DesignSystem = Version;
        return true;
    }

    /// <summary>Moves a Follow My Account appearance stored before <see cref="Version" /> to Crystal and Balanced, once.</summary>
    public static bool Migrate(RoamingAppearance.Values values)
    {
        if (values.DesignSystem >= Version) return false;
        values.Appearance.Style = UiStyleService.DefaultName;
        values.Appearance.ColourCoding = ColourCodingService.Balanced;
        values.DesignSystem = Version;
        return true;
    }
}
