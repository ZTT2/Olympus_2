using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Tour;

namespace Olympus_2.Tests.Tour;

/// <summary>The first-run tour's offer (kept per account in tour.json), its steps, and Settings › Take the Tour Again.</summary>
public sealed class TourViewModelTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-tour-" + Guid.NewGuid().ToString("N"));
    private readonly List<ApplicationPageNames> _opened = new();

    private static readonly User Physicist = new() { UserId = 7, AccessLevel = AccessLevels.Physicist };
    private static readonly User OtherPhysicist = new() { UserId = 8, AccessLevel = AccessLevels.Physicist };

    private TourStateStore Store => new(() => Path.Combine(_folder, TourStateStore.FileName));

    private TourViewModel NewTour() => new(Store, _opened.Add);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_first_sign_in_offers_the_tour_and_not_now_asks_again_next_time()
    {
        var tour = NewTour();
        tour.OfferIfFirstRun(Physicist);
        Assert.True(tour.IsOffered);

        tour.NotNowCommand.Execute(null);
        Assert.False(tour.IsOffered);
        Assert.False(tour.IsActive);

        var next = NewTour();
        next.OfferIfFirstRun(Physicist);
        Assert.True(next.IsOffered);
    }

    [Fact]
    public void Dont_ask_again_is_kept_for_that_account_only()
    {
        var tour = NewTour();
        tour.OfferIfFirstRun(Physicist);
        tour.DontAskAgainCommand.Execute(null);
        Assert.False(tour.IsOffered);
        Assert.True(Store.Load(Physicist.UserId!.Value).DontAsk);

        var next = NewTour();
        next.OfferIfFirstRun(Physicist);
        Assert.False(next.IsOffered);
        next.OfferIfFirstRun(OtherPhysicist);
        Assert.True(next.IsOffered);
    }

    [Fact]
    public void Trainees_and_nobody_signed_in_are_not_offered_a_tour()
    {
        var tour = NewTour();
        tour.OfferIfFirstRun(new User { UserId = 9, AccessLevel = AccessLevels.Trainee });
        Assert.False(tour.IsOffered);
        tour.OfferIfFirstRun(null);
        Assert.False(tour.IsOffered);
        Assert.False(TourViewModel.IsAvailableFor(new User { UserId = 9, AccessLevel = AccessLevels.Trainee }));
    }

    [Fact]
    public void Start_marks_the_tour_taken_and_walks_the_steps_with_next_back_and_finish()
    {
        var tour = NewTour();
        tour.OfferIfFirstRun(Physicist);
        tour.Start(Physicist);

        Assert.False(tour.IsOffered);
        Assert.True(tour.IsActive);
        Assert.True(Store.Load(Physicist.UserId!.Value).Taken);
        Assert.Same(TourSteps.Physicist[0], tour.Current);
        Assert.Equal($"1 of {TourSteps.Physicist.Count}", tour.ProgressText);
        Assert.False(tour.CanGoBack);
        Assert.Equal(ApplicationPageNames.Dashboard, Assert.Single(_opened));

        tour.NextCommand.Execute(null);
        Assert.Same(TourSteps.Physicist[1], tour.Current);
        Assert.True(tour.CanGoBack);
        tour.BackCommand.Execute(null);
        Assert.Same(TourSteps.Physicist[0], tour.Current);

        for (var i = 1; i < TourSteps.Physicist.Count; i++) tour.NextCommand.Execute(null);
        Assert.Equal("Finish", tour.NextText);
        // Only a step that names a page opens it (Plan Visit's step left with EQM-04: the hub's Start Visit replaced it).
        Assert.All(_opened, page => Assert.Contains(TourSteps.Physicist, step => step.Page == page));
        tour.NextCommand.Execute(null);
        Assert.False(tour.IsActive);
        Assert.Null(tour.Current);

        var next = NewTour();
        next.OfferIfFirstRun(Physicist);
        Assert.False(next.IsOffered);   // taken: never offered again
    }

    [Fact]
    public void Skip_closes_the_tour()
    {
        var tour = NewTour();
        tour.Start(new User { UserId = 11, AccessLevel = AccessLevels.Client });
        Assert.Same(TourSteps.Client[0], tour.Current);
        Assert.Equal(ApplicationPageNames.ClientDashboard, _opened[0]);

        tour.SkipCommand.Execute(null);
        Assert.False(tour.IsActive);
        Assert.Equal(string.Empty, tour.Title);
    }

    [AvaloniaFact]
    public void Take_the_tour_again_in_settings_starts_the_tour_on_the_dashboard()
    {
        var (db, _, _) = TestUsers.Setup();
        using (db)
        {
            var settings = new SettingsViewModel();
            var home = new HomeViewModel(new PageFactory(name => name == ApplicationPageNames.Settings
                ? settings
                : new PageViewModel { PageName = name }));
            home.GoToPage(ApplicationPageNames.Settings);
            Assert.True(settings.CanTakeTour);

            settings.TakeTourAgainCommand.Execute(null);

            Assert.True(home.Tour.IsActive);
            Assert.Equal(ApplicationPageNames.Dashboard, home.CurrentPageName);
            Assert.True(TourStateStore.Default.Load(GlobalConfig.currentUser!.UserId!.Value).Taken);

            // A new sign-in of the same account is not offered the tour again, and a running tour is closed.
            home.ShowStartPage();
            Assert.False(home.Tour.IsOffered);
            Assert.False(home.Tour.IsActive);
        }
    }
}
