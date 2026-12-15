using System;
using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Olympus.Browser.ViewModels;

namespace Olympus.Browser;

/// <summary>Connects the browser's Back button to the shell's (<c>wwwroot/history.js</c>), so Back on a phone does not leave the app.</summary>
internal static partial class BrowserHistory
{
    private const string Module = "olympus-history";

    public static async Task ConnectAsync(ShellViewModel shell)
    {
        await JSHost.ImportAsync(Module, "../history.js");   // from the _framework folder
        Listen(() => shell.GoBack());
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.BackDepth)) SetDepth(shell.BackDepth);
        };
        SetDepth(shell.BackDepth);
    }

    [JSImport("listen", Module)]
    private static partial void Listen([JSMarshalAs<JSType.Function>] Action back);

    [JSImport("setDepth", Module)]
    private static partial void SetDepth(int depth);
}
