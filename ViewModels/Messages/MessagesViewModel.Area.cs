using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;

namespace Olympus_2.ViewModels.Messages;

/// <summary>What a conversation is about: one modality, or the whole site (null).</summary>
public sealed record ConversationAreaChoice(string? Modality)
{
    public static readonly ConversationAreaChoice WholeSite = new((string?)null);

    public override string ToString() => Modality ?? "The whole site";
}

/// <summary>
/// What a message is about (Q77, staff only). A contact limited to some modalities gets a conversation only when staff say it is about one of them
/// (or it names one of its units), so a message for the whole site stays with the contacts who see every unit.
/// </summary>
public sealed partial class MessagesViewModel
{
    public static IReadOnlyList<ConversationAreaChoice> AreaChoices { get; } =
        [ConversationAreaChoice.WholeSite, .. ModalityNames.All.Select(m => new ConversationAreaChoice(m))];

    public const string AreaHint = "Contacts limited to other modalities don't get this conversation.";

    /// <summary>What the new message is about.</summary>
    [ObservableProperty] private ConversationAreaChoice _newArea = ConversationAreaChoice.WholeSite;

    /// <summary>A free message of the site: a request or a follow-up takes the modality of its unit.</summary>
    public bool ShowsArea => IsStaff && Selected?.Entry.Conversation is { IsRequest: false, IsFollowUp: false };

    /// <summary>What the open conversation is about; a pick changes it at once.</summary>
    public ConversationAreaChoice SelectedArea
    {
        get => AreaChoices.FirstOrDefault(c => c.Modality == Selected?.Entry.Conversation?.Modality) ?? ConversationAreaChoice.WholeSite;
        set
        {
            if (!ShowsArea || value is null || value == SelectedArea || Selected?.Entry.Conversation is not { } conversation || GlobalConfig.currentUser is not { } me) return;
            if (Try("About", () => Conversations.SetModality(conversation.Id, value.Modality, me), "Saved. The site's contacts get the change at the next sync.")) Reload();
            else NotifyArea();
        }
    }

    private void NotifyArea()
    {
        OnPropertyChanged(nameof(ShowsArea));
        OnPropertyChanged(nameof(SelectedArea));
    }
}
