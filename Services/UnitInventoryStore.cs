using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>An unfinished unit inventory of one site (Q27).</summary>
public sealed class UnitInventoryDraft
{
    public int SiteId { get; set; }
    public DateTime Day { get; set; }
    public List<UnitInventoryAnswer> Answers { get; set; } = [];
    public List<FoundUnit> Found { get; set; } = [];
}

public sealed class UnitInventoryState
{
    public List<UnitInventoryDraft> Drafts { get; set; } = [];
}

/// <summary>
/// Keeps each account's unfinished unit inventorys in <c>unit-inventory.json</c> in the data folder (<see cref="AccountStateStore{T}"/>: on
/// this computer, never synced), so a closed visit goes on where it stopped. A check of another day is not offered again.
/// </summary>
public sealed class UnitInventoryStore(Func<string> path) : AccountStateStore<UnitInventoryState>(path, FileName)
{
    public const string FileName = "unit-inventory.json";

    public static UnitInventoryStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));

    public UnitInventoryDraft? Find(int userId, int siteId, DateTime day) => Load(userId).Drafts.FirstOrDefault(d => d.SiteId == siteId && d.Day.Date == day.Date);

    /// <summary>Keeps the draft; an empty one, and those of earlier days, are dropped.</summary>
    public void Keep(int userId, UnitInventoryDraft draft)
    {
        var state = Load(userId);
        state.Drafts.RemoveAll(d => d.SiteId == draft.SiteId || d.Day.Date < draft.Day.Date);
        if (draft.Answers.Any(a => a.Found != UnitFound.NotChecked) || draft.Found.Count > 0) state.Drafts.Add(draft);
        Save(userId, state);
    }
}
