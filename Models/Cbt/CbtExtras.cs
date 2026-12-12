using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Records;

namespace Olympus_2.Models.Cbt;

/// <summary>
/// Everything the CBT page shows beside the library itself, read once per load off the UI thread (ideas wave CBT): the account's
/// saved items (CBT.08) and notes (CBT.07), every item's tags (CBT.15), questions (CBT.11), pinned and hidden related items (CBT.14),
/// test links (CBT.12) and caption text (CBT.05, for the search).
/// </summary>
public sealed record CbtExtras(
    IReadOnlyList<int> Saved,
    IReadOnlyDictionary<int, List<string>> Tags,
    IReadOnlyDictionary<int, string> Notes,
    IReadOnlyList<RecordComment> Threads,
    IReadOnlyList<CbtRelatedChoice> Related,
    IReadOnlyList<CbtTestLink> Tests,
    IReadOnlyDictionary<int, string> CaptionText)
{
    public static CbtExtras Empty { get; } = new([], new Dictionary<int, List<string>>(), new Dictionary<int, string>(), [], [], [],
        new Dictionary<int, string>());

    /// <summary>Reads them for the signed-in account (any thread); a part whose table is missing reads as empty.</summary>
    public static CbtExtras Read(IReadOnlyList<CbtNode> all)
    {
        var me = GlobalConfig.currentUser?.UserId;
        IReadOnlyDictionary<int, string> notes = new Dictionary<int, string>();
        IReadOnlyList<RecordComment> threads = [];
        try
        {
            if (me is { } id) notes = RecordComments.PrivateNotesOf(CbtLibrary.Entity, id);
            threads = RecordComments.ThreadsOf(CbtLibrary.Entity);
        }
        catch (SqliteException)
        {
            // a database without the comments table: no notes or questions yet
        }
        var captions = new Dictionary<int, string>();
        foreach (var file in all.Where(n => n.IsAttachment && n.ParentId is not null && CbtCaptions.IsCaptionFile(n.FilePath)))
            if (file.ResolvedFile is { } path && CbtCaptions.PlainText(CbtCaptions.Read(path)) is { Length: > 0 } text)
                captions[file.ParentId!.Value] = text;
        return new CbtExtras(CbtSaved.SavedByCurrentUserIfAny(), CbtTags.All(), notes, threads, CbtRelated.AllChoices(), CbtTestLinks.All(), captions);
    }
}
