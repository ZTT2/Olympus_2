using Olympus.Look;
using Olympus.Sync.Contracts;
using Olympus_2.Models;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The language of a client account's pages (B3.10): set by the account in Settings, or by an administrator; staff see no choice.</summary>
public class ClientLanguageSettingTests
{
    [Fact]
    public void A_client_sets_its_own_language_an_administrator_anyones_and_nobody_else_does()
    {
        using var seed = new ClientSiteSeed();
        var jo = seed.AddAccount("jo", AccessLevels.Client);
        var kim = seed.AddAccount("kim", AccessLevels.Client);
        Assert.Equal(ClientLanguages.English, UserManager.LanguageOf(jo.UserId));

        seed.As(jo);
        UserManager.SetLanguage(jo.UserId!.Value, ClientLanguages.Spanish);
        Assert.Equal(ClientLanguages.Spanish, UserManager.LanguageOf(jo.UserId));
        Assert.Throws<UnauthorizedAccessException>(() => UserManager.SetLanguage(kim.UserId!.Value, ClientLanguages.Spanish));
        Assert.Throws<ArgumentException>(() => UserManager.SetLanguage(jo.UserId!.Value, "fr"));
        Assert.Equal(ClientLanguages.English, UserManager.LanguageOf(kim.UserId));

        seed.As(seed.Admin);
        UserManager.SetLanguage(kim.UserId!.Value, ClientLanguages.Spanish);
        UserManager.SetLanguage(jo.UserId!.Value, ClientLanguages.English);
        Assert.Equal((ClientLanguages.English, ClientLanguages.Spanish), (UserManager.LanguageOf(jo.UserId), UserManager.LanguageOf(kim.UserId)));
    }

    [Fact]
    public void Settings_offers_the_choice_to_a_client_account_only_and_saves_it_at_once()
    {
        using var seed = new ClientSiteSeed();
        var jo = seed.AddAccount("jo", AccessLevels.Client);
        var staff = new SettingsViewModel();
        Assert.False(staff.HasLanguageChoice);

        seed.As(jo);
        var settings = new SettingsViewModel();
        Assert.True(settings.HasLanguageChoice);
        Assert.Equal(["English", "Español"], settings.Languages.Select(l => l.Name));
        settings.SelectedLanguage = settings.Languages.Single(l => l.Code == ClientLanguages.Spanish);
        Assert.Equal(ClientLanguages.Spanish, UserManager.LanguageOf(jo.UserId));
        Assert.Contains("Saved", settings.LanguageMessage);
        Assert.Equal(ClientText.English, ClientText.Language);   // this page stays as it is until the next sign-in
    }

    [Fact]
    public void The_daily_qc_page_text_has_every_key_in_spanish()
    {
        Assert.Equal("Control de calidad diario", ClientText.In(ClientLanguages.Spanish, "Qc.Title"));
        Assert.Equal("Daily QC", ClientText.In(ClientLanguages.English, "Qc.Title"));
        Assert.Equal(ClientText.Table(ClientText.English).Keys.Order(), ClientText.Table(ClientLanguages.Spanish).Keys.Order());
    }
}
