namespace Olympus_2.ViewModels;

// New software or parts seen on the unit's images (Q13), on the unit's Overview.
public sealed partial class SiteWorkspaceViewModel
{
    private PartChangeViewModel? _partNotice;

    public PartChangeViewModel PartNotice
    {
        get
        {
            if (_partNotice is not null) return _partNotice;
            _partNotice = new PartChangeViewModel();
            _partNotice.UnitUpdated += _ => ReloadRecord();   // the unit's facts and timeline show the new value
            return _partNotice;
        }
    }
}
