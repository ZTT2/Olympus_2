using System;

namespace Olympus_2.ViewModels;

/// <summary>
///     A page that can hold unsaved work (the Shielding page while a design is open in its editor). The shell asks
///     it before it shows another page (sidebar, search, account menu).
/// </summary>
public interface IPageLeaveGuard
{
    /// <summary>
    ///     True when the page can be left at once. False when the page is asking the user about unsaved changes:
    ///     it then runs <paramref name="leave" /> itself if the user saves or discards, and does nothing if they
    ///     choose to stay.
    /// </summary>
    bool TryLeave(Action leave);
}
