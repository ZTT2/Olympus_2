using System.Net.Http.Json;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Browser.Services;
using Olympus.Browser.ViewModels;
using Olympus.Browser.Views;
using Olympus.Look;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Tests;

namespace Olympus.Browser.Tests;

/// <summary>
/// The shell and its pages, shown on headless Avalonia against canned answers. OLYMPUS_UI_SHOTS names a folder for a picture of every
/// page at a phone, a tablet and a desktop width.
/// </summary>
public sealed class ShellTests
{
    private readonly FakeService _fake = FakeService.WithData();
    private readonly ManualTime _time = new();
    private readonly ShellViewModel _shell;

    public ShellTests() => _shell = new ShellViewModel(_fake.Client, _time);

    private Window Show(double width = 1280, double height = 800)
    {
        var window = new Window { Width = width, Height = height, Content = new ShellView { DataContext = _shell } };
        window.Show();
        Settle();
        return window;
    }

    /// <summary>The fake service answers at once, so a page's load is done after a few turns of the UI thread.</summary>
    private static void Settle()
    {
        for (var i = 0; i < 20; i++) Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task SignInAsync()
    {
        _shell.SignIn!.Username = "client";
        _shell.SignIn.Password = "democlientpass";
        await _shell.SignIn.SignInCommand.ExecuteAsync(null);
        Settle();
    }

    private void Go(BrowserPage section)
    {
        _shell.Navigation.Single(n => n.BrowserPage == section).Open.Execute(null);
        Settle();
    }

    private static T Find<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static bool Shows(Visual root, string text) =>
        root.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text?.Contains(text, StringComparison.Ordinal) == true);

    [AvaloniaFact]
    public async Task Signing_in_opens_the_dashboard_with_the_sites_and_the_unread_count()
    {
        var window = Show();
        Assert.Equal("Use the username and password from your physicist.", _shell.SignIn!.Description);
        Assert.False(Shows(window, "OLYMPUS"));   // nothing of the app behind the sign-in form

        await SignInAsync();

        Assert.IsType<DashboardViewModel>(_shell.Page);
        Assert.Equal("client", _shell.AccountName);
        Assert.Equal(1, _shell.Navigation[2].Badge);
        foreach (var text in new[] { "Client Dashboard", "Northside Imaging", "2 overdue", "1 due in 30 days", "Never tested", "15 days overdue" })
            Assert.True(Shows(window, text), text);
        Assert.Null(_shell.SignIn);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_unit_opens_from_the_list_and_Back_returns()
    {
        var window = Show();
        await SignInAsync();
        Go(BrowserPage.Units);
        var units = Assert.IsType<UnitsViewModel>(_shell.Page);
        units.SearchText = "dx x-ray";
        Settle();
        var row = Assert.Single(Assert.Single(units.Groups).Units);

        row.Open.Execute(null);
        Settle();

        var unit = Assert.IsType<UnitDetailViewModel>(_shell.Page);
        Assert.Equal("Carestream DRX-1", unit.Title);
        Assert.True(_shell.Navigation[1].IsSelected);
        foreach (var text in new[] { "Completed tests", "Radiographic annual survey", "Pass", "Fail", "No result", "12 months" })
            Assert.True(Shows(window, text), text);

        Assert.Equal(2, _shell.BackDepth);
        Assert.True(_shell.GoBack());
        Assert.Same(units, _shell.Page);
        Assert.True(_shell.GoBack());
        Assert.IsType<DashboardViewModel>(_shell.Page);
        Assert.Equal(0, _shell.BackDepth);
        Assert.False(_shell.GoBack());   // the browser's own Back then leaves
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_room_view_shows_the_walls_their_lead_and_the_5_G_line()
    {
        _fake.Answers["GET /client/units/u2/room"] = () => FakeService.Ok(new ClientRoomResponse("Carestream DRX-1", "Room 2 design",
        [
            new ClientRoomWall("North wall", "Corridor", ClientRoom.BearingOf("North wall"), 1.0, "2 mm Lead", "Pass"),
            new ClientRoomWall("Door", "Waiting room", null, 0.5, null, null)
        ], new ClientFringeLine("5 G line (0.5 mT)", 2.5, 4)));
        var window = Show();
        await SignInAsync();
        Go(BrowserPage.Units);
        var units = Assert.IsType<UnitsViewModel>(_shell.Page);
        units.SearchText = "dx x-ray";
        Settle();
        Assert.Single(Assert.Single(units.Groups).Units).Open.Execute(null);
        Settle();
        var unit = Assert.IsType<UnitDetailViewModel>(_shell.Page);
        unit.OpenRoomCommand.Execute(null);
        Settle();

        var room = Assert.IsType<RoomViewModel>(_shell.Page);
        Assert.True(_shell.CanGoBack);
        foreach (var text in new[] { "Experimental", "North wall", "1.0 mm lead required · 2 mm Lead · Pass", "Not verified", "No direction",
                     "5 G line (0.5 mT): 2.5 m across the bore, 4.0 m along it, from the magnet's centre.", "No compass: the plan shows north at the top." })
            Assert.True(Shows(window, text), text);
        Assert.Equal(2, room.Walls.Count);
        Assert.Contains("1 North wall, North, Pass", room.PlanName);
        Assert.True(room.CanUseCompass);
        await room.UseCompassCommand.ExecuteAsync(null);   // no compass in a test browser
        Assert.Equal(CompassStates.None, room.CompassState);
        Assert.False(room.CanUseCompass);
        Assert.True(_shell.GoBack());
        Assert.Same(unit, _shell.Page);
        window.Close();
    }

    private sealed class FakeSensors(params string[] answers) : IRoomSensors
    {
        private int _asked;
        public Action<double>? Heading;
        public int Stopped;
        public Task<bool> ArSupportedAsync() => Task.FromResult(true);

        public Task<string> RequestHeadingAsync(Action<double> heading)
        {
            Heading = heading;
            return Task.FromResult(answers[Math.Min(_asked++, answers.Length - 1)]);
        }

        public void StopHeading() => Stopped++;
    }

    [AvaloniaFact]
    public async Task A_refused_compass_can_be_asked_again_and_stops_when_the_page_closes()
    {
        _fake.Answers["GET /client/units/u2/room"] = () => FakeService.Ok(new ClientRoomResponse("Carestream DRX-1", null,
            [new ClientRoomWall("East wall", null, 90, 1.0, null, "Fail")], null));
        var sensors = new FakeSensors(CompassStates.Denied, CompassStates.On);
        var before = RoomSensors.Current;
        RoomSensors.Current = sensors;
        try
        {
            var window = Show();
            await SignInAsync();
            Go(BrowserPage.Units);
            var units = Assert.IsType<UnitsViewModel>(_shell.Page);
            units.SearchText = "dx x-ray";
            Settle();
            Assert.Single(Assert.Single(units.Groups).Units).Open.Execute(null);
            Settle();
            Assert.IsType<UnitDetailViewModel>(_shell.Page).OpenRoomCommand.Execute(null);
            Settle();
            var room = Assert.IsType<RoomViewModel>(_shell.Page);
            Assert.True(Shows(window, "This browser offers augmented reality (WebXR), but anchoring walls in the camera view is not built yet: the plan below is shown instead."));

            await room.UseCompassCommand.ExecuteAsync(null);
            Assert.True(room.IsCompassDenied);
            Assert.True(room.CanUseCompass);                  // try again
            await room.UseCompassCommand.ExecuteAsync(null);
            Assert.Equal(CompassStates.On, room.CompassState);
            sensors.Heading!(92);
            Settle();
            Assert.Equal(92, room.Heading);
            Assert.Equal("Facing 92° from north", room.HeadingText);
            sensors.Heading!(94);                             // under 5°: the text stays
            Settle();
            Assert.Equal("Facing 92° from north", room.HeadingText);

            Assert.True(_shell.GoBack());
            Assert.Equal(1, sensors.Stopped);
            window.Close();
        }
        finally
        {
            RoomSensors.Current = before;
        }
    }

    [Fact]
    public void A_wall_name_gives_its_direction_and_the_phone_turns_the_plan()
    {
        Assert.Equal(0, ClientRoom.BearingOf("North wall"));
        Assert.Equal(135, ClientRoom.BearingOf("SE wall (corridor)"));
        Assert.Equal(315, ClientRoom.BearingOf("north-west partition"));
        Assert.Null(ClientRoom.BearingOf("Store room wall"));
        Assert.Null(ClientRoom.BearingOf("Wall A"));
        Assert.Equal(270, ClientRoom.ScreenAngle(0, 90));    // facing east, north is on the left
        Assert.Equal(90, ClientRoom.ScreenAngle(90, null));  // no compass: north up
    }

    [AvaloniaFact]
    public async Task Show_All_Units_opens_the_units_of_that_site_and_a_search_with_no_match_says_so()
    {
        var window = Show();
        await SignInAsync();

        Go(BrowserPage.Units);
        ((UnitsViewModel)_shell.Page!).OnlyDueSoon = true;   // a chip left on must not hide the site's units
        Go(BrowserPage.Dashboard);

        ((DashboardViewModel)_shell.Page!).Sites[0].ShowUnits.Execute(null);
        Settle();

        var units = Assert.IsType<UnitsViewModel>(_shell.Page);
        Assert.Equal("Northside Imaging", Assert.Single(units.Groups).SiteName);
        Assert.False(units.OnlyDueSoon);
        units.SearchText = "";
        var all = units.Groups.Sum(g => g.Units.Count);

        units.OnlyOverdue = true;
        Assert.Equal(units.OverdueCount, units.Groups.Sum(g => g.Units.Count));
        Assert.All(units.Groups.SelectMany(g => g.Units), u => Assert.True(u.Status.IsBad));
        units.OnlyDueSoon = true;
        Assert.Equal(units.OverdueCount + units.DueSoonCount, units.Groups.Sum(g => g.Units.Count));
        units.ClearFiltersCommand.Execute(null);
        Assert.Equal(all, units.Groups.Sum(g => g.Units.Count));

        // A phone's keyboard still composes the word: the box shows it, its Text does not have it yet.
        Find<TextBox>(window, "SearchBox").GetVisualDescendants().OfType<TextPresenter>().Single().PreeditText = "carestream";
        Assert.Equal("Carestream DRX-1", Assert.Single(Assert.Single(units.Groups).Units).Title);
        Find<TextBox>(window, "SearchBox").GetVisualDescendants().OfType<TextPresenter>().Single().PreeditText = null;

        units.SearchText = "nothing like this";
        Settle();
        Assert.True(Shows(window, "No unit matches your search."));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_failed_page_says_why_and_a_reload_shows_it()
    {
        var good = _fake.Answers["GET /client/units"];
        _fake.Answers["GET /client/units"] = FakeService.Unreachable;
        var window = Show();
        await SignInAsync();
        Go(BrowserPage.Units);

        Assert.True(Shows(window, "Cannot reach the sync server at sync.test."));
        Assert.False(Find<StackPanel>(window, "PageLoading").IsVisible);

        _fake.Answers["GET /client/units"] = good;
        await _shell.Page!.ReloadAsync();
        Settle();
        Assert.False(Find<Border>(window, "PageProblem").IsVisible);
        Assert.True(Shows(window, "Carestream DRX-1"));

        // A later failure keeps what is on the page.
        _fake.Answers["GET /client/units"] = () => FakeService.Error(503);
        await _shell.Page.ReloadAsync();
        Settle();
        Assert.True(Shows(window, "The sync server had a problem."));
        Assert.True(Shows(window, "Carestream DRX-1"));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_spanish_account_gets_its_pages_in_spanish_and_the_sign_in_page_is_english_again()
    {
        var english = _fake.Answers["GET /client/dashboard"];
        _fake.Answers["GET /client/dashboard"] = () =>
        {
            var dashboard = english().Content.ReadFromJsonAsync<ClientDashboardResponse>(new JsonSerializerOptions(JsonSerializerDefaults.Web)).Result!;
            return FakeService.Ok(dashboard with { Language = ClientLanguages.Spanish });
        };
        var window = Show();
        void Rebuild(object? sender, EventArgs e) => window.Content = new ShellView { DataContext = _shell };   // as App does
        ClientText.Changed += Rebuild;
        try
        {
            await SignInAsync();
            await _shell.Page!.ReloadAsync();
            Settle();
            Assert.Equal("es", ClientText.Language);
            Assert.True(Shows(window, "Panel del cliente"));
            Assert.True(Shows(window, "Cerrar sesión"));
            Assert.True(Shows(window, "Vencido"));
            Assert.Equal("Equipos", _shell.Navigation.Single(n => n.BrowserPage == BrowserPage.Units).Label);
            Go(BrowserPage.Units);
            Assert.True(Shows(window, "Vencen en 30 días"));

            _shell.SignOutCommand.Execute(null);
            Settle();
            Assert.Equal(ClientText.English, ClientText.Language);
            Assert.Equal("Ha cerrado la sesión.", _shell.SignIn!.Notice);   // said in the language of the account that left
        }
        finally
        {
            ClientText.Changed -= Rebuild;
            ClientText.Use(null);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Pages_with_nothing_to_list_say_so()
    {
        _fake.Answers["GET /client/dashboard"] = () => FakeService.Ok(new ClientDashboardResponse(FakeService.Today, []));
        _fake.Answers["GET /client/units"] = () => FakeService.Ok(new ClientUnitsResponse(FakeService.Today, []));
        _fake.Answers["GET /client/conversations"] = () => FakeService.Ok(new ClientConversationsResponse(0, []));
        var window = Show();
        await SignInAsync();

        Assert.True(Shows(window, "No sites are assigned to your account yet."));
        Go(BrowserPage.Units);
        Assert.True(Shows(window, "Your sites have no units yet."));
        Go(BrowserPage.Messages);
        Assert.True(Shows(window, "You have no messages."));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Opening_a_conversation_marks_it_read_and_a_reply_is_sent()
    {
        var window = Show();
        await SignInAsync();
        Go(BrowserPage.Messages);
        var page = Assert.IsType<MessagesViewModel>(_shell.Page);
        Assert.True(Shows(window, "Choose a conversation to read it."));

        await page.Conversations[0].OpenCommand.ExecuteAsync(null);
        Settle();

        Assert.Contains("POST /client/conversations/c1/read", _fake.Requests);
        Assert.Equal(0, _shell.Navigation[2].Badge);
        Assert.True(Shows(window, "Does Tuesday morning suit you?"));
        Assert.True(Shows(window, "Seen by Admin"));
        Assert.False(page.SendCommand.CanExecute(null));

        page.Reply = " Tuesday is ";
        page.ComposingText = "fine.";   // sent with a key: nothing committed the word that is still being composed
        Assert.True(page.SendCommand.CanExecute(null));
        await page.SendCommand.ExecuteAsync(null);

        Assert.Contains("\"Tuesday is fine.\"", _fake.Bodies["POST /client/conversations/c1/messages"]);
        Assert.Equal("", page.Reply);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_reply_that_fails_or_is_left_stays()
    {
        _fake.Answers["POST /client/conversations/c1/messages"] = () => FakeService.Error(403, "forbidden");
        await SignInAsync();
        Go(BrowserPage.Messages);
        var page = (MessagesViewModel)_shell.Page!;
        await page.OpenAsync("c1");
        page.Reply = "Tuesday is fine.";

        await page.SendCommand.ExecuteAsync(null);

        Assert.Equal("Your message was not sent. Your account may not do this. Ask your physicist.", page.ThreadProblem);
        Assert.Equal("Tuesday is fine.", page.Reply);

        await page.OpenAsync("c2");
        Assert.Equal("", page.Reply);
        await page.OpenAsync("c1");
        Assert.Equal("Tuesday is fine.", page.Reply);
    }

    [AvaloniaFact]
    public async Task An_ended_sign_in_returns_to_an_empty_sign_in_page_with_a_sentence()
    {
        var window = Show();
        await SignInAsync();
        _fake.Answers["GET /client/units"] = () => FakeService.Error(401);

        Go(BrowserPage.Units);

        Assert.Equal(PageText.SignInExpired, _shell.SignIn!.Notice);
        Assert.Equal("", _shell.SignIn.Username);
        Assert.Null(_shell.Page);
        Assert.Equal("", _shell.AccountName);
        Assert.False(Shows(window, "Northside Imaging"));
        Assert.False(_shell.GoBack());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Sign_Out_tells_the_service_and_forgets_the_pages()
    {
        await SignInAsync();
        _shell.SignOutCommand.Execute(null);
        Settle();

        Assert.Equal(PageText.SignedOut, _shell.SignIn!.Notice);
        Assert.Contains("POST /auth/logout", _fake.Requests);
        _shell.Navigation[0].Open.Execute(null);
        Assert.Null(_shell.Page);
    }

    [AvaloniaFact]
    public async Task The_idle_time_warns_then_signs_out()
    {
        var window = Show();
        await SignInAsync();

        _time.Advance(TimeSpan.FromMinutes(14.5));
        _shell.CheckIdle();
        Settle();
        Assert.True(Find<Border>(window, "IdleWarning").IsVisible);

        _shell.NoteInput();
        Assert.False(_shell.ShowsIdleWarning);
        _time.Advance(TimeSpan.FromMinutes(13));
        _shell.CheckIdle();
        Assert.True(_shell.IsSignedIn);

        _time.Advance(TimeSpan.FromMinutes(2));
        _shell.CheckIdle();
        Assert.Equal("You were signed out after 15 minutes without activity.", _shell.SignIn!.Notice);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Input_after_a_long_sleep_signs_out_and_does_not_go_on()
    {
        await SignInAsync();
        _time.Advance(TimeSpan.FromHours(3));
        _shell.NoteInput();   // no timer tick ran while the device slept
        Assert.NotNull(_shell.SignIn);
    }

    [AvaloniaFact]
    public async Task The_browsers_Back_after_a_long_sleep_signs_out_too()
    {
        await SignInAsync();
        Go(BrowserPage.Units);
        _time.Advance(TimeSpan.FromHours(3));
        Assert.False(_shell.GoBack());
        Assert.NotNull(_shell.SignIn);
    }

    [AvaloniaFact]
    public async Task A_sign_in_that_fails_after_the_password_change_goes_on_with_the_new_password()
    {
        var logins = 0;
        _fake.Answers["POST /auth/login"] = () => ++logins == 1 ? FakeService.Error(403, "password_change_required") : FakeService.Unreachable();
        _fake.Answers["POST /auth/password"] = () => new HttpResponseMessage(System.Net.HttpStatusCode.NoContent);
        await SignInAsync();
        var signIn = _shell.SignIn!;
        Assert.True(signIn.NeedsNewPassword);

        (signIn.NewPassword, signIn.ConfirmNewPassword) = ("my-own-demo-pass", "my-own-demo-pass");
        await signIn.SignInCommand.ExecuteAsync(null);

        // The sign-in form copies Password into its box: the next try must not send the temporary one.
        Assert.Equal((false, "my-own-demo-pass", "", ""), (signIn.NeedsNewPassword, signIn.Password, signIn.NewPassword, signIn.ConfirmNewPassword));
        Assert.True(signIn.HasProblem);
    }

    [AvaloniaFact]
    public async Task A_password_left_on_the_sign_in_page_is_emptied()
    {
        _fake.Answers["POST /auth/login"] = FakeService.Unreachable;
        await SignInAsync();
        Assert.Equal("democlientpass", _shell.SignIn!.Password);   // kept for another try

        _time.Advance(TimeSpan.FromMinutes(16));
        _shell.CheckIdle();
        Assert.Equal(("", ""), (_shell.SignIn.Username, _shell.SignIn.Password));
    }

    [AvaloniaFact]
    public async Task A_phone_has_its_navigation_below_and_shows_the_list_or_the_conversation()
    {
        var window = Show(375, 700);
        await SignInAsync();
        Assert.True(Find<Border>(window, "PhoneNavigation").IsVisible);
        Assert.False(Find<Border>(window, "SideNavigation").IsVisible);

        Go(BrowserPage.Messages);
        Assert.True(Find<Border>(window, "ConversationList").IsVisible);
        Assert.False(Find<Border>(window, "Thread").IsVisible);

        await ((MessagesViewModel)_shell.Page!).OpenAsync("c1");
        Settle();
        Assert.False(Find<Border>(window, "ConversationList").IsVisible);
        Assert.True(Find<Border>(window, "Thread").IsVisible);

        Assert.Equal(2, _shell.BackDepth);
        Assert.True(_shell.GoBack());   // closes the conversation first
        Assert.Equal(1, _shell.BackDepth);
        Assert.IsType<MessagesViewModel>(_shell.Page);

        window.Width = 1280;
        Settle();
        Assert.False(Find<Border>(window, "PhoneNavigation").IsVisible);
        Assert.True(Find<Border>(window, "SideNavigation").IsVisible);
        window.Close();
    }

    /// <summary>No page is wider than the window: nothing is cut off at the right edge.</summary>
    [AvaloniaTheory]
    [InlineData(360, 640)]
    [InlineData(375, 812)]
    [InlineData(820, 1100)]
    [InlineData(1280, 800)]
    public async Task Every_page_fits_its_width(int width, int height)
    {
        var shots = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        var window = Show(width, height);

        await CheckAsync("0-signin");
        await SignInAsync();
        await CheckAsync("1-dashboard");
        Go(BrowserPage.Units);
        await CheckAsync("2-units");
        ((UnitsViewModel)_shell.Page!).Groups[0].Units[1].Open.Execute(null);
        await CheckAsync("3-unit");
        Go(BrowserPage.Messages);
        await CheckAsync("4-messages");
        await ((MessagesViewModel)_shell.Page!).OpenAsync("c1");
        await CheckAsync("5-conversation");
        _fake.Answers["GET /client/units"] = FakeService.Unreachable;
        Go(BrowserPage.Units);
        _time.Advance(TimeSpan.FromMinutes(14.5));
        _shell.CheckIdle();
        await CheckAsync("6-problem");
        window.Close();

        async Task CheckAsync(string name)
        {
            Settle();
            foreach (var control in window.GetVisualDescendants().OfType<Control>()
                         .Where(c => c is TextBlock or Button or TextBox && c.IsEffectivelyVisible && c.Bounds.Width > 0))
                if (control.TranslatePoint(new Point(control.Bounds.Width, 0), window) is { } right)
                    Assert.True(right.X <= width + 0.5, $"{name}: {control} {(control as TextBlock)?.Text} ends at {right.X}");
            if (string.IsNullOrEmpty(shots)) return;
            Directory.CreateDirectory(shots);
            foreach (var theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                Application.Current!.RequestedThemeVariant = theme;
                for (var i = 0; i < 4; i++)   // ShadUI fades colours between themes
                {
                    Settle();
                    await Task.Delay(100);
                }
                Settle();
                window.CaptureRenderedFrame()!.Save(Path.Combine(shots, $"{width}-{name}-{theme}.png"), new PngBitmapEncoderOptions());
            }
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }
}
