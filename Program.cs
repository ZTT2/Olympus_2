using Avalonia;
using System;

namespace Olympus_2;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // In-app updates (D340): first of all, so the installer's and updater's hooks run and exit before any start-up
        // work. On a normal start it returns at once; on a dev build it does nothing.
        Velopack.VelopackApp.Build().Run();
        // The release smoke test (B3.14): a data folder of its own, before anything reads one.
        if (Olympus_2.Services.ReleaseSmoke.FolderFrom(args) is { } smokeFolder) Olympus_2.Services.ReleaseSmoke.Prepare(smokeFolder);
        // Q86: one Olympus at a time, and the chosen practice's data folder, before anything reads a file.
        if (!Olympus_2.Services.AppStart.Begin(args)) return;
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception e)
        {
            // Anything that escapes Avalonia ends up here: keep a record of it before the process ends.
            Olympus_2.Services.LogService.Error("Fatal error: Olympus closed", e);
            Olympus_2.Services.CrashHandler.TrySaveDraft();
            throw;
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect() // Win32 on Windows, Avalonia.Native on macOS, X11 on Linux
#if DEBUG
            .WithDeveloperTools()
#endif
            // Ship and use the bundled IBM Plex Sans (400/500/600) everywhere, falling back to the
            // bundled Inter and then the system font, so text metrics are identical on Windows,
            // macOS and Ubuntu instead of depending on each OS's system font. See AppFonts.
            .WithOlympusFonts()
            .LogToTrace();
}
