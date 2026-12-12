using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Services;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The feedback kit (FND-05, standard S7): Undo for any reversible action (<see cref="UndoOffers"/>), the page
/// <see cref="Banner"/>, the <see cref="Skeleton"/> and <see cref="LoadState.ShowsSkeleton"/> (never 0 before the number is
/// known), the <see cref="EmptyState"/> and the "Updated just now" note.
/// </summary>
public class FeedbackKitTests
{
    /// <summary>A view model with the toasts it shows recorded and the protected helpers opened up.</summary>
    private sealed class Page : ViewModelBase
    {
        public List<(string Title, string Message, bool Success)> Messages { get; } = new();

        protected override void NotifyUser(string title, string message, bool success = true) =>
            Messages.Add((title, message, success));

        public bool Do(string done, Action action, Action undo, Action reload) =>
            DoWithUndo("Reports", done, action, undo, reload, "Could not acknowledge the report.");
    }

    /// <summary>In the window and not hidden by any ancestor (a hidden presenter doesn't even attach its content).</summary>
    private static bool OnScreen(Control control) => control.GetVisualAncestors().OfType<Window>().Any() && control.IsEffectivelyVisible;

    private static T Part<T>(Control owner, string name) where T : Control =>
        owner.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [Fact]
    public void A_reversible_action_is_undone_once()
    {
        var undone = 0;
        var action = new ReversibleAction("Acknowledged the report", () => undone++);

        Assert.True(action.Undo());
        Assert.False(action.Undo());   // the second press is too late
        Assert.Equal(1, undone);
        Assert.True(action.IsUndone);
    }

    [AvaloniaFact]
    public void Do_with_undo_runs_the_action_offers_undo_and_undo_puts_it_back()
    {
        using var scope = new PendingDeletesScope();
        var page = new Page();
        var state = "sent";
        var reloads = 0;

        Assert.True(page.Do("Acknowledged the report", () => state = "acknowledged", () => state = "sent", () => reloads++));

        Assert.Equal("acknowledged", state);
        Assert.Equal(1, reloads);
        Assert.Empty(page.Messages);   // the Undo toast takes the place of a success toast
        var offer = Assert.Single(scope.Offers);
        Assert.Equal("Acknowledged the report", offer.Message);

        Assert.True(offer.Undo());
        Assert.Equal("sent", state);
        Assert.Equal(2, reloads);
        Assert.False(offer.Undo());
        Assert.Equal(2, reloads);
    }

    [AvaloniaFact]
    public void A_failed_action_says_so_and_offers_no_undo()
    {
        using var scope = new PendingDeletesScope();
        var page = new Page();
        var reloads = 0;

        Assert.False(page.Do("Acknowledged the report", () => throw new InvalidOperationException(), () => { }, () => reloads++));

        Assert.Empty(scope.Offers);
        Assert.Equal(0, reloads);
        var message = Assert.Single(page.Messages);
        Assert.Equal("Reports", message.Title);
        Assert.False(message.Success);
    }

    [AvaloniaFact]
    public void A_failed_undo_says_so_and_reloads()
    {
        using var scope = new PendingDeletesScope();
        var page = new Page();
        var reloads = 0;
        page.Do("Withdrew the request", () => { }, () => throw new InvalidOperationException(), () => reloads++);

        Assert.True(Assert.Single(scope.Offers).Undo());

        Assert.Equal(2, reloads);
        var message = Assert.Single(page.Messages);
        Assert.Equal("Reports", message.Title);
        Assert.False(message.Success);
    }

    [AvaloniaFact]
    public void A_waiting_delete_is_offered_through_the_same_undo_toast()
    {
        using var scope = new PendingDeletesScope();
        var restored = 0;
        scope.Deletes.Schedule("Units", 7, "unit XR-101", commit: () => { }, restoreUi: () => restored++);

        var offer = Assert.IsType<PendingDeleteUndo>(Assert.Single(scope.Offers));
        Assert.Equal("Deleted unit XR-101", offer.Message);
        Assert.Equal("unit XR-101 was already deleted.", offer.TooLateMessage);
        Assert.True(offer.Undo());
        Assert.Equal(1, restored);
        Assert.False(offer.Undo());
    }

    [AvaloniaFact]
    public async Task A_page_shows_skeletons_until_its_first_load_lands_and_keeps_its_numbers_after()
    {
        var loading = new LoadState();
        Assert.True(loading.ShowsSkeleton);
        Assert.Null(loading.LastLoaded);

        await loading.Run<int>("overdue units", () => throw new InvalidOperationException("locked"), _ => { });
        Assert.True(loading.ShowsSkeleton);   // a failed first load still doesn't know the number: no 0

        await loading.Run("overdue units", () => 3, _ => { });
        Assert.False(loading.ShowsSkeleton);
        Assert.NotNull(loading.LastLoaded);

        await loading.Run<int>("overdue units", () => throw new InvalidOperationException("locked"), _ => { });
        Assert.False(loading.ShowsSkeleton);  // a later failure keeps what is shown
    }

    [Fact]
    public void The_updated_note_says_how_fresh_the_data_is()
    {
        var now = new DateTime(2026, 12, 9, 14, 30, 0);
        Assert.Equal("", LoadState.Freshness(null, loading: true, now));
        Assert.Equal("Updating…", LoadState.Freshness(now.AddMinutes(-3), loading: true, now));
        Assert.Equal("Updated just now", LoadState.Freshness(now.AddSeconds(-20), loading: false, now));
        Assert.Equal("Updated 5 min ago", LoadState.Freshness(now.AddMinutes(-5), loading: false, now));
        Assert.Equal("Updated at 12:02", LoadState.Freshness(new DateTime(2026, 12, 9, 12, 2, 0), loading: false, now));
        Assert.StartsWith("Updated 8 Dec", LoadState.Freshness(new DateTime(2026, 12, 8, 9, 0, 0), loading: false, now));
    }

    [AvaloniaFact]
    public async Task The_updated_note_is_hidden_until_the_page_has_loaded()
    {
        var loading = new LoadState();
        var note = new UpdatedNote { State = loading };
        var window = TestWindows.Show(note, 400, 200);
        Assert.False(note.IsVisible);

        await loading.Run("units", () => 1, _ => { });
        Dispatcher.UIThread.RunJobs();

        Assert.True(note.IsVisible);
        Assert.Equal("Updated just now", note.Text);
        Assert.Contains("Caption", note.Classes);
        window.Close();
    }

    [AvaloniaFact]
    public void A_banner_takes_no_room_until_it_has_words_and_then_shows_its_tone_and_one_action()
    {
        var pressed = 0;
        var banner = new Banner { Tone = "Warn", ActionText = "Show them", ActionCommand = new RelayCommand(() => pressed++) };
        var window = TestWindows.Show(new StackPanel { Children = { banner } }, 800, 400);
        var surface = Part<Border>(banner, "PART_Surface");

        Assert.False(surface.IsVisible);
        Assert.Equal(0, banner.DesiredSize.Height);

        banner.Text = "3 saved barriers need a lead-equivalent review.";
        Dispatcher.UIThread.RunJobs();

        Assert.True(surface.IsVisible);
        Assert.Equal(banner.Text, Part<TextBlock>(banner, "PART_Text").Text);
        Assert.Equal(LucideIconKind.TriangleExclamationPoint, Part<LucideIcon>(banner, "PART_Icon").Kind);
        var action = Part<Button>(banner, "PART_Action");
        Assert.True(action.IsVisible);
        action.Command!.Execute(action.CommandParameter);   // the button runs the banner's command
        Assert.Equal(1, pressed);

        banner.Tone = "Bad";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(LucideIconKind.CircleExclamationPoint, Part<LucideIcon>(banner, "PART_Icon").Kind);
        banner.Tone = "nonsense";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(LucideIconKind.Info, Part<LucideIcon>(banner, "PART_Icon").Kind);

        banner.ActionText = null;
        Dispatcher.UIThread.RunJobs();
        Assert.False(action.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_load_error_banner_is_a_warn_banner_with_retry()
    {
        var loading = new LoadState();
        var view = new LoadErrorBanner { DataContext = loading };
        var window = TestWindows.Show(new StackPanel { Children = { view } }, 800, 400);
        var banner = view.GetVisualDescendants().OfType<Banner>().Single();
        Assert.False(Part<Border>(banner, "PART_Surface").IsVisible);

        var fail = true;
        await loading.Run("units", () => fail ? throw new InvalidOperationException("locked") : 1, _ => { });
        Dispatcher.UIThread.RunJobs();

        Assert.True(Part<Border>(banner, "PART_Surface").IsVisible);
        Assert.Equal(Banner.Warn, Banner.ToneOf(banner.Tone));
        Assert.Equal(loading.Error, Part<TextBlock>(banner, "PART_Text").Text);
        Assert.Equal("Retry", Part<Button>(banner, "PART_Action").Content);

        fail = false;
        var retry = Part<Button>(banner, "PART_Action");
        retry.Command!.Execute(retry.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.False(loading.HasError);
        Assert.False(Part<Border>(banner, "PART_Surface").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void A_skeleton_stands_in_for_its_content_until_it_is_known()
    {
        var number = new TextBlock { Text = "0" };
        var skeleton = new Skeleton { IsActive = true, Content = number };
        var window = TestWindows.Show(skeleton, 400, 200);

        Assert.False(OnScreen(number));   // never 0 before the number is known
        var bars = skeleton.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "SkeletonBar").ToList();
        var bar = Assert.Single(bars);
        Assert.Equal(HorizontalAlignment.Left, bar.HorizontalAlignment);   // a value's bar is short

        skeleton.Rows = 4;
        Dispatcher.UIThread.RunJobs();
        bars = skeleton.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "SkeletonBar").ToList();
        Assert.Equal(4, bars.Count);
        Assert.All(bars, b => Assert.Equal(HorizontalAlignment.Stretch, b.HorizontalAlignment));

        number.Text = "12";
        skeleton.IsActive = false;
        Dispatcher.UIThread.RunJobs();
        Assert.True(OnScreen(number));
        Assert.False(Part<ItemsControl>(skeleton, "PART_Bars").IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void An_empty_state_names_the_one_next_step()
    {
        var added = 0;
        var empty = new EmptyState
        {
            Icon = LucideIconKind.Monitor,
            Title = "No units yet",
            ActionText = "Add unit",
            ActionCommand = new RelayCommand(() => added++)
        };
        var window = TestWindows.Show(empty, 600, 400);

        Assert.Equal("No units yet", Part<TextBlock>(empty, "PART_Title").Text);
        Assert.False(Part<TextBlock>(empty, "PART_Hint").IsVisible);
        Assert.Equal(LucideIconKind.Monitor, Part<LucideIcon>(empty, "PART_Icon").Kind);
        var action = Part<Button>(empty, "PART_Action");
        Assert.Contains("Secondary", action.Classes);   // the page's one primary stays the only one
        action.Command!.Execute(action.CommandParameter);
        Assert.Equal(1, added);

        empty.Hint = "Add the site's first unit to plan its tests.";
        empty.ActionText = null;
        Dispatcher.UIThread.RunJobs();
        Assert.True(Part<TextBlock>(empty, "PART_Hint").IsVisible);
        Assert.False(action.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void Dosimetry_says_how_fresh_its_reports_are()
    {
        using var db = TestDatabase.Create();
        try
        {
            db.AddSiteAndUnit();
            GlobalConfig.currentUser = new User { UserId = 96, Username = "phys.fresh", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
            var page = new DosimetryViewModel();
            var window = TestWindows.Show(new DosimetryView { DataContext = page }, 1600, 900);

            var note = window.GetVisualDescendants().OfType<UpdatedNote>().Single(n => n.Name == "DosimetryUpdatedNote");
            Assert.True(note.IsVisible);
            Assert.Equal("Updated just now", note.Text);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
