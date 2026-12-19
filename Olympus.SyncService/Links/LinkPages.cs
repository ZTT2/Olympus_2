using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Olympus.Sync.Contracts;

namespace Olympus.SyncService.Links;

/// <summary>
/// The pages of the expiring links (Q87, Q91): plain HTML from this file, no outside content, no cookie. The first page has the only
/// script, named by its hash in the content security policy: it takes the secret out of the address and posts it. Every value is encoded.
/// </summary>
public static class LinkPages
{
    private const string Style =
        ":root{color-scheme:light dark}body{font:16px/1.5 system-ui,sans-serif;margin:0;background:#f4f4f5;color:#18181b}main{max-width:36rem;margin:2rem auto;padding:1.5rem;background:#fff;border:1px solid #d4d4d8;border-radius:.5rem}" +
        "h1{font-size:1.3rem;margin:0 0 1rem}p{margin:.5rem 0}dl{margin:1rem 0}dt{font-size:.85rem;color:#52525b}dd{margin:0 0 .6rem;overflow-wrap:anywhere;white-space:pre-wrap}" +
        "label{display:block;margin:.9rem 0 .2rem;font-weight:600}input,textarea{box-sizing:border-box;width:100%;font:inherit;padding:.5rem;border:1px solid #71717a;border-radius:.3rem;background:#fff;color:#18181b}" +
        "textarea{min-height:7rem}small{color:#52525b}button{font:inherit;font-weight:600;margin-top:1.2rem;padding:.6rem 1.2rem;border:0;border-radius:.3rem;background:#18181b;color:#fff;cursor:pointer}" +
        ".error{color:#b91c1c;font-weight:600}@media(prefers-color-scheme:dark){body{background:#09090b;color:#fafafa}main{background:#18181b;border-color:#3f3f46}dt,small{color:#a1a1aa}" +
        "input,textarea{background:#09090b;color:#fafafa}button{background:#fafafa;color:#18181b}.error{color:#f87171}}";

    private const string Script =
        "var c=location.hash.slice(1);if(c){history.replaceState(null,'',location.pathname);var f=document.forms[0];f.t.value=c;f.submit()}";

    private static readonly string StyleHash = "'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style))) + "'";
    private static readonly string ScriptHash = "'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Script))) + "'";

    /// <summary>The policy of a page; only the first page may run the one script.</summary>
    public static string Policy(bool script) =>
        $"default-src 'none'; style-src {StyleHash}; {(script ? $"script-src {ScriptHash}; " : "")}form-action 'self'; base-uri 'none'; frame-ancestors 'none'";

    /// <summary>The same for every link: the secret after the # never reaches the service with it.</summary>
    public static readonly string Entry = Page("Open your link",
        "<h1>Open your link</h1><form method=\"post\" action=\"/link/open\" autocomplete=\"off\"><label for=\"t\">Code of the link (the part after #)</label>" +
        "<input id=\"t\" name=\"t\" maxlength=\"43\" spellcheck=\"false\"><button>Open</button></form><script>" + Script + "</script>");

    /// <summary>The one answer for an unknown, ended, revoked or used link, and for too many requests.</summary>
    public static readonly string NotValid = Page("Link not valid",
        "<h1>This link is not valid</h1><p>It may have ended, or it was already used. Ask the person who gave it to you for a new one.</p>");

    public static readonly string TooLarge = Page("Too large", "<h1>That is too large</h1><p>Go back and choose a file of at most 10 MB.</p>");

    public static readonly string NoRoom = Page("Not sent", "<h1>Your answer was not sent</h1><p>The practice can not receive it now. Go back and try again later, or call the person who gave you the link.</p>");

    /// <summary>Send was pressed again while the first answer still comes in: whether that one is taken is not known yet.</summary>
    public static readonly string Sending = Page("Still sending",
        "<h1>Your answer is still being sent</h1><p>Wait a minute, then open the link again. If the link is not valid any more, your answer was received.</p>");

    /// <summary>Send was pressed again after the first answer was taken.</summary>
    public static readonly string Received = Page("Received",
        "<h1>An answer was received</h1><p>The practice has an answer through this link. If you pressed Send twice, all is in order and you can close this page.</p>");

    public static readonly string Thanks = Page("Sent", "<h1>Your answer was sent</h1><p>The medical physicist sees it and plans the next step. You can close this page.</p>");

    public static string Report(OpenedLink opened, string token) => Page("Test report",
        $"<h1>{Text(opened.Practice)}</h1><dl><dt>Test report</dt><dd>{Text(opened.ReportTitle)}</dd><dt>This link ends</dt><dd>{Day(opened.Link.ExpiresAt)}</dd></dl>" +
        $"<form method=\"post\" action=\"/link/file\" target=\"_blank\" rel=\"noopener\">{Hidden(token)}<button>Open PDF</button></form>");

    /// <param name="problem">What is wrong with the values that came back; null the first time.</param>
    public static string Fix(OpenedLink opened, string token, DateOnly today, string? problem = null, FixForm? typed = null)
    {
        typed ??= new FixForm { Date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
        var unit = opened.Unit;
        var html = new StringBuilder($"<h1>{Text(opened.Practice)}</h1><p>Please write what you did on this unit. Do not write patient data.</p><dl>");
        void Line(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) html.Append($"<dt>{label}</dt><dd>{Text(value)}</dd>");
        }

        Line("Site", unit?.Site);
        Line("Unit", unit is null ? null : $"{unit.Make} {unit.Model}".Trim());
        Line("Serial number", unit?.Serial);
        Line("Room", unit?.Room);
        Line("Problem", opened.Link.Problem);
        Line("This link ends", Day(opened.Link.ExpiresAt));
        html.Append("</dl>");
        if (problem is not null) html.Append($"<p class=\"error\" role=\"alert\">{Text(problem)}</p>");
        // The secret is the first field, so it is judged before anything else of the answer is read.
        html.Append($"<form method=\"post\" action=\"/link/answer\" enctype=\"multipart/form-data\">{Hidden(token)}");
        void Input(string id, string label, string value, int max, string more = "") =>
            html.Append($"<label for=\"{id}\">{label}</label><input id=\"{id}\" name=\"{id}\" maxlength=\"{max}\" value=\"{Text(value)}\" {more}>");
        void Area(string id, string label, string value, int max, string more = "") =>
            html.Append($"<label for=\"{id}\">{label}</label><textarea id=\"{id}\" name=\"{id}\" maxlength=\"{max}\" {more}>\n{Text(value)}</textarea>");
        Input("name", "Your name *", typed.Name, EngineerFixes.MaxNameLength, "required");
        Input("company", "Company", typed.Company, EngineerFixes.MaxNameLength);
        Input("date", "Date of the work *", typed.Date, 10, "type=\"date\" required");
        Area("work", "What was done *", typed.Work, EngineerFixes.MaxWorkLength, "required");
        Area("parts", "Parts", typed.Parts, EngineerFixes.MaxPartsLength);
        html.Append("<label for=\"file\">Service report</label><input id=\"file\" name=\"file\" type=\"file\" accept=\".pdf,.jpg,.jpeg,.png\"><small>PDF, JPEG or PNG, at most 10 MB.</small>" +
                    "<p><small>You can send one answer. After that the link ends.</small></p><button>Send</button></form>");
        return Page("Service record", html.ToString());
    }

    private static string Hidden(string token) => $"<input type=\"hidden\" name=\"t\" value=\"{Text(token)}\">";

    private static string Day(DateTimeOffset at) => at.UtcDateTime.ToString("d MMMM yyyy, HH:mm 'UTC'", CultureInfo.InvariantCulture);

    internal static string Text(string? value) => HtmlEncoder.Default.Encode(value ?? "");

    internal static string Page(string title, string body) =>
        $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><meta name=\"robots\" content=\"noindex,nofollow\">" +
        $"<title>{title}</title><style>{Style}</style></head><body><main>{body}</main></body></html>";
}

/// <summary>The fields of the engineer's form as they came.</summary>
public sealed class FixForm
{
    public string Name { get; set; } = "";
    public string Company { get; set; } = "";
    public string Date { get; set; } = "";
    public string Work { get; set; } = "";
    public string Parts { get; set; } = "";
}
