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
    }

    // ------------------------------------------------------------- client sites

    /// <summary>Every site, ticked when the account may view it (used for client accounts).</summary>
    public ObservableCollection<SiteChoice> SiteChoices { get; } = new();

    public bool IsClient => AccessLevels.FromName(AccessLevelName) == AccessLevels.Client;
    public bool HasSiteChoices => SiteChoices.Count > 0;

    public string SitesHint => SiteChoices.Count == 0
        ? "There are no sites yet. Add sites on the Equipment Manager page, then assign them here."
        : "The client sees only these sites, and their units, shielding designs and reports, in the Client Report Viewer. They can't change anything.";

    partial void OnAccessLevelNameChanged(string value) => OnPropertyChanged(nameof(IsClient));

    private void LoadSiteChoices(int? userId)
    {
        try
        {
            var assigned = new ClientAccess().GetSiteIds(userId);
            foreach (var site in new EquipmentManager().GetSites().OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
                if (site.SiteID is { } id)
                    SiteChoices.Add(new SiteChoice(site, assigned.Contains(id)));
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Olympus] Could not load sites for the account editor: {e.Message}");
        }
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

    public User? Result { get; private set; }

    [RelayCommand]
    private void Save()
    {
        if (IsNew)
        {
            if (UserManager.PasswordProblem(Password) is { } problem)
            {
                ValidationMessage = problem;
                return;
            }

            if (Password != ConfirmPassword)
            {
                ValidationMessage = "The passwords don't match.";
                return;
            }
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

        try
        {
            var manager = new UserManager();
            if (IsNew)
            {
                user.PasswordResetRequired = RequirePasswordChange;
                manager.AddUser(user, Password!);
            }
            else
            {
                manager.UpdateUser(user);
            }

            // Only client accounts are limited to sites; other accounts see everything, so clear any old list.
            new ClientAccess().SetSites(user.UserId,
                IsClient ? SiteChoices.Where(c => c.IsSelected).Select(c => c.SiteId) : Array.Empty<int>());
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            ValidationMessage = e.Message;
            return;
        }
        catch (Exception e)
        {
            ValidationMessage = $"Could not save the account: {e.Message}";
            return;
        }

        Result = user;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
