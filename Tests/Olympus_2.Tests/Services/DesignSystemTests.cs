using System.Text.Json;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Services;

/// <summary>
///     The design system version (D-NEW-DS): Crystal with Balanced colour coding is the default look, and an appearance saved
///     under an older version moves to it once, keeping Mode and Colours; later choices stand.
/// </summary>
public class DesignSystemTests
{
    [Fact]
    public void New_display_settings_start_in_crystal()
    {
        Assert.Equal("Crystal", new DisplaySettings().Style);
        Assert.Equal("Crystal", UiStyleService.DefaultName);
        Assert.NotNull(UiStyleService.Find(UiStyleService.DefaultName));
    }

    [Fact]
    public void Display_settings_from_an_older_version_move_to_crystal_once_and_keep_mode_and_colours()
    {
        var old = JsonSerializer.Deserialize<DisplaySettings>("""{ "Theme": "Light", "Colours": "Nord", "Style": "Glass", "ReduceTransparency": true }""")!;

        Assert.True(DesignSystem.Migrate(old));
        Assert.Equal("Crystal", old.Style);
        Assert.Equal("Light", old.Theme);
        Assert.Equal("Nord", old.Colours);
        Assert.True(old.ReduceTransparency);
        Assert.Equal(DesignSystem.Version, old.DesignSystem);

        old.Style = "Modern";   // the person's later choice
        Assert.False(DesignSystem.Migrate(old));
        Assert.Equal("Modern", old.Style);

        var saved = JsonSerializer.Deserialize<DisplaySettings>(JsonSerializer.Serialize(old))!;
        Assert.False(DesignSystem.Migrate(saved));
        Assert.Equal("Modern", saved.Style);
    }

    [Fact]
    public void Colour_coding_from_an_older_version_moves_to_balanced_once()
    {
        var old = JsonSerializer.Deserialize<ColourCodingState>("""{ "Level": "Bold" }""")!;
        Assert.True(DesignSystem.Migrate(old));
        Assert.Equal(ColourCodingService.Balanced, old.Level);

        var chosen = ColourCodingState.Chosen(ColourCodingLevel.Off);
        Assert.False(DesignSystem.Migrate(chosen));
        Assert.Equal(ColourCodingService.Off, chosen.Level);
    }

    [Fact]
    public void A_roamed_appearance_from_an_older_version_moves_to_crystal_and_balanced_and_keeps_its_mode()
    {
        var old = RoamingAppearance.Read("""{ "Appearance": { "Mode": "Light", "Colours": "Aurora", "Style": "Modern", "ColourCoding": "Off" }, "TextSize": 1.1 }""")!;
        Assert.True(DesignSystem.Migrate(old));
        Assert.Equal("Crystal", old.Appearance.Style);
        Assert.Equal(ColourCodingService.Balanced, old.Appearance.ColourCoding);
        Assert.Equal("Light", old.Appearance.Mode);
        Assert.Equal("Aurora", old.Appearance.Colours);

        var current = RoamingAppearance.Read(RoamingAppearance.ToJson(new RoamingAppearance.Values
        {
            Appearance = new PortableAppearance { Style = "Modern", ColourCoding = "Off" }, DesignSystem = DesignSystem.Version
        }))!;
        Assert.False(DesignSystem.Migrate(current));
        Assert.Equal("Modern", current.Appearance.Style);
    }

    [AvaloniaFact]
    public void An_accounts_old_colour_coding_moves_to_balanced_at_sign_in_and_a_later_choice_stands()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var id = GlobalConfig.currentUser!.UserId!.Value;
        try
        {
            ColourCodingStore.Default.Save(id, new ColourCodingState { Level = ColourCodingService.Off });
            ColourCodingService.ApplyFor(id);
            Assert.Equal(ColourCodingLevel.Balanced, ColourCodingService.Level);
            Assert.Equal(DesignSystem.Version, ColourCodingStore.Default.Load(id).DesignSystem);

            ColourCodingStore.Default.Save(id, ColourCodingState.Chosen(ColourCodingLevel.Off));
            ColourCodingService.ApplyFor(id);
            Assert.Equal(ColourCodingLevel.Off, ColourCodingService.Level);
        }
        finally
        {
            ColourCodingService.Apply(ColourCodingLevel.Balanced);
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Follow_my_account_from_an_older_version_is_moved_once_and_stored_again()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        var settings = UiScaleService.Settings;
        var (theme, colours, style) = (settings.Theme, settings.Colours, settings.Style);
        try
        {
            Assert.True(AccountPreferences.SaveAppearance("""{ "Appearance": { "Mode": "Light", "Colours": "Olympus", "Style": "Modern", "ColourCoding": "Bold" } }"""));
            Assert.True(RoamingAppearance.ApplyForSignedIn());
            Assert.Equal("Crystal", settings.Style);
            Assert.Equal("Light", settings.Theme);
            Assert.Equal(ColourCodingLevel.Balanced, ColourCodingService.Level);
            var stored = RoamingAppearance.Read(AccountPreferences.Appearance())!;
            Assert.Equal(DesignSystem.Version, stored.DesignSystem);
            Assert.Equal("Crystal", stored.Appearance.Style);

            // Chosen after the move: it stands at the next sign-in.
            stored.Appearance.Style = "Modern";
            Assert.True(AccountPreferences.SaveAppearance(RoamingAppearance.ToJson(stored)));
            Assert.True(RoamingAppearance.ApplyForSignedIn());
            Assert.Equal("Modern", settings.Style);
        }
        finally
        {
            (settings.Theme, settings.Colours, settings.Style) = (theme, colours, style);
            ThemeService.Apply(theme, colours);
            UiStyleService.Apply(UiStyleService.ModernName);
            ColourCodingService.Apply(ColourCodingLevel.Balanced);
            GlobalConfig.currentUser = null;
        }
    }
}
