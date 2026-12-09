namespace Olympus_2.ViewModels;

/// <summary>
/// The verification editor in the shared editor frame (SHD-03, standards S11; Controls/EditorFrame.cs), like the design
/// editor: Back with the path (Shielding · design), the title with the result pill (SHD-04 words: Pass, Fail, Inconclusive,
/// Incomplete, or "No result yet"), and the save-state line: "Unsaved changes" while there are some, otherwise the record's
/// status ("Not saved yet", Draft, Complete, "Signed by ..."). Back and Esc run <see cref="CloseCommand"/>, which asks
/// itself before discarding changes, so the frame's own discard question is not used.
/// </summary>
public partial class ShieldingVerificationEditorViewModel
{
    /// <summary>Back with the path: the page and the design being verified.</summary>
    public string FrameBackText => $"Shielding · {DesignDisplay}";

    /// <summary>The result pill's word.</summary>
    public string FrameStateText => OverallResult ?? "No result yet";

    /// <summary>The result pill's tone: Pass ok, Fail bad, Inconclusive and Incomplete warn, none neutral.</summary>
    public string FrameStateTone => ShieldingPills.ResultTone(OverallResult);

    /// <summary>The save-state line.</summary>
    public string FrameSaveState => IsDirty && IsEditable ? "Unsaved changes" : StatusText;
}
