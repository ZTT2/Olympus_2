namespace Olympus_2.ViewModels;

/// <summary>
/// The design editor in the shared editor frame (SHD-03, standards S11; Controls/EditorFrame.cs): Back with the path
/// (Shielding · site · unit), the design's name with its status pill (SHD-04 words), and the save-state line, which is the
/// revision line ("Revision 2 · NCRP 147 Radiographic · saved 11/7/2026 3:10 PM"). Back, Esc and leaving the page all run
/// <see cref="CancelCommand"/>, which asks Save, Discard or Cancel itself when there are unsaved changes, so the frame's
/// own discard question is not used (its IsDirty stays off).
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    /// <summary>Back with the path: the page, the site and the unit the design belongs to.</summary>
    public string FrameBackText =>
        $"Shielding · {_site.Name} · {_unit.Modality} {_unit.Make} {_unit.Model}".TrimEnd() +
        (string.IsNullOrWhiteSpace(_unit.Room) ? "" : $" · Room {_unit.Room}");

    /// <summary>The status pill's word: the design's status, or Draft (as on the designs list).</summary>
    public string FrameStateText => ShieldingPills.DesignWord(Status);

    /// <summary>The status pill's tone: Approved ok, In Review info, otherwise neutral.</summary>
    public string FrameStateTone => ShieldingPills.DesignTone(Status);

    // Details tab (SHD-06): only the chosen calculation method's section is created. Each is the content of a
    // ContentControl: the editor itself while its method is chosen, null (nothing built) otherwise.
    public ShieldingDesignEditorViewModel? CtSection => IsCtMethod ? this : null;
    public ShieldingDesignEditorViewModel? OutsideSection => IsOutsideMethod ? this : null;
    public ShieldingDesignEditorViewModel? NmSection => IsNmMethod ? this : null;
    public ShieldingDesignEditorViewModel? RadiographicSection => IsRadiographicMethod ? this : null;
}
