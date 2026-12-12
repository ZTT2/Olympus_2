using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Messages;

namespace Olympus_2.ViewModels.Messages;

/// <summary>One requested document of the open conversation (MSG.04): its state, the sent file, and the actions the account may take.</summary>
public sealed record RequestedDocumentRow(RequestedDocument Item, MessageAttachment? File, bool CanSend, bool CanManage, DateTime Today)
{
    public string Label => Item.Label;
    public string StateText => Item.StateText;

    /// <summary>Sent Ok; past its due day Bad; still needed Warn.</summary>
    public string Tone => Item.IsProvided ? "Ok" : Item.IsLate(Today) ? "Bad" : "Warn";

    public string PillText => Item.IsProvided ? "Sent" : Item.IsLate(Today) ? "Late" : "Needed";

    public bool HasFile => File is not null;
    public bool CanAskAgain => CanManage && Item.IsProvided;
}

/// <summary>
/// Requested documents in the open conversation (MSG.04): staff Request Documents as a checklist with an optional due day; the site
/// sends a file for each with Send File, which ticks it off; staff Ask Again or Remove an item.
/// </summary>
public sealed partial class MessagesViewModel
{
    public IReadOnlyList<RequestedDocumentRow> RequestedDocumentRows { get; private set; } = [];

    public bool HasRequestedDocuments => RequestedDocumentRows.Count > 0;

    /// <summary>"2 of 3 sent".</summary>
    public string RequestedDocumentsSummary => $"{RequestedDocumentRows.Count(r => r.Item.IsProvided)} of {RequestedDocumentRows.Count} sent";

    /// <summary>Staff may ask the site of an open conversation for documents.</summary>
    public bool CanRequestDocuments => IsStaff && Selected?.Entry is { Conversation: not null, CanWrite: true };

    [ObservableProperty] private bool _isRequestingDocuments;
    [ObservableProperty] private string _documentNames = string.Empty;
    [ObservableProperty] private DateTime? _documentsDueDate;

    /// <summary>Reads the open conversation's requested documents (on the UI thread, a small read like the linked task).</summary>
    private void LoadRequestedDocuments()
    {
        var rows = new List<RequestedDocumentRow>();
        if (Selected?.Entry is { } entry && entry.Conversations.Count > 0 && _sources is { } s)
            Attempt(() =>
            {
                var items = RequestedDocuments.ForConversations(entry.Conversations.Select(c => c.Id));
                var files = s.Data.Attachments.ToDictionary(f => f.Id);
                var canSend = entry.CanWrite;
                rows.AddRange(items.Select(i => new RequestedDocumentRow(i, i.AttachmentId is { } a ? files.GetValueOrDefault(a) : null,
                    canSend && !i.IsProvided, IsStaff && entry.CanWrite, _now().Date)));
            });
        RequestedDocumentRows = rows;
        OnPropertyChanged(nameof(RequestedDocumentRows));
        OnPropertyChanged(nameof(HasRequestedDocuments));
        OnPropertyChanged(nameof(RequestedDocumentsSummary));
        OnPropertyChanged(nameof(CanRequestDocuments));
    }

    [RelayCommand]
    private void StartDocumentRequest()
    {
        if (!CanRequestDocuments) return;
        DocumentNames = string.Empty;
        DocumentsDueDate = null;
        IsRequestingDocuments = true;
    }

    [RelayCommand]
    private void CancelDocumentRequest() => IsRequestingDocuments = false;

    /// <summary>Sends the request: one item per line of the names box, and a message that lists them.</summary>
    [RelayCommand]
    private void SendDocumentRequest()
    {
        if (!CanRequestDocuments || Selected?.Entry.Conversation is not { } conversation) return;
        var names = DocumentNames.Split('\n').Select(n => n.Trim()).ToList();
        var due = DocumentsDueDate;
        if (!Try("Request Documents", () => RequestedDocuments.Request(conversation.Id, names, due, _now()),
                "The site sees the list and sends each document here.")) return;
        IsRequestingDocuments = false;
        Reload();
    }

    /// <summary>Asks the view for the one file to send for a requested document; it calls <see cref="ProvideDocument"/>.</summary>
    public event Action<RequestedDocumentRow>? PickDocumentFileRequested;

    [RelayCommand]
    private void SendDocumentFile(RequestedDocumentRow? row)
    {
        if (row is { CanSend: true }) PickDocumentFileRequested?.Invoke(row);
    }

    /// <summary>Sends the picked file for a requested document (a message with the file in this conversation).</summary>
    public void ProvideDocument(RequestedDocumentRow row, AttachmentFile file)
    {
        if (!row.CanSend) return;
        if (file.Data.Length == 0)
        {
            NotifyUser("Send File", $"{file.FileName} is empty.", success: false);
            return;
        }
        if (Try("Send File", () => RequestedDocuments.Provide(row.Item.Id, file, _now()), $"Sent {row.Label}.")) Reload();
    }

    [RelayCommand]
    private void AskForDocumentAgain(RequestedDocumentRow? row)
    {
        if (row is not { CanAskAgain: true }) return;
        if (Try("Ask Again", () => RequestedDocuments.AskAgain(row.Item.Id), "The site is asked to send it again.")) Reload();
    }

    [RelayCommand]
    private void RemoveRequestedDocument(RequestedDocumentRow? row)
    {
        if (row is not { CanManage: true }) return;
        if (Try("Remove", () => RequestedDocuments.Remove(row.Item.Id))) Reload();
    }
}
