using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services.SimRad;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// UI check (AGENTS §5) of the real-anatomy phantoms on the Phantoms tab (D259), the whole-body woman selected, in both themes.
/// Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise, and when the phantom file isn't on this computer).
/// </summary>
public sealed class RealPhantomsScreenshotTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public async Task Screenshot_of_the_real_phantoms_on_the_Phantoms_tab(string themeName)
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        using var db = TestDatabase.Create();
        // The phantom files of this computer's data folder, copied into the test's own (read only from there)
        var source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Olympus", "Olympus2", "RealAnatomy", "phantoms");
        var target = Path.Combine(GlobalConfig.appFolder, "RealAnatomy", "phantoms");
        Directory.CreateDirectory(target);
        foreach (var real in SimRadVoxelPhantoms.RealPhantoms)
            if (File.Exists(Path.Combine(source, real.File.FileName)))
                File.Copy(Path.Combine(source, real.File.FileName), Path.Combine(target, real.File.FileName), overwrite: true);
        GlobalConfig.currentUser = Pat;
        try
        {
            using var tab = new PhantomsTabViewModel();
            var row = tab.Phantoms.Single(r => r.IsReal && r.Real!.File == SimRadVoxelPhantoms.Person);
            if (!row.RealPresent) Assert.Skip("The whole-body phantom isn't on this computer.");
            var window = new Window
            {
                Width = 1456, Height = 819, Content = new PhantomsTabView { DataContext = tab },
                RequestedThemeVariant = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light,
            };
            window.Show();
            tab.SelectedPhantom = row;
            for (var i = 0; i < 600 && !(tab.ThumbnailsTask.IsCompleted && tab.PreviewTask.IsCompleted); i++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
            await tab.PreviewTask;
            for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame!.Save(Path.Combine(folder, $"real-phantoms-{themeName}.png"), new PngBitmapEncoderOptions());
            window.Close();

            // New Study: the real phantoms are choices too, the whole-body woman selected
            using var study = new NewStudyViewModel(null);
            study.SelectedPhantom = study.Phantoms.Single(p => p.Name == row.Name);
            var studyWindow = new Window
            {
                Width = 1456, Height = 819, Content = new NewStudyView { DataContext = study },
                RequestedThemeVariant = window.RequestedThemeVariant,
            };
            studyWindow.Show();
            for (var i = 0; i < 600 && !study.ThumbnailsTask.IsCompleted; i++)
            {
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
            for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
            using var studyFrame = studyWindow.CaptureRenderedFrame();
            Assert.NotNull(studyFrame);
            studyFrame!.Save(Path.Combine(folder, $"real-phantoms-new-study-{themeName}.png"), new PngBitmapEncoderOptions());
            studyWindow.Close();
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
