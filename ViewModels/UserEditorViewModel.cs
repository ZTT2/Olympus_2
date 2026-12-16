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

/// <summary>A choice of the account editor's Supervisor picker (D306): an account that may sign tests, or none.</summary>
public sealed record SupervisorChoice(int? UserId, string Label)
{
    public static readonly SupervisorChoice None = new(null, "None (the trainee tests nothing)");

    public override string ToString() => Label;
}

/// <summary>A choice of the account editor's "Same sites as" picker (ADM.02): another client account and the sites it may view.</summary>
public sealed record SiteSourceChoice(int UserId, string Name, IReadOnlySet<int> SiteIds)
{
    public string Label => $"{Name} ({SiteIds.Count.Plural("site")})";

    public override string ToString() => Label;
}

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
        _canEnterDailyQc = existing?.IsDailyQcTechnologist == true;
        _seniorReviewer = existing?.IsSeniorReviewer == true;
        _activeUntil = existing?.ActiveUntil;
        ModalityLimit = new ModalityLimitViewModel(existing?.ClientModalities);
        ModalityLimit.Changed += () => IsDirty = true;
        LoadSiteChoices(existing?.UserId);
        LoadSupervisorChoices(existing);
        LoadReleasePin(existing?.UserId);
        Signature = existing?.UserId is { } id ? new SignatureEditorViewModel(id) : null;
        _loadsDone = true;   // the values loaded above are not changes
    }

    /// <summary>Set when the editor is shown in Administration's side sheet (ADM-02) instead of as a dialog.</summary>
    public SideSheetState<UserEditorViewModel>? Sheet { get; init; }

    /// <summary>The modalities a client account sees at its sites (Q77).</summary>
    public ModalityLimitViewModel ModalityLimit { get; }

    /// <summary>The account being edited; null for a new account.</summary>
    public User? Existing => _existing;

    /// <summary>A field changed since the editor opened: closing the side sheet asks first.</summary>
    [ObservableProperty] private bool _isDirty;

    private static readonly HashSet<string> EditableFields = new(StringComparer.Ordinal)
    {
        nameof(Username), nameof(FirstName), nameof(LastName), nameof(UserTitle), nameof(Role), nameof(Email), nameof(Phone),
        nameof(Office), nameof(AccessLevelName), nameof(Password), nameof(ConfirmPassword), nameof(RequirePasswordChange),
        nameof(CanEnterDailyQc), nameof(SelectedSupervisor), nameof(ReleasePinName), nameof(ActiveUntil), nameof(SeniorReviewer)
    };

    // Loads set these fields too (the supervisor, the pin, the sites): only the user's own changes after the loads count.
    private bool _loadsDone;

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loadsDone && e.PropertyName is { } name && EditableFields.Contains(name)) IsDirty = true;
    }

    private void OnSiteChoiceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SiteChoice.IsSelected)) return;
        if (_loadsDone) IsDirty = true;
        OnPropertyChanged(nameof(SitesCountText));
    }

    // ------------------------------------------------------------- site search (ADM-02)

    /// <summary>Typed in the Sites search box: only the sites whose name or place contain it are listed.</summary>
    [ObservableProperty] private string? _siteSearch;

    partial void OnSiteSearchChanged(string? value) => FilterSites();

    /// <summary>The sites the search keeps (all of them while the box is empty).</summary>
    public BulkObservableCollection<SiteChoice> VisibleSiteChoices { get; } = new();

    /// <summary>"12 of 31 sites" chosen.</summary>
    public string SitesCountText => $"{SiteChoices.Count(c => c.IsSelected)} of {SiteChoices.Count.Plural("site")}";

    private void FilterSites()
    {
        var words = (SiteSearch ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        VisibleSiteChoices.ReplaceAll(SiteChoices.Where(c =>
            words.All(w => c.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase) || c.Detail.Contains(w, StringComparison.CurrentCultureIgnoreCase))));
    }

    /// <summary>The account's signature picture; null for a new account (it can be added once the account is saved).</summary>
    public SignatureEditorViewModel? Signature { get; }

    /// <summary>True when the Signature group is shown (an existing account).</summary>
    public bool HasSignatureEditor => Signature is not null;

    // ------------------------------------------------------------- client sites

    /// <summary>Every site, ticked when the account may view it (used for client accounts).</summary>
    public BulkObservableCollection<SiteChoice> SiteChoices { get; } = new();

    public bool IsClient => AccessLevels.FromName(AccessLevelName) == AccessLevels.Client;
    public bool HasSiteChoices => SiteChoices.Count > 0;

    public string SitesHint => SiteChoices.Count == 0
        ? "There are no sites yet. Add sites on the Equipment Manager page, then assign them here."
        : "The client sees only these sites, and their units, shielding designs and reports, in the Client Report Viewer. For these sites only, they can acknowledge reports, answer follow-ups and ask for visits and retests.";

    /// <summary>
    /// "Can enter Daily QC" (D305): a client account of a site technologist, which adds Daily QC records for these sites' units;
    /// each waits for a physicist's review. Only an administrator sets it (this editor is administrators' only).
    /// </summary>
    [ObservableProperty] private bool _canEnterDailyQc;

    partial void OnAccessLevelNameChanged(string value)
    {
        OnPropertyChanged(nameof(IsClient));
        OnPropertyChanged(nameof(IsTrainee));
        OnPropertyChanged(nameof(CanSignTests));
    }

    // ------------------------------------------------------------- a senior reviewer (D326)

    /// <summary>A physicist or administrator account: it may sign tests, so it may be a senior reviewer.</summary>
    public bool CanSignTests => AccessLevels.CanUsePhysicistApplications(AccessLevels.FromName(AccessLevelName));

    /// <summary>
    /// "Senior reviewer": under the reviewer rule Senior reviewers only these accounts review tests. Only an administrator sets it.
    /// </summary>
    [ObservableProperty] private bool _seniorReviewer;

    // ------------------------------------------------------------- a trainee's supervisor (D306)

    public bool IsTrainee => AccessLevels.FromName(AccessLevelName) == AccessLevels.Trainee;

    /// <summary>"None", then every other account that may sign tests (physicists and administrators), by name.</summary>
    public BulkObservableCollection<SupervisorChoice> SupervisorChoices { get; } = new() { SupervisorChoice.None };

    /// <summary>
    /// The trainee's supervisor: it reviews and signs the trainee's tests. With a supervisor a trainee tests units on the
    /// Equipment Manager (Draft and Complete, never sign); with none it tests nothing.
    /// </summary>
    [ObservableProperty] private SupervisorChoice? _selectedSupervisor = SupervisorChoice.None;

    private void LoadSupervisorChoices(User? existing)
    {
        _ = Loading.Run("the physicists' accounts",
            () => UserManager.GetUsers().Where(u => u.CanUsePhysicistApplications && u.UserId is not null && u.UserId != existing?.UserId)
                .OrderBy(u => u.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .Select(u => new SupervisorChoice(u.UserId, u.DisplayName)).ToList(),
            choices =>
            {
                SupervisorChoices.ReplaceAll(choices.Prepend(SupervisorChoice.None));
                SelectedSupervisor = SupervisorChoices.FirstOrDefault(c => c.UserId is not null && c.UserId == existing?.SupervisorId)
                                     ?? SupervisorChoice.None;
            });
    }

    // False until the site choices have loaded: saving a client account before then would write an empty site list.
    private bool _siteChoicesLoaded;

    // ------------------------------------------------------------- ADM.02: same sites as another client

    /// <summary>The other client accounts with sites, by name: picking one ticks the same sites here.</summary>
    public BulkObservableCollection<SiteSourceChoice> SiteSourceChoices { get; } = new();

    public bool HasSiteSourceChoices => SiteSourceChoices.Count > 0;

    /// <summary>The client whose sites were copied last (reset to none after the copy, so the same one can be picked again).</summary>
    [ObservableProperty] private SiteSourceChoice? _selectedSiteSource;

    partial void OnSelectedSiteSourceChanged(SiteSourceChoice? value)
    {
        if (value is null) return;
        CopySitesFrom(value);
        SelectedSiteSource = null;
    }

    /// <summary>Ticks exactly the sites <paramref name="source"/> may view (the others are cleared).</summary>
    internal void CopySitesFrom(SiteSourceChoice source)
    {
        foreach (var choice in SiteChoices) choice.IsSelected = source.SiteIds.Contains(choice.SiteId);
    }

    private void LoadSiteChoices(int? userId)
    {
        _ = Loading.Run("the sites", () => (Assigned: ClientAccess.GetSiteIds(userId), Sites: EquipmentManager.GetAllSites(),
            Sources: UserManager.GetUsers()
                .Where(u => u.AccessLevel == AccessLevels.Client && u.UserId is { } id && id != userId)
                .Select(u => new SiteSourceChoice(u.UserId!.Value, u.DisplayName, ClientAccess.GetSiteIds(u.UserId).ToHashSet()))
                .Where(s => s.SiteIds.Count > 0)
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList()), data =>
        {
            SiteSourceChoices.ReplaceAll(data.Sources);
            OnPropertyChanged(nameof(HasSiteSourceChoices));
            SiteChoices.ReplaceAll(data.Sites.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
                // An archived site stays in the list of an account that has it: Save writes the whole list.
                .Where(s => s.SiteID is { } id && (!s.IsArchived || data.Assigned.Contains(id)))
                .Select(s => new SiteChoice(s, data.Assigned.Contains(s.SiteID!.Value))));
            foreach (var choice in SiteChoices) choice.PropertyChanged += OnSiteChoiceChanged;
            FilterSites();
            OnPropertyChanged(nameof(SitesCountText));
            OnPropertyChanged(nameof(HasSiteChoices));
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
        // A failed read shows the load error banner; the pin then stays as it was (nothing was loaded, so saving never clears it).
        _ = Loading.Run("the release pin", () =>
        {
            var published = ReleaseManager.GetReleases().Where(r => r.State == SuiteStates.Published).ToList();
            var pin = userId is { } id ? ReleaseManager.GetPin(id) : null;
            // A pin to a retired release stays listed so saving does not silently drop it.
            var retired = pin is not null && published.All(r => r.Id != pin.ReleaseId) ? ReleaseManager.GetRelease(pin.ReleaseId) : null;
            return (Published: published, Pin: pin, Retired: retired);
        }, data =>
        {
            foreach (var release in data.Published) ReleasePinOptions.Add(release.Name);
            if (data.Pin is not { } pin) return;
            _loadedPinReleaseId = pin.ReleaseId;
            var current = data.Published.FirstOrDefault(r => r.Id == pin.ReleaseId);
            if (current is null && data.Retired is { } retired)
            {
                ReleasePinOptions.Add(retired.Name);
                current = retired;
            }
            if (current is not null) ReleasePinName = current.Name;
        });
    }

    /// <summary>
    /// The picked release pin as <see cref="UserManager.SaveAccount"/> takes it: the release (null for "none") and whether it
    /// differs from the loaded pin. Never changed for a non-administrator, or when the picked release no longer exists.
    /// </summary>
    private (int? ReleaseId, bool Changed) PickedReleasePin()
    {
        if (!CanPinRelease) return (null, false);
        if (ReleasePinName == NoReleasePinText) return (null, _loadedPinReleaseId is not null);
        var chosen = ReleaseManager.GetReleases().FirstOrDefault(r => r.Name == ReleasePinName);
        return chosen is null || chosen.Id == _loadedPinReleaseId ? (null, false) : (chosen.Id, true);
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

    /// <summary>
    /// ADM.10: the last day the account may sign in (a trainee, locum or contractor), or none. The Needs attention chip warns a
    /// week before.
    /// </summary>
    [ObservableProperty] private DateTime? _activeUntil;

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

        if (!AccessLevels.Names.Contains(AccessLevelName, StringComparer.OrdinalIgnoreCase))
        {
            ValidationMessage = "Choose an access level.";
            return;
        }

        if (IsClient && !_siteChoicesLoaded)
        {
            ValidationMessage = "The sites could not be loaded, so the account was not saved. Close this dialog and try again.";
            return;
        }

        if (IsClient && ModalityLimit.Problem is { } noModality)
        {
            ValidationMessage = noModality;
            return;
        }

        var user = _existing?.Clone() ?? new User();
        user.Username = Username?.Trim();
        user.FirstName = FirstName.NullIfBlank();
        user.LastName = LastName.NullIfBlank();
        user.Title = UserTitle.NullIfBlank();
        user.Role = Role.NullIfBlank();
        user.EMail = Email.NullIfBlank();
        user.PhoneNumber = Phone.NullIfBlank();
        user.OfficeNumber = Office.NullIfBlank();
        user.AccessLevel = AccessLevels.FromName(AccessLevelName);
        user.CanEnterDailyQc = IsClient && CanEnterDailyQc;
        if (IsClient) user.ClientModalities = ModalityLimit.ToStored();
        user.SeniorReviewer = CanSignTests && SeniorReviewer;
        user.SupervisorId = IsTrainee ? SelectedSupervisor?.UserId : null;
        user.ActiveUntil = ActiveUntil?.Date;

        if (IsNew) user.PasswordResetRequired = RequirePasswordChange;
        // Only client accounts are limited to sites; other accounts see everything, so clear any old list.
        var siteIds = IsClient ? SiteChoices.Where(c => c.IsSelected).Select(c => c.SiteId).ToList() : new List<int>();
        // The account, its sites and its pin are saved together: a failure saves none of them, so Save can be pressed again.
        ValidationMessage = Attempt(() =>
        {
            var (pinReleaseId, pinChanged) = PickedReleasePin();
            UserManager.SaveAccount(user, IsNew ? Password : null, siteIds, pinReleaseId, pinChanged);
        }, "Could not save the account.");
        if (ValidationMessage is not null) return;

        Result = user;
        IsDirty = false;
        if (Sheet is { } sheet) sheet.Close(saved: true);
        else _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (Sheet is { } sheet) sheet.Close(saved: false);
        else _dialog.Close(this);
    }

}
