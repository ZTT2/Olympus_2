using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

// Sort Photos on the visit (Q19): from the Finish step, or photos dropped on the survey at any time.
public sealed partial class SiteSurveyViewModel
{
    [RelayCommand]
    private void SortPhotos() => OpenSortPhotos(null);

    /// <summary>Opens Sort Photos, with the photos at <paramref name="paths"/> when they were dropped on the survey.</summary>
    internal void OpenSortPhotos(IReadOnlyList<string>? paths)
    {
        if (!CanEdit) return;
        Editor?.PrepareForPhotoSorting();
        Message = Attempt(() => SortPhotosViewModel.Open(InnerDialog, Site, Day, () =>
        {
            Editor?.ShowFiledPhotos();
            Refresh();
        }, paths), "The tests of this visit could not be read.");
    }
}
