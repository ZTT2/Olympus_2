using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Services.Calendar;

/// <summary>
/// One account's calendar tokens on this computer (BRD.19): kept in the device secret store (<see cref="IDeviceSecrets"/>: DPAPI on
/// Windows, the login Keychain on macOS, a user-only file elsewhere), one secret per account and calendar service; never in the database,
/// AppSettings, a backup, the log or a sync. Also keeps the account's calendar feed address, which is a secret too. Tests pass an
/// <see cref="InMemorySecrets"/>.
/// </summary>
public sealed class CalendarTokens(string installationId, IDeviceSecrets secrets, string username)
{
    /// <summary>This computer's store for the account, or null when no secret store is open.</summary>
    public static CalendarTokens? For(string? username) =>
        DatabaseEncryption.Device is { } device && !string.IsNullOrWhiteSpace(username)
            ? new CalendarTokens(device.InstallationId, device.Secrets, username)
            : null;

    private string Name(string what)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(username.Trim().ToUpperInvariant()));
        return $"calendar-{what}-{installationId}-{Convert.ToHexStringLower(hash)[..24]}";
    }

    private static string KindName(CalendarProviderKind kind) => kind == CalendarProviderKind.Microsoft ? "microsoft" : "google";

    /// <summary>The account's tokens for the service, or null when it is not connected here.</summary>
    public CalendarTokenSet? Read(CalendarProviderKind kind)
    {
        if (secrets.Read(Name(KindName(kind))) is not { Length: > 0 } bytes) return null;
        try
        {
            return JsonSerializer.Deserialize<CalendarTokenSet>(bytes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Save(CalendarProviderKind kind, CalendarTokenSet tokens) => secrets.Write(Name(KindName(kind)), JsonSerializer.SerializeToUtf8Bytes(tokens));

    public void Delete(CalendarProviderKind kind) => secrets.Delete(Name(KindName(kind)));

    /// <summary>The calendar feed address made on this computer, or null.</summary>
    public string? FeedAddress => secrets.Read(Name("feed")) is { Length: > 0 } bytes ? Encoding.UTF8.GetString(bytes) : null;

    public void SaveFeedAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) secrets.Delete(Name("feed"));
        else secrets.Write(Name("feed"), Encoding.UTF8.GetBytes(address));
    }
}
