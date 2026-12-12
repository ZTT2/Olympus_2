using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Messages;

/// <summary>The email bridge's look-ups of a conversation by its sync Uid (MSG.20): the service names conversations by Uid only.</summary>
public static partial class Conversations
{
    /// <summary>The Uid of a conversation, or null when it has none yet (never synced).</summary>
    public static string? UidOf(int conversationId)
    {
        using var connection = Db.Open();
        return Db.Query(connection, "SELECT Uid FROM Conversations WHERE ID = $id", r => r.Str(0), ("$id", conversationId)).FirstOrDefault();
    }

    /// <summary>The subject of the conversation with the Uid, or null when this computer does not have it.</summary>
    public static string? SubjectOf(string uid)
    {
        using var connection = Db.Open();
        return Db.Query(connection, "SELECT Subject FROM Conversations WHERE Uid = $uid", r => r.Str(0), ("$uid", uid)).FirstOrDefault();
    }
}
