using System;
using Olympus_2.Data;
using Olympus_2.ViewModels;

namespace Olympus_2.Factories;

public class PageFactory(Func<ApplicationPageNames, PageViewModel> factory)
{
    public PageViewModel GetPageViewModel(ApplicationPageNames pageName) => factory.Invoke(pageName);
}