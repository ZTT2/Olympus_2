using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.ViewModels;

// The fill handle of a Data Entry table cell (QOL Q51).
public partial class PageCellViewModel
{
    /// <summary>A cell of a table that can be typed in: it shows the fill handle while it has focus.</summary>
    public bool CanFill => CanEdit && PageKeys.TryParse(Key, out var key) && key.Table is not null;
}
