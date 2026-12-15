using Olympus_2.Models;

namespace Olympus_2.ViewModels;

// New software or parts seen on the unit's images (Q13): looked for whenever an image series is linked to this test.
public partial class TestSessionEditorViewModel
{
    private PartChangeViewModel? _partNotice;

    public PartChangeViewModel PartNotice
    {
        get
        {
            if (_partNotice is not null) return _partNotice;
            _partNotice = new PartChangeViewModel();
            _partNotice.UnitUpdated += UsePartsOf;
            return _partNotice;
        }
    }

    private void LookForPartChanges()
    {
        if (!IsTrial && HasLinkedSeries) _ = PartNotice.LoadAsync(Unit);
    }

    /// <summary>Update Unit wrote the fields: the unit this dialog holds follows, so a later save of it does not put the old ones back.</summary>
    private void UsePartsOf(Units saved)
    {
        Unit.SoftwareVersion = saved.SoftwareVersion;
        Unit.DetectorSerial = saved.DetectorSerial;
        Unit.TubeSerial = saved.TubeSerial;
    }
}
