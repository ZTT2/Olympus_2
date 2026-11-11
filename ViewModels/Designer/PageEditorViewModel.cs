using System.Collections.ObjectModel;
using Olympus_2.Models.Testing.Suites;
namespace Olympus_2.ViewModels;
public partial class PageEditorViewModel : ViewModelBase
{
    public SuitePage Page { get; } = new();
    public ObservableCollection<PageTableEditorViewModel> Tables { get; } = new();
    public ObservableCollection<PageCellEditorViewModel> Cells { get; } = new();
    public InputPageViewModel? Preview { get; set; }
    public bool IsReadOnly { get; set; }
}
