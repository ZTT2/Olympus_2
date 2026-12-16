using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>Remembered filters and saved views (<see cref="ListViewMemory"/>): the tree's filter, modality, status and Show retired.</summary>
public sealed partial class SiteWorkspaceViewModel : IListViewPage
{
    public string ListViewKey => "SiteWorkspace";

    public ListViewState CaptureListView() => new ListViewState()
        .With("Filter", FilterText)
        .With("Modality", ModalityFilter)
        .With("Status", StatusFilter)
        .With("Tag", TagChoice)
        .With(SiteGroupFilter.Key, GroupChoice.Key)
        .With("ShowRetired", ShowRetired);

    public void ApplyListView(ListViewState state)
    {
        if (state.Text("Filter") is { } filter) FilterText = filter;
        // A modality no unit has any more, or a status this version does not offer, leaves that drop-down as it is.
        if (state.Text("Modality") is { } modality && ModalityOptions.Contains(modality)) ModalityFilter = modality;
        if (state.Text("Status") is { } status && StatusOptions.Contains(status)) StatusFilter = status;
        if (state.Text("Tag") is { } tag && TagOptions.Contains(tag)) TagChoice = tag;
        if (state.Text(SiteGroupFilter.Key) is { } group) GroupChoice.Key = group;
        if (state.Flag("ShowRetired") is { } showRetired) ShowRetired = showRetired;
    }
}
