using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One language a client account's pages can show (B3.10), named in its own language.</summary>
public sealed record ClientLanguageChoice(string Code, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Settings › Profile, Language (B3.10): a client account picks the language of its client pages (Daily QC here, and the web client). Saved at
/// once to <c>Users.Language</c>, which syncs, so the web client follows. Staff accounts don't see it: physicist screens stay English.
/// </summary>
public partial class SettingsViewModel
{
    private bool _loadingLanguage;

    public IReadOnlyList<ClientLanguageChoice> Languages { get; } = ClientLanguages.All.Select(l => new ClientLanguageChoice(l.Code, l.Name)).ToList();

    /// <summary>Only a client account has client pages to translate.</summary>
    public bool HasLanguageChoice => ClientAccess.IsClient(GlobalConfig.currentUser);

    [ObservableProperty]
    private ClientLanguageChoice? _selectedLanguage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLanguageMessage))]
    private string? _languageMessage;

    public bool HasLanguageMessage => !string.IsNullOrWhiteSpace(LanguageMessage);

    private void LoadLanguage()
    {
        _loadingLanguage = true;
        var code = UserManager.LanguageOf(GlobalConfig.currentUser?.UserId);
        SelectedLanguage = Languages.FirstOrDefault(l => l.Code == code) ?? Languages[0];
        LanguageMessage = null;
        _loadingLanguage = false;
        OnPropertyChanged(nameof(HasLanguageChoice));
    }

    partial void OnSelectedLanguageChanged(ClientLanguageChoice? value)
    {
        if (_loadingLanguage || value is null || GlobalConfig.currentUser?.UserId is not { } me) return;
        try
        {
            UserManager.SetLanguage(me, value.Code);
            LanguageMessage = "Saved. Daily QC and the web client show it after you sign in again.";
        }
        catch (UnauthorizedAccessException e)
        {
            NotSaved(e);
        }
        catch (ArgumentException e)
        {
            NotSaved(e);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            NotSaved(e);
        }

        void NotSaved(Exception e) => LanguageMessage = $"The language was not saved. {e.Message}";
    }
}
