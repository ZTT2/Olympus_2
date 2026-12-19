using System;
using System.Collections.Generic;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus.Browser.Services;
using Olympus.Look;

namespace Olympus.Browser.ViewModels;

/// <summary>One entry of the navigation (beside the page, or under it on a phone); its label is a <see cref="ClientText"/> key.</summary>
public sealed partial class NavigationItem(string labelKey, BrowserPage section, IRelayCommand open) : ObservableObject
{
    public string Label => ClientText.Get(labelKey);
    public BrowserPage BrowserPage => section;
    public string Hue => PageViewModel.HueOf(section);
    public IRelayCommand Open => open;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBadge))]
    public partial int Badge { get; set; }

    public bool HasBadge => Badge > 0;
}

/// <summary>The app's frame: the sign-in page, or the signed-in pages with their navigation, the account and the idle sign-out.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly ClientApi _api;
    private readonly TimeProvider _time;
    private readonly Stack<PageViewModel> _back = new();
    private readonly NavigationItem _messagesItem;
    private ClientSession? _session;
    private IdleSignOut _idle;
    private DashboardViewModel? _dashboard;
    private UnitsViewModel? _units;
    private MessagesViewModel? _messages;

    public ShellViewModel(HttpClient http, TimeProvider time)
    {
        (_api, _time, _idle) = (new ClientApi(http), time, new IdleSignOut(time));
        _messagesItem = new NavigationItem("Nav.Messages", BrowserPage.Messages, new RelayCommand(() => Show(_messages)));
        Navigation =
        [
            new("Nav.Dashboard", BrowserPage.Dashboard, new RelayCommand(() => Show(_dashboard))),
            new("Nav.Units", BrowserPage.Units, new RelayCommand(() => Show(_units))),
            _messagesItem
        ];
        Content = new SignInViewModel(_api, Start);
    }

    public IReadOnlyList<NavigationItem> Navigation { get; }

    /// <summary>What the window shows: a <see cref="SignInViewModel"/> or a <see cref="PageViewModel"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Page), nameof(SignIn), nameof(IsSignedIn), nameof(CanGoBack))]
    public partial ObservableObject Content { get; private set; }

    public PageViewModel? Page => Content as PageViewModel;
    public SignInViewModel? SignIn => Content as SignInViewModel;
    public bool IsSignedIn => Content is PageViewModel;

    /// <summary>The page header's Back button: for a unit's page, which is not in the navigation.</summary>
    public bool CanGoBack => Content is UnitDetailViewModel or RoomViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccountInitial))]
    public partial string AccountName { get; private set; } = "";

    public string AccountInitial => AccountName.Length > 0 ? AccountName[..1].ToUpperInvariant() : "";

    /// <summary>Less than a minute is left before the idle sign-out.</summary>
    [ObservableProperty]
    public partial bool ShowsIdleWarning { get; private set; }

    private void Start(ClientSession session)
    {
        _session = session;
        _idle = new IdleSignOut(_time);
        AccountName = session.AccountName;
        session.Expired += (_, _) => Leave(session, PageText.SignInExpired);
        _dashboard = new DashboardViewModel(session, OpenUnit, ShowUnitsOf);
        _units = new UnitsViewModel(session, OpenUnit);
        var messages = _messages = new MessagesViewModel(session);
        messages.PropertyChanged += (_, e) =>
        {
            if (_messages != messages) return;
            if (e.PropertyName == nameof(MessagesViewModel.Unread)) _messagesItem.Badge = messages.Unread;
            if (e.PropertyName == nameof(MessagesViewModel.IsOpen)) OnPropertyChanged(nameof(BackDepth));
        };
        Show(_dashboard);
        _ = messages.ReloadAsync();   // the unread number beside Messages
    }

    /// <summary>Goes to a page and reads its data again.</summary>
    private void Show(PageViewModel? page)
    {
        if (page is null) return;
        if (Page is { } from && from != page) _back.Push(from);
        Display(page);
    }

    private void Display(PageViewModel page)
    {
        if (Content is RoomViewModel room && room != page) room.Stop();   // the Room View's compass stops when it closes
        Content = page;
        OnPropertyChanged(nameof(BackDepth));
        foreach (var item in Navigation) item.IsSelected = item.BrowserPage == page.BrowserPage;
        _ = page.ReloadAsync();
    }

    private void OpenUnit(string uid)
    {
        if (_session is { } session) Show(new UnitDetailViewModel(session, uid, OpenRoom));
    }

    private void OpenRoom(string uid, string label)
    {
        if (_session is { } session) Show(new RoomViewModel(session, uid, label, RoomSensors.Current));
    }

    private void ShowUnitsOf(string siteName)
    {
        if (_units is null) return;
        (_units.SearchText, _units.OnlyOverdue, _units.OnlyDueSoon) = (siteName, false, false);
        Show(_units);
    }

    /// <summary>How many times <see cref="GoBack"/> works from here: the browser's history holds as many entries (<c>BrowserHistory</c>).</summary>
    public int BackDepth => _back.Count + (_messages is { IsOpen: true } ? 1 : 0);

    /// <summary>The page before this one. False: there is none (the browser's own Back then leaves the app).</summary>
    public bool GoBack()
    {
        CheckIdle();   // the browser's Back reaches no input handler
        if (Page is not { } page) return false;
        if (page.GoBack()) return true;
        if (!_back.TryPop(out var previous)) return false;
        Display(previous);
        return true;
    }

    [RelayCommand]
    private void Back() => GoBack();

    [RelayCommand]
    private void SignOut()
    {
        if (_session is { } session) Leave(session, PageText.SignedOut);
    }

    /// <summary>Keyboard or pointer input anywhere on the page.</summary>
    public void NoteInput()
    {
        CheckIdle();   // first: input that wakes a sleeping device must not save a sign-in whose time is over
        _idle.NoteInput();
        ShowsIdleWarning = false;
    }

    /// <summary>Runs on a timer in the page: warns, then signs out. On the sign-in page it empties the boxes.</summary>
    public void CheckIdle()
    {
        var timedOut = _idle.State == IdleState.TimedOut;
        if (_session is { } session)
        {
            if (timedOut) Leave(session, PageText.SignedOutIdle);
            else ShowsIdleWarning = _idle.State == IdleState.Warning;
        }
        else if (timedOut)
        {
            SignIn?.Forget();
            _idle = new IdleSignOut(_time);
        }
    }

    /// <summary>Back to an empty sign-in page: every page with its data is dropped, and the service is told when the sign-in still stands.</summary>
    private void Leave(ClientSession session, string notice)
    {
        if (_session != session) return;
        (_session, _dashboard, _units, _messages) = (null, null, null, null);
        _idle = new IdleSignOut(_time);
        _back.Clear();
        (AccountName, ShowsIdleWarning) = ("", false);
        _messagesItem.Badge = 0;
        if (Content is RoomViewModel room) room.Stop();
        Content = new SignInViewModel(_api, Start) { Notice = notice };
        OnPropertyChanged(nameof(BackDepth));
        ClientText.Use(null);   // the sign-in page is English: the next account's language comes with its dashboard
        _ = session.SignOutAsync();
    }
}
