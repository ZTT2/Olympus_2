using System.Collections.ObjectModel;
namespace Olympus_2.ViewModels;
public partial class InputPagesCardViewModel : ViewModelBase
{
    public IPageScope? Scope { get; set; }
    public ObservableCollection<ScopedPage> Pages { get; } = new();
    public ScopedPage? SelectedPage { get; set; }
    public PageEditorViewModel? Editor { get; set; }
}
