using System;
using System.IO;
using Olympus_2.Data;
using Olympus_2.Models.Messages;

namespace Olympus_2.Services.Notifications;

/// <summary>
/// Keeps each account's <see cref="MessageMarks"/> (flags, marked unread, muted rows and drafts of the Messages page) in
/// <c>messages.json</c> in the data folder, keyed by account ID (<see cref="AccountStateStore{T}"/>: local to this computer, never synced).
/// </summary>
public sealed class MessageMarkStore(Func<string> path) : AccountStateStore<MessageMarks>(path, FileName)
{
    public const string FileName = "messages.json";

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static MessageMarkStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
