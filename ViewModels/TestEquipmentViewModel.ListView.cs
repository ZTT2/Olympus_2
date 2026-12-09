using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the filter bar's search, chips and view.</summary>
public partial class TestEquipmentViewModel : IListViewPage
{
    public string ListViewKey => "TestEquipment";

    public ListViewState CaptureListView() => Filters.CaptureInto(new ListViewState());

    public void ApplyListView(ListViewState state) => Filters.ApplyFrom(state);
}
