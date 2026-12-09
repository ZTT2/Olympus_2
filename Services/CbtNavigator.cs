using System;
using Avalonia.Threading;

namespace Olympus_2.Services;

/// <summary>
/// Opens the CBT page at a library and section from another page (Sim Rad's Add to CBT toast, SRD-10): the shell
/// (<c>HomeViewModel</c>) sets <see cref="OpenHandler"/>. Until a shell listens a call does nothing. The same pattern as
/// <see cref="BoardsNavigator"/>.
/// </summary>
public static class CbtNavigator
{
    /// <summary>Called on the UI thread with the library and the section (null: the top of the library); set by the shell.</summary>
    public static Action<string, int?>? OpenHandler { get; set; }

    public static void Open(string library, int? sectionId)
    {
        if (Dispatcher.UIThread.CheckAccess()) OpenHandler?.Invoke(library, sectionId);
        else Dispatcher.UIThread.Post(() => OpenHandler?.Invoke(library, sectionId));
    }
}
