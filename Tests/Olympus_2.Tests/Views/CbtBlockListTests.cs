using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Views;

namespace Olympus_2.Tests.Views;

/// <summary>CBT-05: the page's block list builds only the blocks near view.</summary>
public class CbtBlockListTests
{
    [AvaloniaFact]
    public void The_block_list_is_virtualised()
    {
        var view = new CbtView();
        var list = view.FindControl<ItemsControl>("BlockList");
        Assert.IsType<VirtualItemsControl>(list);
    }
}
