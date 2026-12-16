using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Compliance;

namespace Olympus_2.ViewModels;

/// <summary>
/// "Done by" at a QC check (Q46): once a site has at least one training record, the person who did the check is chosen from the people trained for it. A person whose training
/// for the checklist lapsed, or who was never trained for it, is listed with the reason and is not offered. A site with no training record keeps what it had: the check is
/// recorded under the signed-in account. The picker only offers; nothing is blocked.
/// </summary>
public partial class QcCheckRow
{
    private OfferedPeople? _offered;

    /// <summary>The person who did the check, chosen from <see cref="DoneByChoices"/>; empty means the signed-in account.</summary>
    [ObservableProperty] private string? _doneBy;

    private OfferedPeople Offered => _offered ??= IsStaff() ? TrainingLog.OfferedFor(TrainingLog.ForSite(SiteIdOfUnit()), Check.Name, DateTime.Today) : new OfferedPeople(false, []);

    /// <summary>Training records are for staff: a technologist's client account (and a trainee) gets no picker and no read.</summary>
    private static bool IsStaff() => GlobalConfig.currentUser is { } user && (user.IsAdministrator || user.AccessLevel == AccessLevels.Physicist);

    private int SiteIdOfUnit() => (int)Db.ScalarLong(Db.Open(), "SELECT IFNULL(CAST(SiteID AS INTEGER), 0) FROM Units WHERE ID = $id", ("$id", Check.UnitId));

    /// <summary>False when the site has no training record: the picker does not show.</summary>
    public bool ShowDoneBy => Offered.Enabled;

    public IReadOnlyList<string> DoneByChoices => Offered.Offered.Select(p => p.Name).ToList();

    /// <summary>Who is not offered, each with the reason ("Dana Reyes: Training for Daily CT lapsed 3 Nov 2026").</summary>
    public string DoneByNotOffered => string.Join(Environment.NewLine, Offered.NotOffered.Select(p => $"{p.Name}: {p.Reason}"));

    public bool HasDoneByNotOffered => Offered.NotOffered.Any();
}
