using Olympus_2.Services;

namespace Olympus_2.ViewModels;

public partial class ShieldingDesignEditorViewModel
{
    /// <summary>radionuclide-data.json's notice for the nuclear medicine panel (A14-22): the block, the nuclides it now changes, its problems.</summary>
    public string? RadionuclideDataNotice => RadionuclideDataService.Notice;

    /// <summary>The notice shows on the nuclear medicine panel (which itself shows only for the NM method).</summary>
    public bool HasRadionuclideDataNotice => RadionuclideDataNotice is not null;
}
