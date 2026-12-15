using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Sync;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A site to tick in Invite a Client's Sites step.</summary>
public sealed partial class InviteSiteChoice(int siteId, string name) : ObservableObject
{
    public int SiteId { get; } = siteId;
    public string Name { get; } = name;
    [ObservableProperty] private bool _isChosen;
}

/// <summary>
/// Invite a Client… (Administration › Accounts, ADM.11): a wizard for one new client account. Person (name, email, phone and the
/// username, suggested from them), Sites (the sites it sees), Access (Daily QC entry and the physicist to call), then Create: the
/// account is made with its own random temporary password (as Import Accounts does) that it must change at first sign-in, and
/// the Welcome step offers the welcome sheet (PDF) and its text with the sign-in steps. The password shows only in this dialog.
/// </summary>
public sealed partial class InviteClientViewModel : ViewModelBase
{
    public enum Step { Person, Sites, Access, Welcome }

    private readonly DialogManager _dialog;
    private readonly HashSet<string> _usernames;
    private readonly Func<AccountImportRow, ImportedAccount> _create;
    private bool _usernameTyped;
    private bool _settingUsername;

    /// <param name="usernames">The usernames already taken.</param>
    /// <param name="sites">The sites to choose from.</param>
    /// <param name="contacts">The staff accounts that can be the physicist to call; the first is chosen.</param>
    /// <param name="create">Creates the account (<see cref="UserManager.ImportAccounts"/> with one row; tests pass their own).</param>
    public InviteClientViewModel(DialogManager dialog, IEnumerable<string> usernames, IEnumerable<Sites> sites, IReadOnlyList<User> contacts,
        Func<AccountImportRow, ImportedAccount> create)
    {
        _dialog = dialog;
        _usernames = new HashSet<string>(usernames.Select(u => u.Trim()), StringComparer.OrdinalIgnoreCase);
        _create = create;
        Sites = sites.Where(s => s.SiteID is not null).Select(s => new InviteSiteChoice(s.SiteID!.Value, s.Name ?? "Site")).ToList();
        Contacts = contacts;
        _contact = contacts.FirstOrDefault();
    }

    /// <summary>The dialog over this installation's accounts and sites; the signed-in account is the first contact.</summary>
    public static InviteClientViewModel Create(DialogManager dialog)
    {
        var users = UserManager.GetUsers();
        var me = GlobalConfig.currentUser?.UserId;
        var staff = users.Where(u => u.AccessLevel is AccessLevels.Administrator or AccessLevels.Physicist && u.SuspendedDate is null)
            .OrderBy(u => u.UserId == me ? 0 : 1).ThenBy(u => u.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new InviteClientViewModel(dialog, users.Select(u => u.Username ?? string.Empty), EquipmentManager.GetSites(), staff,
            row => UserManager.ImportAccounts([row], "invited").Single());
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPerson), nameof(IsSites), nameof(IsAccess), nameof(IsWelcome), nameof(Lead), nameof(PrimaryText),
        nameof(StepNumber), nameof(CanGoBack))]
    private Step _current = Step.Person;

    public bool IsPerson => Current == Step.Person;
    public bool IsSites => Current == Step.Sites;
    public bool IsAccess => Current == Step.Access;
    public bool IsWelcome => Current == Step.Welcome;

    /// <summary>"Step 2 of 4".</summary>
    public string StepNumber => $"Step {(int)Current + 1} of 4";

    public bool CanGoBack => Current is Step.Sites or Step.Access;

    public string Lead => Current switch
    {
        Step.Person => "Who the account is for. The username is suggested from the email or the name; change it if you like.",
        Step.Sites => "The sites this person sees: their units, reports, follow-ups and visits.",
        Step.Access => "What the account can do, and the physicist named on the welcome sheet. Create makes the account.",
        _ => "The account is ready. Give the person the welcome sheet: the temporary password shows only now, and they must choose their own at first sign-in."
    };

    public string PrimaryText => Current switch
    {
        Step.Access => "Create Account",
        Step.Welcome => "Done",
        _ => "Next"
    };

    // ---- Person
    [ObservableProperty] private string? _firstName;
    [ObservableProperty] private string? _lastName;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _username;

    partial void OnFirstNameChanged(string? value) => SuggestUsername();
    partial void OnLastNameChanged(string? value) => SuggestUsername();
    partial void OnEmailChanged(string? value) => SuggestUsername();

    partial void OnUsernameChanged(string? value)
    {
        if (!_settingUsername) _usernameTyped = !string.IsNullOrWhiteSpace(value);
    }

    private void SuggestUsername()
    {
        if (_usernameTyped) return;
        _settingUsername = true;
        Username = AccountImport.UsernameFor(FirstName, LastName, Email);
        _settingUsername = false;
    }

    // ---- Sites
    public IReadOnlyList<InviteSiteChoice> Sites { get; }

    public bool HasSites => Sites.Count > 0;

    // ---- Access
    /// <summary>The account may enter Daily QC for its sites (a site technologist, D305).</summary>
    [ObservableProperty] private bool _canEnterDailyQc;

    /// <summary>The modalities the contact sees at these sites (Q77).</summary>
    public ModalityLimitViewModel ModalityLimit { get; } = new(null);

    public IReadOnlyList<User> Contacts { get; }

    /// <summary>The physicist named on the welcome sheet; null names nobody.</summary>
    [ObservableProperty] private User? _contact;

    // ---- Welcome
    /// <summary>The account made and its temporary password; null until Create.</summary>
    public ImportedAccount? Created { get; private set; }

    /// <summary>The welcome sheet's data; null until Create.</summary>
    public ClientWelcomeData? Welcome { get; private set; }

    public string WelcomeText => Welcome is { } w ? ClientWelcomeSheet.Text(w) : string.Empty;

    [ObservableProperty] private string? _validationMessage;

    /// <summary>A short note after Copy or Save.</summary>
    [ObservableProperty] private string? _status;

    /// <summary>Why the shown step can't go on, or null.</summary>
    internal string? Problem() => Current switch
    {
        Step.Person when string.IsNullOrWhiteSpace(FirstName) && string.IsNullOrWhiteSpace(LastName) => "Enter the person's name.",
        Step.Person when string.IsNullOrWhiteSpace(Username) => "Enter a username.",
        Step.Person when Username!.Trim().Contains(' ') => "Usernames can't contain spaces.",
        Step.Person when _usernames.Contains(Username!.Trim()) => $"The username \"{Username!.Trim()}\" is taken. Choose another.",
        Step.Sites when !Sites.Any(s => s.IsChosen) => "Tick at least one site.",
        Step.Access => ModalityLimit.Problem,
        _ => null
    };

    [RelayCommand]
    private void Next()
    {
        ValidationMessage = Problem();
        if (ValidationMessage is not null) return;
        switch (Current)
        {
            case Step.Person: Current = Step.Sites; break;
            case Step.Sites: Current = Step.Access; break;
            case Step.Access: CreateAccount(); break;
            default: _dialog.Close(this, new CloseDialogOptions { Success = true }); break;
        }
    }

    [RelayCommand]
    private void Back()
    {
        if (!CanGoBack) return;
        ValidationMessage = null;
        Current = Current - 1;
    }

    private void CreateAccount()
    {
        var user = new User
        {
            Username = Username!.Trim(), FirstName = FirstName.NullIfBlank(), LastName = LastName.NullIfBlank(), EMail = Email.NullIfBlank(),
            PhoneNumber = Phone.NullIfBlank(), AccessLevel = AccessLevels.Client, CanEnterDailyQc = CanEnterDailyQc,
            ClientModalities = ModalityLimit.ToStored()
        };
        var chosen = Sites.Where(s => s.IsChosen).ToList();
        var row = new AccountImportRow { RowNumber = 1, User = user, SiteIds = chosen.Select(s => s.SiteId).ToList() };
        ImportedAccount? created = null;
        if (Attempt(() => created = _create(row), "Could not create the account.") is { } error)
        {
            ValidationMessage = error;
            return;
        }
        Created = created;
        // No server step (ADM.11 review): the temporary password is this computer's only; the service's sign-in is set apart.
        string? practice = null;
        Attempt(() => practice = PracticeBrandManager.Get().Name.NullIfBlank(), "Could not read the practice name.");
        Welcome = new ClientWelcomeData(user.DisplayName, created!.Username, created.TemporaryPassword, chosen.Select(s => s.Name).ToList(),
            CanEnterDailyQc, Contact is { } c ? new WelcomeContact(c.DisplayName, c.EMail.NullIfBlank(), c.PhoneNumber.NullIfBlank()) : null,
            practice);
        OnPropertyChanged(nameof(Created));
        OnPropertyChanged(nameof(WelcomeText));
        Current = Step.Welcome;
    }

    /// <summary>Saves the welcome sheet as a PDF on the practice letterhead.</summary>
    [RelayCommand]
    private async Task SaveWelcomeSheet(Control? anchor)
    {
        if (Welcome is not { } data) return;
        string? saved = null;
        if (await AttemptAsync(async () =>
            {
                saved = await ExportService.SaveAsync(anchor, "Save the welcome sheet", ClientWelcomeSheet.FileName(data.Username, DateTime.Today),
                    ExportService.PdfFile, () => Task.Run(() => ClientWelcomeSheet.GeneratePdf(data with { Letterhead = PracticeBrandManager.LoadLetterhead() })));
            }, "Could not save the welcome sheet.") is { } error)
        {
            ValidationMessage = error;
            return;
        }
        if (saved is not null) Status = "Welcome sheet saved. Keep it private: it holds the temporary password.";
    }

    /// <summary>Copies the welcome text (sign-in steps, username and temporary password).</summary>
    [RelayCommand]
    private async Task CopyWelcome(Control? anchor)
    {
        if (Welcome is null) return;
        if (TopLevel.GetTopLevel(anchor)?.Clipboard is not { } clipboard)
        {
            Status = "The clipboard can't be reached. Save the welcome sheet instead.";
            return;
        }
        await clipboard.SetTextAsync(WelcomeText);
        Status = "Copied. Send it only to this person, then clear the clipboard.";
    }

    /// <summary>Cancel, Esc or the close button. Once the account is made it closes as Done: the account stays.</summary>
    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = Created is not null });
}
