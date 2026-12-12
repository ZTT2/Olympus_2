using System;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services.Calendar;

/// <summary>The calendar services Olympus can keep in step with (BRD.19).</summary>
public enum CalendarProviderKind
{
    Microsoft,
    Google
}

/// <summary>
/// The practice's calendar app registration (BRD.19, D-NEW-W6CAL): the ids an administrator copies from Microsoft Entra and Google
/// Cloud (docs/calendar-registration.md). Kept in synced administrator-only <c>AppSettings</c> keys, so every computer of the practice
/// gets them and only an administrator changes them. Calendar sync with a service stays off until its client id is filled in.
/// None of these is a user's secret: the Google client secret of a desktop app is not confidential (Google's own words for installed
/// apps); each user's own tokens stay on their computer (<see cref="CalendarTokens"/>).
/// </summary>
public sealed record CalendarRegistration(
    string? MicrosoftClientId,
    string? MicrosoftTenant,
    string? GoogleClientId,
    string? GoogleClientSecret,
    string? RedirectUri)
{
    public const string MicrosoftClientIdKey = "CalendarMicrosoftClientId";
    public const string MicrosoftTenantKey = "CalendarMicrosoftTenant";
    public const string GoogleClientIdKey = "CalendarGoogleClientId";
    public const string GoogleClientSecretKey = "CalendarGoogleClientSecret";
    public const string RedirectUriKey = "CalendarRedirectUri";

    /// <summary>The tenant used when none is given: any work, school or personal Microsoft account.</summary>
    public const string DefaultTenant = "common";

    /// <summary>The loopback address the sign-in returns to (the port is picked at each sign-in; both services allow any port).</summary>
    public const string DefaultRedirect = "http://127.0.0.1";

    public static CalendarRegistration Empty { get; } = new(null, null, null, null, null);

    /// <summary>True when the service's app registration is filled in, so its Connect works.</summary>
    public bool IsSetUp(CalendarProviderKind kind) =>
        !string.IsNullOrWhiteSpace(kind == CalendarProviderKind.Microsoft ? MicrosoftClientId : GoogleClientId);

    public string Tenant => string.IsNullOrWhiteSpace(MicrosoftTenant) ? DefaultTenant : MicrosoftTenant.Trim();

    /// <summary>The loopback base address: the stored one when it is an http loopback address, else <see cref="DefaultRedirect"/>.</summary>
    public Uri RedirectBase =>
        Uri.TryCreate(RedirectUri?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback
            ? new Uri(uri.GetLeftPart(UriPartial.Scheme) + uri.Host)
            : new Uri(DefaultRedirect);

    /// <summary>The registration as stored in this database.</summary>
    public static CalendarRegistration Read() => new(AppSettings.Get(MicrosoftClientIdKey), AppSettings.Get(MicrosoftTenantKey),
        AppSettings.Get(GoogleClientIdKey), AppSettings.Get(GoogleClientSecretKey), AppSettings.Get(RedirectUriKey));

    /// <summary>Stores the registration (administrators only); an empty field removes its key. Syncs to the practice's computers.</summary>
    public static void Save(CalendarRegistration registration)
    {
        ClientAccess.EnsureAdministrator("Only an administrator can set the calendar app registration.");
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Put(transaction, MicrosoftClientIdKey, registration.MicrosoftClientId);
        Put(transaction, MicrosoftTenantKey, registration.MicrosoftTenant);
        Put(transaction, GoogleClientIdKey, registration.GoogleClientId);
        Put(transaction, GoogleClientSecretKey, registration.GoogleClientSecret);
        Put(transaction, RedirectUriKey, registration.RedirectUri);
        transaction.Commit();
    }

    private static void Put(SqliteTransaction transaction, string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) AppSettings.Remove(transaction, key);
        else AppSettings.Set(transaction, key, value.Trim());
    }
}
