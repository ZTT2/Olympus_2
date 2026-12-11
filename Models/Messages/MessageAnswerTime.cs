using System;
using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models.Audit;

namespace Olympus_2.Models.Messages;

/// <summary>
/// The practice's answer time for messages (option 11, D309): how many working days a site may wait for the practice before the
/// conversation goes to the bell as "Waiting too long". A synced, administrator-only setting (<c>AppSettings['MessageAnswerDays']</c>).
/// </summary>
public static class MessageAnswerTime
{
    public const string Key = "MessageAnswerDays";

    /// <summary>The answer time when none is set.</summary>
    public const int DefaultDays = 2;

    public const int MinDays = 1, MaxDays = 20;

    /// <summary>The setting (the default when it is not set or not a number in range).</summary>
    public static int Days() => Parse(AppSettings.Get(Key));

    public static int Parse(string? text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days is >= MinDays and <= MaxDays ? days : DefaultDays;

    /// <summary>Saves the setting (administrators only, audited); it syncs to every installation of the practice.</summary>
    public static void Save(int days)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can change the practice's answer time.");
        if (days is < MinDays or > MaxDays) throw new ArgumentOutOfRangeException(nameof(days), $"Choose {MinDays} to {MaxDays} working days.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var before = AppSettings.Get(transaction, Key);
        var text = days.ToString(CultureInfo.InvariantCulture);
        if (before == text) return;
        AppSettings.Set(transaction, Key, text);
        AuditTrail.Record(transaction, "Setting", Key, AuditTrail.Changed, Key, before, text);
        transaction.Commit();
    }
}
