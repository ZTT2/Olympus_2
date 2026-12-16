using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The access gates of the Home page (<see cref="HomeViewModel.CanOpenPhysicistApplications"/>,
/// <see cref="HomeViewModel.CanOpenAdmin"/> and the <c>GoTo…</c> commands) and of the Admin page
/// (<see cref="AdminViewModel.IsAuthorised"/>) for every kind of sign-in (OLY-78 audit H5).
/// </summary>
public class AccessGateTests
{
    private static User? SignIn(string who)
    {
        GlobalConfig.currentUser = who switch
        {
            "nobody" => null,
            "client" => new User { UserId = 81, Username = "client.gate", FirstName = "Clara", AccessLevel = AccessLevels.Client },
            "physicist" => new User { UserId = 82, Username = "phys.gate", FirstName = "Pat", AccessLevel = AccessLevels.Physicist },
            "admin" => new User { UserId = 83, Username = "admin.gate", FirstName = "Ada", AccessLevel = AccessLevels.Administrator },
            _ => throw new ArgumentOutOfRangeException(nameof(who))
        };
        return GlobalConfig.currentUser;
    }

    public static TheoryData<string, bool, bool> Rules()
    {
        var data = new TheoryData<string, bool, bool>();
        data.Add("nobody", false, false);
        data.Add("client", false, false);
        data.Add("physicist", true, false);
        data.Add("admin", true, true);
        return data;
    }

    /// <summary>Home with every page replaced by a Dashboard view model: the page name tells which page was opened.</summary>
    private static HomeViewModel NewHome()
    {
        var factory = new PageFactory(_ => new DashboardViewModel());
        return new HomeViewModel(factory);
    }

    [Theory]
    [MemberData(nameof(Rules))]
    public void The_static_gates_follow_the_access_level(string who, bool physicistApplications, bool admin)
    {
        try
        {
            SignIn(who);
            Assert.Equal(physicistApplications, HomeViewModel.CanOpenPhysicistApplications);
            Assert.Equal(admin, HomeViewModel.CanOpenAdmin);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    private static readonly (string Name, ApplicationPageNames Page, Func<HomeViewModel, IRelayCommand> Command)[] PhysicistPages =
    [
        ("Dashboard", ApplicationPageNames.Dashboard, h => h.GoToDashboardCommand),
        ("EquipmentManager", ApplicationPageNames.EquipmentManager, h => h.GoToEquipmentManagerCommand),
        ("Shielding", ApplicationPageNames.Shielding, h => h.GoToShieldingCommand),
        ("TestEquipment", ApplicationPageNames.TestEquipment, h => h.GoToTestEquipmentCommand),
        ("QualityControl", ApplicationPageNames.QualityControl, h => h.GoToQualityControlCommand),
        ("Dosimetry", ApplicationPageNames.Dosimetry, h => h.GoToDosimetryCommand),
        ("DicomViewer", ApplicationPageNames.DicomViewer, h => h.GoToDicomViewerCommand),
        ("FollowUps", ApplicationPageNames.FollowUps, h => h.GoToFollowUpsCommand),
        ("HealthSystems", ApplicationPageNames.HealthSystems, h => h.GoToHealthSystemsCommand),
        ("ServiceAgreements", ApplicationPageNames.ServiceAgreements, h => h.GoToServiceAgreementsCommand),
        ("Resource", ApplicationPageNames.Resource, h => h.GoToResourcesCommand)
    ];

    [AvaloniaTheory]
    [InlineData("client")]
    [InlineData("nobody")]
    public void A_client_or_nobody_cannot_open_any_physicist_page_or_Admin(string who)
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(who);
            var home = NewHome();
            var start = home.CurrentPageName;
            Assert.Equal(who == "client" ? ApplicationPageNames.ClientDashboard : ApplicationPageNames.Settings, start);

            foreach (var (name, _, command) in PhysicistPages)
            {
                command(home).Execute(null);
                Assert.True(start == home.CurrentPageName, $"{name} opened for {who}");
            }

            home.GoToAdminCommand.Execute(null);
            Assert.Equal(start, home.CurrentPageName);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaTheory]
    [InlineData("physicist")]
    [InlineData("admin")]
    public void A_physicist_or_administrator_opens_every_physicist_page(string who)
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(who);
            var home = NewHome();
            Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);

            foreach (var (name, page, command) in PhysicistPages)
            {
                command(home).Execute(null);
                Assert.True(page == home.CurrentPageName, $"{name} did not open for {who}");
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Only_an_administrator_opens_Admin()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn("physicist");
            var home = NewHome();
            home.GoToAdminCommand.Execute(null);
            Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);

            SignIn("admin");
            home.GoToAdminCommand.Execute(null);
            Assert.Equal(ApplicationPageNames.Admin, home.CurrentPageName);
            Assert.Equal("Administration", home.ViewTitleName);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaTheory]
    [InlineData("nobody", false)]
    [InlineData("client", false)]
    [InlineData("physicist", false)]
    [InlineData("admin", true)]
    public void The_Admin_page_loads_accounts_only_for_an_administrator(string who, bool admin)
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(who);
            var page = new AdminViewModel();

            Assert.Equal(admin, page.IsAuthorised);
            Assert.Equal(admin, page.Users.Count > 0);

            page.RefreshCommand.Execute(null);   // the gate also stops a later refresh
            Assert.Equal(admin, page.Users.Count > 0);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
