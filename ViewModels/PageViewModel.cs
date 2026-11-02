using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

public partial class PageViewModel : ViewModelBase
{
    [ObservableProperty] private ApplicationPageNames _pageName;
}