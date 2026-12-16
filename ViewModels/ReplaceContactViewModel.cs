using Olympus_2.Data;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One place of the preview, ticked to be changed.</summary>
public sealed partial class ContactPlaceRow(ContactPlace place, Action changed) : ObservableObject
{
    public ContactPlace Place { get; } = place;
    public string Title => Place.Title;
    public string Detail => Place.Detail;
    public bool HasDetail => Detail.Length > 0;

    [ObservableProperty] private bool _isSelected = true;

    partial void OnIsSelectedChanged(bool value) => changed();
}

/// <summary>
/// Replace Contact… (Q73): who takes over, and every place that changes, each with a tick. The work is
/// <see cref="ContactReplacement"/>.
/// </summary>
public sealed partial class ReplaceContactViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly User _user;
    private readonly ExportScheduleStore? _store;

    public ReplaceContactViewModel(DialogManager dialog, ContactPerson old, User user, ExportScheduleStore? store = null)
    {
        _dialog = dialog;
        _user = user;
        _store = store;
        Old = old;
        People = ContactReplacement.People(old);
        var places = ContactReplacement.Places(old, user.UserId ?? 0, store);
        Summary = ContactReplacement.Summary(old, places);
        Places = places.Select(p => new ContactPlaceRow(p, Refresh)).ToList();
    }

    public ContactPerson Old { get; }

    public string DialogTitle => $"Replace {Old.Name}";

    public string Subtitle => "For a contact who left or changed job. Each site keeps the role, the notices and the primary mark.";

    public string Summary { get; }

    /// <summary>People who are a contact already; choosing one fills in the boxes.</summary>
    public IReadOnlyList<ContactPerson> People { get; }

    public bool HasPeople => People.Count > 0;

    public IReadOnlyList<ContactPlaceRow> Places { get; }

    [ObservableProperty] private ContactPerson? _person;
    [ObservableProperty] private string? _name;
    [ObservableProperty] private string? _email;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _validationMessage;

    partial void OnPersonChanged(ContactPerson? value)
    {
        if (value is null) return;
        (Name, Email, Phone) = (value.Name, value.Email, value.Phone);
    }

    partial void OnNameChanged(string? value) => Refresh();
    partial void OnEmailChanged(string? value) => Refresh();

    private List<ContactPlace> Chosen => Places.Where(p => p.IsSelected).Select(p => p.Place).ToList();

    private ContactPerson Next => new(Name?.Trim() ?? string.Empty, Email, Phone);

    public string PrimaryText => Chosen.Sum(p => p.Count) is var count && count > 0 ? $"Replace in {count.Plural("place")}" : "Replace";

    /// <summary>What happens to conversations, when the contact is on one.</summary>
    public string? ConversationNote => Chosen.Any(p => p.OpenConversations > 0)
        ? $"Open conversations go on with the new contact. Messages already sent stay as they are, and an emailed reply from {Old.Name} waits for staff to look at it."
        : null;

    public string? TrustNote => ContactReplacement.TrustNote(_user, Next, Chosen);

    /// <summary>What this dialog cannot change: lists of other accounts, and a client account of the person.</summary>
    public string OthersNote => "Export schedules and waiting emails of other accounts, and a client account of this person, do not change here.";

    /// <summary>"J. Rivera replaced by Sam Ortiz in 9 places", after the replacement.</summary>
    public string? ResultText { get; private set; }

    private void Refresh()
    {
        ValidationMessage = null;
        OnPropertyChanged(nameof(PrimaryText));
        OnPropertyChanged(nameof(ConversationNote));
        OnPropertyChanged(nameof(TrustNote));
    }

    [RelayCommand]
    private void Replace()
    {
        var places = Chosen;
        ValidationMessage = ContactReplacement.Problem(Old, Next, places);
        if (ValidationMessage is not null) return;
        ValidationMessage = Attempt(() => ContactReplacement.Replace(Old, Next, places, _user.UserId ?? 0, _store), "Could not replace the contact.");
        if (ValidationMessage is not null) return;
        ResultText = $"{Old.Name} replaced by {Next.Name} in {places.Sum(p => p.Count).Plural("place")}";
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the dialog for a contact; <paramref name="done"/> gets the line to show after it changed.</summary>
    public static void Open(DialogManager dialog, ContactPerson old, Action<string> done)
    {
        if (GlobalConfig.currentUser is not { } user) return;
        UnitTabDialogs.Ensure<Views.ReplaceContactView, ReplaceContactViewModel>(dialog);
        var model = new ReplaceContactViewModel(dialog, old, user);
        dialog.CreateDialog(model).Dismissible().WithSuccessCallback(_ => done(model.ResultText ?? "Contact replaced")).Show();
    }
}
