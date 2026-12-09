using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The header's Views menu (saved views): the signed-in account's named filter sets of the page on screen, Save view… to add
/// the page's filters under a name, and a click on a name to put them back. Shown only for a page that is
/// <see cref="IListViewPage"/>. The shell (or a page window) attaches the page it shows; no reference to the shell (D52).
/// </summary>
public sealed partial class SavedViewsViewModel : ViewModelBase
{
    private IListViewPage? _page;

    /// <summary>The saved views of the attached page, in name order.</summary>
    public BulkObservableCollection<SavedViewRow> Views { get; } = new();

    /// <summary>The name typed for Save view.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(SaveViewCommand))]
    private string _newName = string.Empty;

    /// <summary>The attached page keeps filters and someone is signed in: the Views menu shows.</summary>
    [ObservableProperty] private bool _isAvailable;

    public bool HasViews => Views.Count > 0;

    /// <summary>Shows the saved views of <paramref name="page"/> (null, or a page without filters, hides the menu).</summary>
    public void Attach(object? page)
    {
        _page = page as IListViewPage;
        NewName = string.Empty;
        Refresh();
    }

    /// <summary>Reads the names again (also when the menu opens, so a view saved in another window shows).</summary>
    public void Refresh()
    {
        IsAvailable = _page is not null && ListViewMemory.Store is not null && ListViewMemory.UserId is not null;
        var names = IsAvailable ? ListViewMemory.Store!.ViewNames(ListViewMemory.UserId!.Value, _page!.ListViewKey) : Enumerable.Empty<string>();
        Views.ReplaceAll(names.Select(n => new SavedViewRow(n, ApplyViewCommand, DeleteViewCommand)));
        OnPropertyChanged(nameof(HasViews));
    }

    private bool CanSaveView() => ListViewStore.CleanName(NewName) is not null;

    /// <summary>Save view: the page's filters now under the typed name (a view of the same name is replaced).</summary>
    [RelayCommand(CanExecute = nameof(CanSaveView))]
    private void SaveView()
    {
        if (_page is null || ListViewMemory.Store is not { } store || ListViewMemory.UserId is not { } userId) return;
        if (ListViewStore.CleanName(NewName) is not { } name) return;
        if (store.SaveView(userId, _page.ListViewKey, name, _page.CaptureListView())) NewName = string.Empty;
        Refresh();
    }

    /// <summary>Puts a saved view's filters back on the page.</summary>
    [RelayCommand]
    private void ApplyView(string? name)
    {
        if (name is null || _page is null || ListViewMemory.Store is not { } store || ListViewMemory.UserId is not { } userId) return;
        if (store.LoadView(userId, _page.ListViewKey, name) is { } state) _page.ApplyListView(state);
    }

    [RelayCommand]
    private void DeleteView(string? name)
    {
        if (name is null || _page is null || ListViewMemory.Store is not { } store || ListViewMemory.UserId is not { } userId) return;
        store.DeleteView(userId, _page.ListViewKey, name);
        Refresh();
    }
}

/// <summary>One saved view in the Views menu: its name, and Apply and Delete for it (the name is the command parameter).</summary>
public sealed record SavedViewRow(string Name, IRelayCommand<string?> Apply, IRelayCommand<string?> Delete);
