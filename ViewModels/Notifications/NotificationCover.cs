using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Models.Planning;
using Olympus_2.Models.Records;
using Olympus_2.Services.Notifications;

namespace Olympus_2.ViewModels.Notifications;

/// <summary>A comment that mentions a colleague the account covers for, and the colleague's name.</summary>
public sealed record CoveredMention(RecordComment Comment, string Person);

/// <summary>
/// Cover in the notification centre (Q16): a covered colleague's notices reach the person who covers, each marked "Cover for …". Only
/// what every staff account may read is listed: private notes never are (<see cref="RecordComments.MentionsOf"/>).
/// </summary>
public static class NotificationCover
{
    /// <summary>"Cover for Dana Reyes · Cedar Ridge · …".</summary>
    public static string Mark(string detail, string? mark) => mark is null ? detail : detail.Length == 0 ? mark : $"{mark} · {detail}";

    /// <summary>The comments that mention the covered colleagues, without the account's own.</summary>
    public static IReadOnlyList<CoveredMention> Mentions(CoverSet cover, int userId, DateTime since) => cover.UserIds
        .Select(id => UserManager.GetUser(id)).OfType<User>()
        .SelectMany(u => RecordComments.MentionsOf(u, since).Where(c => c.AuthorId != userId).Select(Models.Testing.TestComments.ForNotice)
            .Select(c => new CoveredMention(c, u.DisplayName))).ToList();

    public static IEnumerable<NotificationItem> MentionItems(NotificationSources sources)
    {
        var own = (sources.Mentions ?? Array.Empty<RecordComment>()).Select(m => m.Id).ToHashSet();
        foreach (var (comment, person) in sources.CoveredMentions.Where(m => !own.Contains(m.Comment.Id)))
        {
            var body = comment.Body.Length > 120 ? comment.Body[..120] + "…" : comment.Body;
            yield return new NotificationItem(NotificationKind.Mention, $"mention:{comment.Id}", $"{comment.AuthorName} mentioned {person}",
                Mark(body, CoverSet.MarkText(person)), "Cover", false, comment.CreatedAt, NotificationBuilder.MentionDestination(comment.Entity, comment.EntityId));
        }
    }
}
