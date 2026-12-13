using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;

[assembly: SupportedOSPlatform("browser")]

namespace Olympus.Browser.Spike;

internal sealed partial class Program
{
    private static Task Main(string[] args) => BuildAvaloniaApp()
        .WithInterFont()
        .StartBrowserAppAsync("out", new BrowserPlatformOptions
        {
            // WebGL2 first, then WebGL1; Software2D keeps the page working where the GPU is blocked.
            RenderingMode = [BrowserRenderingMode.WebGL2, BrowserRenderingMode.WebGL1, BrowserRenderingMode.Software2D],
        });

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>();
}
