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
        try
        {
            await Import();
            return await ArSupported();
        }
        catch (JSException)
        {
            return false;
        }
    }

    public Task<string> RequestHeadingAsync(Action<double> heading)
    {
        // Straight into JavaScript while the tap is still being handled (iOS asks for permission only then); the module is loaded when the page opens.
        Task<string> asked;
        try
        {
            asked = _imported is { IsCompletedSuccessfully: true } ? RequestHeading(heading) : ImportThenRequest(heading);
        }
        catch (JSException)
        {
            return Task.FromResult(CompassStates.None);
        }

        return Settle(asked);
    }

    private static async Task<string> Settle(Task<string> asked)
    {
        try
        {
            return await asked;
        }
        catch (JSException)
        {
            return CompassStates.None;
        }
    }

    private static async Task<string> ImportThenRequest(Action<double> heading)
    {
        await Import();
        return await RequestHeading(heading);
    }

    public void StopHeading()
    {
        try
        {
            if (_imported is { IsCompletedSuccessfully: true }) Stop();
        }
        catch (JSException)
        {
        }
    }

    [JSImport("arSupported", Module)]
    private static partial Task<bool> ArSupported();

    [JSImport("requestHeading", Module)]
    private static partial Task<string> RequestHeading([JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> heading);

    [JSImport("stopHeading", Module)]
    private static partial void Stop();
}
