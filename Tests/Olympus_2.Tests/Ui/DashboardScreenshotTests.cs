using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>
/// UI check (AGENTS §5) of the whole Dashboard and Boards pages, not only the first screen: the window is as wide as the
/// usual sizes (narrow 1700, laptop 2133, ultrawide 3440) and tall enough to show every panel without scrolling, with
/// demonstration data and a few calendar tasks. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped
/// otherwise).
/// </summary>
public sealed class DashboardScreenshotTests
{
    private static readonly (string Name, double Width, double Height)[] Sizes =
        [("narrow", 1700, 2300), ("laptop", 2133, 2300), ("wide", 3440, 1900)];

    [AvaloniaFact]
    public void Full_height_screenshots_of_the_Dashboard_and_Boards()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        DemoDataService.Add(DateTime.Today.AddDays(-10), includeImages: false);
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        foreach (var (name, day) in new[] { ("Survey CT room 2", 0), ("Site visit: Cedar Ridge", 1), ("Order toner", 1), ("Retest mammography", 4), ("Annual QC review", 9) })
            CalendarTaskRepository.SaveTask(new CalendarTask
            {
                Name = name, StartAt = DateTime.Today.AddDays(day), EndAt = DateTime.Today.AddDays(day + 1),
                AssignedUserId = admin.UserId!.Value
            }, [], [], admin);
        var failures = new List<string>();
        try
        {
            foreach (var (page, command) in new[] { ("Dashboard", "GoToDashboardCommand"), ("Boards", "GoToBoardsCommand") })
            foreach (var (size, width, height) in Sizes)
            {
                try
                {
                    var home = new HomeViewModel(new PageFactory(p => p switch
                    {
                        ApplicationPageNames.Dashboard => new DashboardViewModel(),
                        ApplicationPageNames.Boards => new Olympus_2.ViewModels.Boards.BoardsViewModel(),
                        _ => new PageViewModel { PageName = p },
                    }));
                    var window = new Window { Width = width, Height = height, Content = new HomeView { DataContext = home } };
                    window.Show();
                    Settle();
                    ((System.Windows.Input.ICommand)typeof(HomeViewModel).GetProperty(command)!.GetValue(home)!).Execute(null);
                    Settle();
                    using var frame = window.CaptureRenderedFrame();
                    frame!.Save(Path.Combine(folder, $"{page}-full-{size}.png"), new PngBitmapEncoderOptions());
                    if (home.CurrentView is Olympus_2.ViewModels.Boards.BoardsViewModel boards)
                    {
                        boards.IsMonthView = true;   // the planning lane as a month calendar
                        Settle();
                        using var month = window.CaptureRenderedFrame();
                        month!.Save(Path.Combine(folder, $"{page}-month-{size}.png"), new PngBitmapEncoderOptions());
                        boards.IsMonthView = false;
                    }
                    window.Close();
                    (home.CurrentView as IDisposable)?.Dispose();
                }
                catch (Exception e)
                {
                    failures.Add($"{page} {size}: {e.GetType().Name}: {e.Message}");
                }
            }
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static void Settle()
    {
        for (var i = 0; i < 15; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }
}
