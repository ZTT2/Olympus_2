using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the filter and Show retired.</summary>
public partial class TestEquipmentViewModel : IListViewPage
{
    public string ListViewKey => "TestEquipment";

    public ListViewState CaptureListView() => new ListViewState()
        .With("Filter", FilterText)
        .With("ShowRetired", ShowRetired);

    public void ApplyListView(ListViewState state)
    {
        if (state.Flag("ShowRetired") is { } showRetired) ShowRetired = showRetired;
        if (state.Text("Filter") is { } filter) FilterText = filter;
    }
}
