using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Olympus_2.Services.Calendar;

/// <summary>An Olympus task as a calendar event: local clock times (all-day: whole days, <see cref="End"/> the day after).</summary>
public sealed record CalendarEventDraft(string TaskKey, string Title, DateTime Start, DateTime End, bool AllDay, string? Location);

/// <summary>An event as the calendar service has it now, in local clock times; <see cref="Cancelled"/> when it was cancelled or deleted.</summary>
public sealed record RemoteEvent(string Id, DateTime Start, DateTime End, bool AllDay, bool Cancelled);

/// <summary>One calendar service (BRD.19): adds, changes, reads and removes the events Olympus put there. Nothing else.</summary>
public interface ICalendarProvider
{
    CalendarProviderKind Kind { get; }

    Task<string> CreateAsync(CalendarEventDraft draft, CancellationToken cancel);

    Task UpdateAsync(string eventId, CalendarEventDraft draft, CancellationToken cancel);

    /// <summary>The event; a deleted one comes back <see cref="RemoteEvent.Cancelled"/>.</summary>
    Task<RemoteEvent> GetAsync(string eventId, CancellationToken cancel);

    Task DeleteAsync(string eventId, CancellationToken cancel);
}

/// <summary>
/// The OAuth part every calendar service shares: the account's tokens on this computer, renewed when used up (and once more after a
/// 401), sent as a bearer header. A refused renewal forgets the tokens, so the user connects again.
/// </summary>
public abstract class OAuthCalendarProvider(CalendarProviderKind kind, CalendarRegistration registration, CalendarTokens tokens, ICalendarHttp http,
    TimeProvider? time = null) : ICalendarProvider
{
    protected TimeProvider Time { get; } = time ?? TimeProvider.System;

    public CalendarProviderKind Kind => kind;

    public abstract Task<string> CreateAsync(CalendarEventDraft draft, CancellationToken cancel);

    public abstract Task UpdateAsync(string eventId, CalendarEventDraft draft, CancellationToken cancel);

    public abstract Task<RemoteEvent> GetAsync(string eventId, CancellationToken cancel);

    public abstract Task DeleteAsync(string eventId, CancellationToken cancel);

    /// <summary>Sends the request with a fresh access token; a 404 or 410 comes back as it is, any other failure throws.</summary>
    protected async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> make, CancellationToken cancel)
    {
        var set = tokens.Read(kind) ?? throw new CalendarException("This calendar is not connected on this computer.");
        if (set.IsExpired(Time.GetUtcNow())) set = await RenewAsync(set, cancel).ConfigureAwait(false);
        var response = await SendOnceAsync(make, set, cancel).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized && set.RefreshToken is not null)
        {
            response.Dispose();
            set = await RenewAsync(set, cancel).ConfigureAwait(false);
            response = await SendOnceAsync(make, set, cancel).ConfigureAwait(false);
        }

        if (response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return response;
        var status = (int)response.StatusCode;
        response.Dispose();
        throw new CalendarException($"The calendar service answered {status.ToString(CultureInfo.InvariantCulture)}.");
    }

    private async Task<HttpResponseMessage> SendOnceAsync(Func<HttpRequestMessage> make, CalendarTokenSet set, CancellationToken cancel)
    {
        var request = make();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", set.AccessToken);
        return await http.SendAsync(request, cancel).ConfigureAwait(false);
    }

    private async Task<CalendarTokenSet> RenewAsync(CalendarTokenSet set, CancellationToken cancel)
    {
        if (set.RefreshToken is null)
        {
            tokens.Delete(kind);
            throw new CalendarException("The calendar sign-in has ended. Connect again.");
        }

        using var response = await http.SendAsync(CalendarOAuth.RefreshRequest(kind, registration, set.RefreshToken), cancel).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            tokens.Delete(kind);
            throw new CalendarException("The calendar sign-in has ended. Connect again.");
        }

        var renewed = CalendarOAuth.ReadTokens(json, Time.GetUtcNow(), set.RefreshToken);
        tokens.Save(kind, renewed);
        return renewed;
    }

    protected static StringContent Json(JsonObject body) => new(body.ToJsonString(), Encoding.UTF8, "application/json");

    protected static async Task<JsonObject> ReadAsync(HttpResponseMessage response, CancellationToken cancel) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false)) as JsonObject
        ?? throw new CalendarException("The calendar service sent an answer Olympus could not read.");

    /// <summary>A local clock time as UTC.</summary>
    protected static DateTime ToUtc(DateTime local) =>
        local.Kind == DateTimeKind.Utc ? local : DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();

    /// <summary>A UTC time as a local clock time (Kind Unspecified, as tasks keep times).</summary>
    protected static DateTime ToLocal(DateTime utc) =>
        DateTime.SpecifyKind(DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime(), DateTimeKind.Unspecified);

    protected const string Note = "Added by Olympus. Moving or cancelling this event sends a proposal to Olympus; the task changes only when you accept it there.";
}

/// <summary>Microsoft 365 and Outlook.com through Microsoft Graph (<c>/me/events</c>, scope Calendars.ReadWrite).</summary>
public sealed class MicrosoftGraphCalendar(CalendarRegistration registration, CalendarTokens tokens, ICalendarHttp http, TimeProvider? time = null)
    : OAuthCalendarProvider(CalendarProviderKind.Microsoft, registration, tokens, http, time)
{
    public const string Events = "https://graph.microsoft.com/v1.0/me/events";

    public static JsonObject Body(CalendarEventDraft draft)
    {
        JsonObject When(DateTime t) => new()
        {
            ["dateTime"] = (draft.AllDay ? t.Date : ToUtc(t)).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture),
            ["timeZone"] = "UTC"
        };
        var end = draft.AllDay && draft.End.Date <= draft.Start.Date ? draft.Start.Date.AddDays(1) : draft.End;
        var body = new JsonObject
        {
            ["subject"] = draft.Title,
            ["isAllDay"] = draft.AllDay,
            ["start"] = When(draft.Start),
            ["end"] = When(end),
            ["body"] = new JsonObject { ["contentType"] = "text", ["content"] = Note },
            ["transactionId"] = draft.TaskKey
        };
        if (!string.IsNullOrWhiteSpace(draft.Location)) body["location"] = new JsonObject { ["displayName"] = draft.Location };
        return body;
    }

    public override async Task<string> CreateAsync(CalendarEventDraft draft, CancellationToken cancel)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, Events) { Content = Json(Body(draft)) }, cancel).ConfigureAwait(false);
        return (await ReadAsync(response, cancel).ConfigureAwait(false))["id"]?.GetValue<string>()
               ?? throw new CalendarException("Outlook sent no event id.");
    }

    public override async Task UpdateAsync(string eventId, CalendarEventDraft draft, CancellationToken cancel)
    {
        var body = Body(draft);
        body.Remove("transactionId");
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Patch, Events + "/" + Uri.EscapeDataString(eventId)) { Content = Json(body) },
            cancel).ConfigureAwait(false);
    }

    public override async Task<RemoteEvent> GetAsync(string eventId, CancellationToken cancel)
    {
        using var response = await SendAsync(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Get, Events + "/" + Uri.EscapeDataString(eventId) + "?$select=start,end,isAllDay,isCancelled");
            request.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
            return request;
        }, cancel).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return new RemoteEvent(eventId, default, default, false, true);
        return Read(eventId, await ReadAsync(response, cancel).ConfigureAwait(false));
    }

    /// <summary>A Graph event (times in UTC, as the Prefer header asks) in local clock times.</summary>
    public static RemoteEvent Read(string eventId, JsonObject json)
    {
        var allDay = json["isAllDay"]?.GetValue<bool>() == true;
        DateTime At(string which)
        {
            var text = json[which]?["dateTime"]?.GetValue<string>() ?? throw new CalendarException("Outlook sent an event with no time.");
            var t = DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            return allDay ? DateTime.SpecifyKind(t.Date, DateTimeKind.Unspecified) : ToLocal(t);
        }

        return new RemoteEvent(eventId, At("start"), At("end"), allDay, json["isCancelled"]?.GetValue<bool>() == true);
    }

    public override async Task DeleteAsync(string eventId, CancellationToken cancel)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, Events + "/" + Uri.EscapeDataString(eventId)), cancel).ConfigureAwait(false);
    }
}

/// <summary>Google Calendar (the account's primary calendar, scope calendar.events).</summary>
public sealed class GoogleCalendar(CalendarRegistration registration, CalendarTokens tokens, ICalendarHttp http, TimeProvider? time = null)
    : OAuthCalendarProvider(CalendarProviderKind.Google, registration, tokens, http, time)
{
    public const string Events = "https://www.googleapis.com/calendar/v3/calendars/primary/events";

    public static JsonObject Body(CalendarEventDraft draft)
    {
        JsonObject When(DateTime t) => draft.AllDay
            ? new JsonObject { ["date"] = t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }
            : new JsonObject { ["dateTime"] = ToUtc(t).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) };
        var end = draft.AllDay && draft.End.Date <= draft.Start.Date ? draft.Start.Date.AddDays(1) : draft.End;
        var body = new JsonObject
        {
            ["summary"] = draft.Title,
            ["description"] = Note,
            ["start"] = When(draft.Start),
            ["end"] = When(end),
            ["extendedProperties"] = new JsonObject { ["private"] = new JsonObject { ["olympusTask"] = draft.TaskKey } }
        };
        if (!string.IsNullOrWhiteSpace(draft.Location)) body["location"] = draft.Location;
        return body;
    }

    public override async Task<string> CreateAsync(CalendarEventDraft draft, CancellationToken cancel)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Post, Events) { Content = Json(Body(draft)) }, cancel).ConfigureAwait(false);
        return (await ReadAsync(response, cancel).ConfigureAwait(false))["id"]?.GetValue<string>()
               ?? throw new CalendarException("Google Calendar sent no event id.");
    }

    public override async Task UpdateAsync(string eventId, CalendarEventDraft draft, CancellationToken cancel)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Patch, Events + "/" + Uri.EscapeDataString(eventId)) { Content = Json(Body(draft)) },
            cancel).ConfigureAwait(false);
    }

    public override async Task<RemoteEvent> GetAsync(string eventId, CancellationToken cancel)
    {
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, Events + "/" + Uri.EscapeDataString(eventId)), cancel).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone) return new RemoteEvent(eventId, default, default, false, true);
        return Read(eventId, await ReadAsync(response, cancel).ConfigureAwait(false));
    }

    /// <summary>A Google event (a date, or a time with its offset) in local clock times.</summary>
    public static RemoteEvent Read(string eventId, JsonObject json)
    {
        if (json["status"]?.GetValue<string>() == "cancelled") return new RemoteEvent(eventId, default, default, false, true);
        var allDay = json["start"]?["date"] is not null;
        DateTime At(string which)
        {
            if (allDay)
                return DateTime.ParseExact(json[which]!["date"]!.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var text = json[which]?["dateTime"]?.GetValue<string>() ?? throw new CalendarException("Google Calendar sent an event with no time.");
            return ToLocal(DateTimeOffset.Parse(text, CultureInfo.InvariantCulture).UtcDateTime);
        }

        return new RemoteEvent(eventId, At("start"), At("end"), allDay, false);
    }

    public override async Task DeleteAsync(string eventId, CancellationToken cancel)
    {
        using var _ = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, Events + "/" + Uri.EscapeDataString(eventId)), cancel).ConfigureAwait(false);
    }
}
