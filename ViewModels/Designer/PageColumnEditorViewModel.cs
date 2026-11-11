using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.ViewModels;
public partial class PageColumnEditorViewModel : ViewModelBase
{
    public string Kind { get; set; } = PageColumn.Reading;
    public string Label { get; set; } = string.Empty;
    public string? Unit { get; set; }
    public int? Decimals { get; set; }
    public string? Formula { get; set; }
    public bool StatTick { get; set; }
    public bool IsIdLocked { get; set; }
    public string BaseValueText { get; set; } = string.Empty;
}
