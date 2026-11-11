using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Olympus_2.ViewModels;

public partial class PageRowViewModel : ViewModelBase
{
    public PageRowViewModel(int position, string label, IReadOnlyList<PageCellViewModel> cells)
    { Position = position; Label = label; Cells = cells; }
    public int Position { get; }
    public string Label { get; }
    public IReadOnlyList<PageCellViewModel> Cells { get; }
    [ObservableProperty] private string _error = string.Empty;
}
