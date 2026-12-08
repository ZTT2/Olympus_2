using CommunityToolkit.Mvvm.Input;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>The Protocols tab: the Annual Protocol Review dialog.</summary>
public sealed partial class UnitProtocolsViewModel
{
    /// <summary>The Annual Review button: a CT or MR unit's own protocols, for staff only (annual reviews don't sync to client accounts).</summary>
    public bool CanOpenAnnualReview => UnitSelected && KeepsProtocols && !IsReadOnly;

    partial void OnUnitSelectedChanged(bool value) => OnPropertyChanged(nameof(CanOpenAnnualReview));

    partial void OnKindChanged(Models.ClinicalProtocolKind? value) => OnPropertyChanged(nameof(CanOpenAnnualReview));

    /// <summary>Opens the Annual Protocol Review of the unit; the tab reloads when a review was recorded.</summary>
    [RelayCommand]
    private void OpenAnnualReview()
    {
        if (!CanOpenAnnualReview || Kind is not { } kind || Unit is not { id: not null } unit) return;
        AnnualProtocolReviewViewModel? review = null;
        if (!Try("Protocols", () => review = new AnnualProtocolReviewViewModel(Dialog, unit, kind, CanEdit, _today), null,
                "Could not open the annual protocol review.") || review is null) return;
        Dialog.CreateDialog(review)
            .Dismissible()
            .WithSuccessCallback(_ => Reload())
            .Show();
    }
}
