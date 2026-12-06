using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Scanner;
using Olympus_2.Views.Scanner;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Screenshots of the Scanner page and console (D258) for the UI review. Set OLYMPUS_UI_SHOTS to an output folder.</summary>
public class ScannerScreenshotTests
{
    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public async Task Screenshots_of_the_scanner(string themeName)
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        using var db = TestDatabase.Create();
        var theme = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        void Save(Window w, string name)
        {
            for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
            using var frame = w.CaptureRenderedFrame();
            frame!.Save(Path.Combine(folder, $"scanner-{name}-{themeName}.png"), new PngBitmapEncoderOptions());
        }

        using var page = new ScannerTabViewModel();
        var pageWindow = new Window { Width = 1536, Height = 864, RequestedThemeVariant = theme, Content = new ScannerTabView { DataContext = page } };
        pageWindow.Show();
        Save(pageWindow, "page");
        pageWindow.Close();

        // The real whole-body phantom from the resources folder (OLYMPUS_PHANTOMS overrides), never a download.
        var phantoms = new Olympus_2.Services.SimRad.SimRadVoxelPhantoms(Environment.GetEnvironmentVariable("OLYMPUS_PHANTOMS")
            ?? @"D:\Olympus\Olympus2_DataResources\RealAnatomy\phantoms");
        var c = new ScannerConsoleViewModel(page.Worklist[1], phantom: _ => phantoms.TryLoad(Olympus_2.Services.SimRad.SimRadVoxelPhantoms.Person));
        c.ToggleLasersCommand.Execute(null);
        c.AutoCentreCommand.Execute(null);
        for (var i = 0; i < 400 && c.LaserOnText != "chest"; i++) c.NudgeCommand.Execute("In");
        c.ZeroCommand.Execute(null);
        var console = new ScannerConsoleWindow { DataContext = c, Width = 1536, Height = 864, RequestedThemeVariant = theme };
        console.Show();
        Save(console, "console-zeroed");
        c.MoveToScanPlaneCommand.Execute(null);
        foreach (var mode in Enum.GetValues<ScannerRoomMode>())
        {
            c.SetRoomModeCommand.Execute(mode);
            if (mode == ScannerRoomMode.Topogram) await c.TakeTopogramCommand.ExecuteAsync(null);
            Save(console, "console-" + mode.ToString().ToLowerInvariant());
        }
        // Tall enough to show every side card: the injector and its timeline, and the dose panel (D263, D265).
        console.Height = 2000;
        Save(console, "console-cards");
        console.Close();
    }
}
