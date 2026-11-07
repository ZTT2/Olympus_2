using Avalonia;
using Avalonia.Media;
using System;

namespace Olympus_2;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect() // Win32 on Windows, Avalonia.Native on macOS, X11 on Linux
#if DEBUG
            .WithDeveloperTools()
#endif
            // Ship and use the bundled Inter font everywhere so text metrics are identical on
            // Windows (Segoe UI), macOS (SF Pro) and Ubuntu (Ubuntu/DejaVu) instead of falling
            // back to each OS's system font.
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
            .LogToTrace();
}
