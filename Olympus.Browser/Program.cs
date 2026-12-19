using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;

[assembly: SupportedOSPlatform("browser")]

namespace Olympus.Browser;

internal static class Program
{
    /// <param name="args">The page's own address (<c>wwwroot/main.js</c>): it names the sync service (<see cref="Services.ServiceAddress"/>).</param>
    private static Task Main(string[] args)
    {
        App.PageAddress = args.Length > 0 ? args[^1] : null;
        App.Started = shell =>
        {
            Olympus.Browser.ViewModels.RoomSensors.Current = new BrowserRoomSensors();
            _ = BrowserHistory.ConnectAsync(shell);
            _ = BrowserSignIn.ConnectAsync(shell);
        };
        return AppBuilder.Configure<App>()
            .WithOlympusFonts()
            .StartBrowserAppAsync("out", new BrowserPlatformOptions
            {
                // WebGL2 first, then WebGL1; Software2D keeps the page working where the GPU is blocked.
                RenderingMode = [BrowserRenderingMode.WebGL2, BrowserRenderingMode.WebGL1, BrowserRenderingMode.Software2D],
            });
    }
}
