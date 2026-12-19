using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Olympus.Browser.ViewModels;

namespace Olympus.Browser;

/// <summary>The Room View's sensors in the browser (<c>wwwroot/room.js</c>): WebXR's immersive-ar check and the compass (deviceorientation).</summary>
internal sealed partial class BrowserRoomSensors : IRoomSensors
{
    private const string Module = "olympus-room";
    private static Task? _imported;

    private static Task Import() => _imported ??= JSHost.ImportAsync(Module, "../room.js");

    public async Task<bool> ArSupportedAsync()
    {
        await Import();
        return await ArSupported();
    }

    public async Task<bool> StartHeadingAsync(Action<double> heading)
    {
        await Import();
        return await StartHeading(heading);
    }

    [JSImport("arSupported", Module)]
    private static partial Task<bool> ArSupported();

    [JSImport("startHeading", Module)]
    private static partial Task<bool> StartHeading([JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> heading);
}
