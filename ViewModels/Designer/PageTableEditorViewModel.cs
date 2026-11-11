using System.Collections.ObjectModel;
using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.ViewModels;
public partial class PageTableEditorViewModel : ViewModelBase
{
    public ObservableCollection<PageColumnEditorViewModel> Columns { get; } = new();
    public ObservableCollection<string> RowLabels { get; } = new();
    public int Start { get; set; } = 3;
    public int MaxRows { get; set; } = 50;
    public PageImport? ImportMapping { get; set; }
}
