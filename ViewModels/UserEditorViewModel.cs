using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Create or edit a user account.</summary>
public partial class UserEditorViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly User? _existing;

    public UserEditorViewModel(DialogManager dialog, User? existing)
    {
        _dialog = dialog;
        _existing = existing;
        _username = existing?.Username;
        _firstName = existing?.FirstName;
        _lastName = existing?.LastName;
        _userTitle = existing?.Title;
        _role = existing?.Role;
        _email = existing?.EMail;
        _phone = existing?.PhoneNumber;
        _office = existing?.OfficeNumber;
        _accessLevelName = AccessLevels.Name(existing?.AccessLevel ?? AccessLevels.Default);
        LoadSiteChoices(existing?.UserId);
        LoadReleasePin(existing?.UserId);
    }

    // ------------------------------------------------------------- client sites

    /// <summary>Every site, ticked when the account may view it (used for client accounts).</summary>
    public BulkObservableCollection<SiteChoice> SiteChoices { get; } = new();

    public bool IsClient => AccessLevels.FromName(AccessLevelName) == AccessLevels.Client;
    public bool HasSiteChoices => SiteChoices.Count > 0;

    public string SitesHint => SiteChoices.Count == 0
        ? "There are no sites yet. Add sites on the Equipment Manager page, then assign them here."
        : "The client sees only these sites, and their units, shielding designs and reports, in the Client Report Viewer. They can't change anything.";

    partial void OnAccessLevelNameChanged(string value) => OnPropertyChanged(nameof(IsClient));

    // False until the site choices have loaded: saving a client account before then would write an empty site list.
    private bool _siteChoicesLoaded;

    private void LoadSiteChoices(int? userId)
    {
        _ = Loading.Run("the sites", () => (Assigned: ClientAccess.GetSiteIds(userId), Sites: EquipmentManager.GetSites()), data =>
        {
            SiteChoices.ReplaceAll(data.Sites.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                .Where(s => s.SiteID is not null)
                .Select(s => new SiteChoice(s, data.Assigned.Contains(s.SiteID!.Value))));
            _siteChoicesLoaded = true;
        });
    }

    [RelayCommand]
    private void SelectAllSites()
    {
        foreach (var choice in SiteChoices) choice.IsSelected = true;
    }

    [RelayCommand]
    private void SelectNoSites()
    {
        foreach (var choice in SiteChoices) choice.IsSelected = false;
    }

    // ------------------------------------------------------------- release pin (test suites, Stage A step 6)

    /// <summary>The "none" choice of the release pin picker: the user follows the practice default release.</summary>
    public const string NoReleasePinText = "None (practice default)";

    /// <summary>The release pin picker's choices: "none" first, then each published release by name.</summary>
    public ObservableCollection<string> ReleasePinOptions { get; } = new();

    /// <summary>The picked release name, or <see cref="NoReleasePinText"/>.</summary>
    [ObservableProperty] private string _releasePinName = NoReleasePinText;

    /// <summary>True when the signed-in user is an administrator; only an administrator sees and saves the pin.</summary>
    public bool CanPinRelease => GlobalConfig.currentUser?.IsAdministrator == true;

    private int? _loadedPinReleaseId;

    private void LoadReleasePin(int? userId)
    {
        ReleasePinOptions.Clear();
        ReleasePinOptions.Add(NoReleasePinText);
        if (!CanPinRelease) return;
        var published = ReleaseManager.GetReleases().Where(r => r.State == SuiteStates.Published).ToList();
        foreach (var release in published) ReleasePinOptions.Add(release.Name);
        if (userId is { } id && ReleaseManager.GetPin(id) is { } pin)
        {
            _loadedPinReleaseId = pin.ReleaseId;
            var current = published.FirstOrDefault(r => r.Id == pin.ReleaseId);
            // A pin to a retired release stays listed so saving does not silently drop it.
            if (current is null && ReleaseManager.GetRelease(pin.ReleaseId) is { } retired)
            {
                ReleasePinOptions.Add(retired.Name);
                current = retired;
            }
            if (current is not null) ReleasePinName = current.Name;
        }
    }

    /// <summary>Writes the picked release pin through <see cref="ReleaseManager"/> (set, or clear for "none"); no-op unless changed.</summary>
    private void SaveReleasePin(int userId)
    {
        if (!CanPinRelease) return;
        if (ReleasePinName == NoReleasePinText)
        {
            if (_loadedPinReleaseId is not null) ReleaseManager.ClearPin(userId);
            return;
        }
        var chosen = ReleaseManager.GetReleases().FirstOrDefault(r => r.Name == ReleasePinName);
        if (chosen is null || chosen.Id == _loadedPinReleaseId) return;
        ReleaseManager.SetPin(userId, chosen.Id);
    }

    /// <summary>Test seam: loads the picker for the editor's user and saves it.</summary>
    internal void ApplyReleasePin(int userId) => SaveReleasePin(userId);

    public bool IsNew => _existing is null;
    public string DialogTitle => IsNew ? "New Account" : $"Edit {_existing!.Username}";

    public string Subtitle => IsNew
        ? "Create a sign-in for someone. They'll be asked to choose their own password the first time they sign in."
        : "Change the account's details or access level. Use Reset Password on the Admin page to change its password.";

    public IReadOnlyList<string> AccessLevelOptions => AccessLevels.Names;

    [ObservableProperty] private string? _username;
    [ObservableProperty] private string? _firstName;
    [ObservableProperty] private string? _lastName;
    [ObservableProperty] private string? _userTitle;
    [ObservableProperty] private string? _role;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _office;
    [ObservableProperty] private string _accessLevelName;
    [ObservableProperty] private string? _password;
    [ObservableProperty] private string? _confirmPassword;
    [ObservableProperty] private bool _requirePasswordChange = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    // Per-field messages (<Field>Error): the footer message repeated under the field it is about; cleared when the field changes.
    [ObservableProperty] private string? _passwordError;
    [ObservableProperty] private string? _confirmPasswordError;

    partial void OnPasswordChanged(string? value) => PasswordError = null;
    partial void OnConfirmPasswordChanged(string? value) => ConfirmPasswordError = null;

    public User? Result { get; private set; }

    [RelayCommand]
    private void Save()
    {
        PasswordError = ConfirmPasswordError = null;
        if (IsNew)
        {
            if (UserManager.PasswordProblem(Password) is { } problem)
            {
                ValidationMessage = PasswordError = problem;
                return;
            }

            if (Password != ConfirmPassword)
            {
                ValidationMessage = ConfirmPasswordError = "The passwords don't match.";
                return;
            }
        }

        if (IsClient && !_siteChoicesLoaded)
        {
            ValidationMessage = "The sites could not be loaded, so the account was not saved. Close this dialog and try again.";
            return;
        }

        var user = _existing?.Clone() ?? new User();
        user.Username = Username?.Trim();
        user.FirstName = Blank(FirstName);
        user.LastName = Blank(LastName);
        user.Title = Blank(UserTitle);
        user.Role = Blank(Role);
        user.EMail = Blank(Email);
        user.PhoneNumber = Blank(Phone);
        user.OfficeNumber = Blank(Office);
        user.AccessLevel = AccessLevels.FromName(AccessLevelName);

        ValidationMessage = Attempt(() =>
        {
            if (IsNew)
            {
                user.PasswordResetRequired = RequirePasswordChange;
                UserManager.AddUser(user, Password!);
            }
            else
            {
                UserManager.UpdateUser(user);
            }

            // Only client accounts are limited to sites; other accounts see everything, so clear any old list.
            ClientAccess.SetSites(user.UserId,
                IsClient ? SiteChoices.Where(c => c.IsSelected).Select(c => c.SiteId) : Array.Empty<int>());
            SaveReleasePin(user.UserId!.Value);
        }, "Could not save the account.");
        if (ValidationMessage is not null) return;

        Result = user;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
