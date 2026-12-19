using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using Olympus.Sync.Contracts;
using Olympus.SyncService.Accounts;
using Olympus.SyncService.Links;

namespace Olympus.SyncService.Endpoints;

/// <summary>
/// The expiring links (Q87, Q91). Staff, signed in: <c>GET</c> and <c>POST /links</c>, <c>DELETE /links/{uid}</c>. Anyone: <c>GET /link</c>, the
/// page that every link opens (the secret stands after the #, so no request or log line has it), then <c>POST /link/open</c>,
/// <c>/link/file</c> and <c>/link/answer</c> with the secret in the body. Every body is read here by hand, after the size limit and the rate
/// limit: a binder would read it first. An unknown, ended, revoked or used link and a refused request all get the same page.
/// </summary>
public static class LinkEndpoints
{
    private const int MaxSmallBody = 4096, MaxFields = 12;

    /// <summary>The file, the longest texts in UTF-8 and the parts' headers.</summary>
    private const long MaxAnswerBody = EngineerFixes.MaxFileBytes + 128 * 1024;

    /// <summary>At most this many answers are read at a time: each may hold a file of 10 MB in memory.</summary>
    private static readonly SemaphoreSlim Answering = new(4, 4);

    /// <summary>The links (by the hash of their secret) that send an answer now, with a task that ends with it: one link holds one of the places, not all of them.</summary>
    private static readonly ConcurrentDictionary<string, TaskCompletionSource> InProgress = new(StringComparer.Ordinal);

    /// <summary>How long a second answer of one link waits for the first one to end.</summary>
    private static readonly TimeSpan SecondWaits = TimeSpan.FromSeconds(3);

    public static void MapLinkEndpoints(this WebApplication app)
    {
        app.MapGet("/links", (string? record, LinkService links) => Results.Ok(links.List(record)))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapPost("/links", async (HttpContext context, LinkService links) =>
        {
            Limit(context, 64 * 1024);
            CreateLinkRequest? request;
            try
            {
                request = await context.Request.ReadFromJsonAsync<CreateLinkRequest>(context.RequestAborted);
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or BadHttpRequestException or InvalidOperationException)
            {
                return SyncEndpoints.Error(400, "invalid_request");
            }

            if (request is null) return SyncEndpoints.Error(400, "invalid_request");
            var (link, status, error) = links.Create(context.Auth()!, request);
            context.Response.Headers.CacheControl = "no-store";
            return link is null ? SyncEndpoints.Error(status, error!) : Results.Ok(link);
        }).AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapDelete("/links/{uid}", (string uid, HttpContext context, LinkService links) =>
            links.Revoke(context.Auth()!.Account, uid) ? Results.NoContent() : SyncEndpoints.Error(404, "not_found"))
            .AddEndpointFilter(SyncEndpoints.SignedIn).AddEndpointFilter(SyncEndpoints.Staff);

        app.MapGet(ExpiringLinks.Path, (HttpContext context) => Page(context, LinkPages.Entry, script: true));
        app.MapPost("/link/open", (HttpContext context, LinkService links, LinkThrottle throttle, TimeProvider time) => Open(context, links, throttle, time));
        app.MapPost("/link/file", (HttpContext context, LinkService links, LinkThrottle throttle) => File(context, links, throttle));
        app.MapPost("/link/answer", (HttpContext context, LinkService links, LinkThrottle throttle, TimeProvider time) => Answer(context, links, throttle, time));
    }

    private static async Task<IResult> Open(HttpContext context, LinkService links, LinkThrottle throttle, TimeProvider time)
    {
        if (!throttle.AdmitAddress(Address(context))) return NotValid(context);
        if (await SmallForm(context) is not { } token || !Admit(context, links, throttle, token) || links.Open(token, file: false) is not { } opened) return NotValid(context);
        return Page(context, opened.Link.Purpose == ExpiringLinks.Report ? LinkPages.Report(opened, token) : LinkPages.Fix(opened, token, Today(time)));
    }

    private static async Task<IResult> File(HttpContext context, LinkService links, LinkThrottle throttle)
    {
        if (!throttle.AdmitAddress(Address(context))) return NotValid(context);
        if (await SmallForm(context) is not { } token || !Admit(context, links, throttle, token) || links.Open(token, file: true) is not { } opened
            || links.ReportFile(opened) is not { } pdf) return NotValid(context);
        Guard(context, "frame-ancestors 'none'");   // the browser's own PDF viewer needs the rest of the policy open; the type is fixed and not guessed
        context.Response.Headers.ContentDisposition = "inline; filename=\"report.pdf\"";
        return Results.Stream(pdf, "application/pdf");
    }

    private static async Task<IResult> Answer(HttpContext context, LinkService links, LinkThrottle throttle, TimeProvider time)
    {
        if (!throttle.AdmitAddress(Address(context))) return NotValid(context);
        if (context.Request.ContentLength > MaxAnswerBody) return Page(context, LinkPages.TooLarge, 413);
        Limit(context, MaxAnswerBody);
        if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var type) || !type.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
            || HeaderUtilities.RemoveQuotes(type.Boundary).Value is not { Length: > 0 and <= 100 } boundary) return NotValid(context);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        var clock = new UploadClock(cancel);
        var entered = false;
        string? mine = null;
        var place = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var reader = new MultipartReader(boundary, context.Request.Body) { HeadersCountLimit = 8, HeadersLengthLimit = 4096 };
            // The secret is the first part. Nothing after it is read before the link is known to work.
            if (await reader.ReadNextSectionAsync(cancel.Token) is not { } first || NameOf(first) != "t"
                || await Read(first.Body, 128, cancel.Token, clock) is not { } secret) return NotValid(context);
            var token = Encoding.UTF8.GetString(secret);
            if (!Admit(context, links, throttle, token)) return NotValid(context);
            var hash = ExpiringLinkRow.Hash(token);
            // Send was pressed twice: the second waits for the first, so that its page says what became of the answer.
            while (!InProgress.TryAdd(hash, place))
                if (InProgress.TryGetValue(hash, out var sending) && !await EndsSoon(sending.Task, cancel.Token)) return Page(context, LinkPages.Sending, 503);
            mine = hash;
            if (links.Find(token) is not { Link.Purpose: ExpiringLinks.EngineerFix } opened) return Ended(context, links, token);
            entered = await Answering.WaitAsync(TimeSpan.Zero, cancel.Token);
            if (!entered) return Page(context, LinkPages.NoRoom, 503);
            links.AnswerHasPlace?.Invoke();

            var form = new FixForm();
            byte[]? file = null;
            for (var parts = 0; await reader.ReadNextSectionAsync(cancel.Token) is { } part; parts++)
            {
                if (parts >= MaxFields) return NotValid(context);
                if (NameOf(part) == "file")
                {
                    file = await Read(part.Body, EngineerFixes.MaxFileBytes, cancel.Token, clock);
                    if (file is null) return Page(context, LinkPages.TooLarge, 413);
                    continue;
                }

                if (await Read(part.Body, 4 * EngineerFixes.MaxWorkLength + 4, cancel.Token, clock) is not { } bytes) return Page(context, LinkPages.TooLarge, 413);
                var text = Encoding.UTF8.GetString(bytes);
                switch (NameOf(part))
                {
                    case "name": form.Name = EngineerFixes.Plain(text, EngineerFixes.MaxNameLength); break;
                    case "company": form.Company = EngineerFixes.Plain(text, EngineerFixes.MaxNameLength); break;
                    case "date": form.Date = EngineerFixes.Plain(text, 10); break;
                    case "work": form.Work = EngineerFixes.Plain(text, EngineerFixes.MaxWorkLength, lines: true); break;
                    case "parts": form.Parts = EngineerFixes.Plain(text, EngineerFixes.MaxPartsLength, lines: true); break;
                }
            }

            if (file is { Length: 0 }) file = null;   // no file chosen
            var fileName = file is null ? null : EngineerFixes.FileNameFor(file);
            var today = Today(time);
            var dated = DateOnly.TryParseExact(form.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day);
            var problem = form.Name.Length == 0 ? "Write your name."
                : form.Work.Length == 0 ? "Write what was done."
                : !dated || day > today.AddDays(1) || day < today.AddYears(-2) ? "Give the date of the work."   // a day more: the engineer's date may be ahead of UTC
                : file is not null && fileName is null ? "The service report must be a PDF, JPEG or PNG file. Choose the file again."
                : null;
            if (problem is not null && fileName is not null) problem += " Choose the service report again.";
            if (problem is not null) return Page(context, LinkPages.Fix(opened, token, today, problem, form));
            return links.Answer(token, new FixAnswer(form.Name, form.Company, form.Work, form.Parts, day, file, fileName)) switch
            {
                AnswerResult.Accepted => Page(context, LinkPages.Thanks),
                AnswerResult.NoRoom => Page(context, LinkPages.NoRoom, 503),
                _ => Ended(context, links, token)
            };
        }
        catch (Exception e) when (e is BadHttpRequestException or InvalidDataException or IOException or OperationCanceledException)
        {
            return NotValid(context);   // a broken, too large or too slow body
        }
        finally
        {
            if (entered) Answering.Release();
            if (mine is not null) InProgress.TryRemove(mine, out _);
            place.TrySetResult();
        }
    }

    private static async Task<bool> EndsSoon(Task first, CancellationToken cancel)
    {
        try
        {
            await first.WaitAsync(SecondWaits, cancel);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>The neutral page, except for a second send just after an answer was taken: "not valid" would read as if it was lost.</summary>
    private static IResult Ended(HttpContext context, LinkService links, string token) =>
        links.WasAnsweredJustNow(token) ? Page(context, LinkPages.Received, 409) : NotValid(context);

    // ------------------------------------------------------------------ shared

    /// <summary>An unknown secret counts as a guess of the address, and only a known one against the limit of its link.</summary>
    private static bool Admit(HttpContext context, LinkService links, LinkThrottle throttle, string token)
    {
        if (links.IsKnown(token)) return throttle.AdmitLink(ExpiringLinkRow.Hash(token));
        throttle.Wrong(Address(context));
        return false;
    }

    /// <summary>The secret of a small form post; null for anything else.</summary>
    private static async Task<string?> SmallForm(HttpContext context)
    {
        if (context.Request.ContentLength > MaxSmallBody || !context.Request.HasFormContentType
            || context.Request.ContentType!.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase)) return null;
        Limit(context, MaxSmallBody);
        try
        {
            var bytes = await Read(context.Request.Body, MaxSmallBody, context.RequestAborted);
            return bytes is null ? null : QueryHelpers.ParseQuery(Encoding.UTF8.GetString(bytes)).TryGetValue("t", out var t) && t.Count == 1 ? t[0] : null;
        }
        catch (Exception e) when (e is BadHttpRequestException or InvalidDataException or IOException)
        {
            return null;
        }
    }

    private static async Task<byte[]?> Read(Stream body, long max, CancellationToken cancel, UploadClock? clock = null)
    {
        using var kept = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(buffer, cancel)) > 0)
        {
            clock?.Received(read);
            if (kept.Length + read > max) return null;
            kept.Write(buffer, 0, read);
        }

        return kept.ToArray();
    }

    private static string? NameOf(MultipartSection part) =>
        ContentDispositionHeaderValue.TryParse(part.ContentDisposition, out var d) ? HeaderUtilities.RemoveQuotes(d.Name).Value : null;

    private static void Limit(HttpContext context, long bytes)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = bytes;
    }

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    internal static string Address(HttpContext context) => LoginThrottle.AddressKey(context.Connection.RemoteIpAddress);

    private static IResult NotValid(HttpContext context) => Page(context, LinkPages.NotValid, 404);

    internal static IResult Page(HttpContext context, string html, int status = 200, bool script = false)
    {
        Guard(context, LinkPages.Policy(script));
        return Results.Content(html, "text/html; charset=utf-8", Encoding.UTF8, status);
    }

    private static void Guard(HttpContext context, string policy)
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy = policy;
        headers.CacheControl = "no-store";
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
    }
}
