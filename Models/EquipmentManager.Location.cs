using System;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>A site's coordinates as stored: both, or neither.</summary>
public readonly record struct SiteCoordinates(double? Latitude, double? Longitude)
{
    public static SiteCoordinates Of(Sites site) => new(site.Latitude, site.Longitude);

    /// <summary>The same place to the six decimals the app keeps.</summary>
    public bool IsSameAs(SiteCoordinates other) =>
        SiteLocation.Text(Latitude) == SiteLocation.Text(other.Latitude) && SiteLocation.Text(Longitude) == SiteLocation.Text(other.Longitude);
}

/// <summary>The Site Map's save of a site's location: the site editor's own save with the other fields as they are stored now.</summary>
public static partial class EquipmentManager
{
    /// <summary>Why an Undo of a location is refused: somebody saved another one since.</summary>
    public const string LocationChangedSince = "The location was changed again since then, so it was left as it is now.";

    /// <summary>
    /// Writes a site's coordinates (recorded in the audit trail) and returns the ones it had; the same place again writes nothing. The site and the signed-in account
    /// are read again first, so a save from a window that stood open keeps newer changes of the other fields, and an account that
    /// lost its right to edit is refused. With <paramref name="onlyIf"/> (Undo) nothing is written when the stored coordinates are
    /// no longer those.
    /// </summary>
    public static SiteCoordinates SetSiteLocation(int siteId, SiteCoordinates location, SiteCoordinates? onlyIf = null)
    {
        EnsureAccountStillEdits();
        var (_, _, problem, _) = SiteLocation.Read(SiteLocation.Text(location.Latitude), SiteLocation.Text(location.Longitude));
        if (problem is not null) throw new InvalidOperationException(problem);

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var site = Db.Query(transaction, $"SELECT {SiteColumns} FROM Sites WHERE ID = $id", ReadSite, ("$id", siteId)).FirstOrDefault()
                   ?? throw new InvalidOperationException("The site no longer exists.");
        var before = SiteCoordinates.Of(site);
        if (onlyIf is { } expected && !before.IsSameAs(expected)) throw new InvalidOperationException(LocationChangedSince);
        if (before.IsSameAs(location)) return before;
        (site.Latitude, site.Longitude) = (location.Latitude, location.Longitude);
        if (!EditSite(transaction, site)) throw new InvalidOperationException($"The site {site.Name} could not be saved.");
        transaction.Commit();
        return before;
    }

    /// <summary><see cref="ClientAccess.EnsureCanEdit()"/> for the signed-in account as it is stored now, not as it was at sign-in.</summary>
    private static void EnsureAccountStillEdits()
    {
        ClientAccess.EnsureCanEdit();
        if (GlobalConfig.currentUser?.UserId is not { } id) return;
        if (UserManager.GetUser(id) is not { } account || !account.CanSignIn(DateTime.Today))
            throw new UnauthorizedAccessException("Your account can no longer change sites.");
        ClientAccess.EnsureCanEdit(account);
    }
}
