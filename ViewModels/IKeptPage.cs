namespace Olympus_2.ViewModels;

/// <summary>
/// A page the shell keeps between visits (page lifetime, FND-06 / P1): leaving it and coming back shows the same view model,
/// with its filters, selection and open tab, instead of a new one read from scratch. The shell keeps at most
/// <see cref="KeptPages.DefaultCapacity"/> such pages for the signed-in account (<see cref="KeptPages"/>), forgets them all
/// at sign-in, and disposes a page it lets go of when the page is <see cref="System.IDisposable"/>.
/// </summary>
/// <remarks>
/// Opt in only when the page can read again in place: anything may have changed while it was hidden (another page, a page
/// window, a sync pull), so <see cref="RefreshOnReturn"/> must re-read everything it shows while keeping what the user chose.
/// Pages that hold heavy resources (the DICOM Viewer's frames, the simulation pages) stay out.
/// </remarks>
public interface IKeptPage
{
    /// <summary>
    /// Called by the shell each time the kept page is shown again (and when its sidebar entry is chosen while it is on
    /// screen): re-read the data, keep the filters, selection and tab. Must not throw (use <c>Loading.Run</c>); a tab
    /// that has not been opened yet stays unread (<see cref="LazyTabs.RefreshAsync"/>).
    /// </summary>
    void RefreshOnReturn();
}
