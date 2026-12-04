using System;
using System.Net;
using Olympus_2.Data;

namespace Olympus_2.Services.Sync;

/// <summary>
/// What Admin › Multi-user sync keeps about this installation's sync service (OLY-19 §10.3, §15): the server address and the
/// name this computer gives itself there. Both live in the database's own <c>SyncState</c> (local, never synced), so a
/// restored or joined database carries its own; the refresh tokens stay in the device secret store (<see cref="DeviceTokenStore"/>).
/// </summary>
public static class SyncSettings
{
    public const string ServerAddressKey = "ServerAddress";
    public const string DeviceNameKey = "DeviceName";

    /// <summary>The longest device name the app sends (the service shows it in the devices list).</summary>
    public const int MaxDeviceNameLength = 80;

    /// <summary>The saved server address (normalised, ends in "/"), or null when this installation is not connected.</summary>
    public static Uri? ServerAddress(string connectionString)
    {
        using var connection = Db.Open(connectionString);
        return Normalise(SyncStore.GetState(connection, ServerAddressKey), out var address) is null ? address : null;
    }

    /// <summary>The saved device name, else this computer's name.</summary>
    public static string DeviceName(string connectionString)
    {
        using var connection = Db.Open(connectionString);
        return SyncStore.GetState(connection, DeviceNameKey) is { Length: > 0 } name ? name : DefaultDeviceName();
    }

    /// <summary>A value of the engine's <c>SyncState</c> (last run, last error), or null when there is none or it can't be read now.</summary>
    public static string? State(string connectionString, string key)
    {
        try
        {
            using var connection = Db.Open(connectionString);
            return SyncStore.GetState(connection, key);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            LogService.Warn("Sync: could not read the sync state", e);
            return null;
        }
    }

    /// <summary>Saves the address and device name (Connect). <paramref name="address"/> must already pass <see cref="Normalise"/>.</summary>
    public static void Save(string connectionString, Uri address, string deviceName)
    {
        using var connection = Db.Open(connectionString);
        using var transaction = Db.BeginWrite(connection);
        SyncStore.SetState(transaction, ServerAddressKey, address.AbsoluteUri);
        SyncStore.SetState(transaction, DeviceNameKey, CleanDeviceName(deviceName));
        transaction.Commit();
    }

    /// <summary>
    /// Forgets the server address (Disconnect): sync stops on this installation; the device name stays. The service identity it
    /// joined stays (D227): this database holds that service's records, so it never syncs with another; joining another service
    /// replaces the database.
    /// </summary>
    public static void ClearServerAddress(string connectionString)
    {
        using var connection = Db.Open(connectionString);
        using var transaction = Db.BeginWrite(connection);
        SyncStore.SetState(transaction, ServerAddressKey, null);
        transaction.Commit();
    }

    /// <summary>
    /// Checks a typed server address and gives its normal form: <c>https://host[:port]/</c>, or plain <c>http</c> only for this
    /// computer (localhost, 127.0.0.1, ::1: a test service). No path, query, fragment or user name. Returns why it is refused,
    /// or null.
    /// </summary>
    public static string? Normalise(string? typed, out Uri? address)
    {
        address = null;
        var text = typed?.Trim() ?? "";
        if (text.Length == 0) return "Enter the sync service's address.";
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            return "That is not a web address.";
        if (!string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return "Enter only the service's address, without a path.";
        var loopback = uri.IsLoopback || (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));
        if (uri.Scheme == Uri.UriSchemeHttp && !loopback)
            return "The sync service needs https:// (plain http:// only for a service on this computer).";
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            return "The sync service needs https://.";
        address = new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
        return null;
    }

    /// <summary>A device name trimmed to one line and <see cref="MaxDeviceNameLength"/> characters, else the computer's name.</summary>
    public static string CleanDeviceName(string? name)
    {
        var line = (name ?? "").ReplaceLineEndings(" ").Trim();
        if (line.Length == 0) return DefaultDeviceName();
        return line.Length > MaxDeviceNameLength ? line[..MaxDeviceNameLength] : line;
    }

    public static string DefaultDeviceName()
    {
        var name = Environment.MachineName;
        return string.IsNullOrWhiteSpace(name) ? "This computer" : name;
    }
}
