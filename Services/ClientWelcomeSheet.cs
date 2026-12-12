using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Olympus_2.Data;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Olympus_2.Services;

/// <summary>The physicist a new client account can call (Invite a Client's Access step).</summary>
public sealed record WelcomeContact(string Name, string? Email, string? Phone);

/// <summary>What the client welcome sheet shows (ADM.11): who it is for, how to sign in, the sites and the physicist to call.</summary>
public sealed record ClientWelcomeData(string PersonName, string Username, string TemporaryPassword, IReadOnlyList<string> Sites,
    bool CanEnterDailyQc, WelcomeContact? Contact, string? ServerAddress, string? PracticeName)
{
    public ReportLetterhead Letterhead { get; init; } = ReportLetterhead.None;
}

/// <summary>
/// The client welcome sheet (ADM.11, Invite a Client's Welcome step): one page for a new client account with its username and
/// temporary password, the numbered sign-in steps, the sites it sees, what it can do (Daily QC when set) and the physicist's
/// contact. Replaces a hand-written email. Call it on the pool.
/// </summary>
public static class ClientWelcomeSheet
{
    public const string Title = "Welcome to Olympus";

    /// <summary>e.g. "Welcome_jlee_2026-12-12.pdf".</summary>
    public static string FileName(string username, DateTime day) => $"Welcome_{GlobalConfig.SafeFileName(username, "client")}_{day.ToIsoDay()}.pdf";

    /// <summary>The numbered sign-in steps (also the text the Welcome step copies).</summary>
    public static IReadOnlyList<string> Steps(ClientWelcomeData data)
    {
        var steps = new List<string> { "Install Olympus on your computer (the practice sends you the installer) and open it." };
        if (!string.IsNullOrWhiteSpace(data.ServerAddress))
            steps.Add($"When Olympus asks for the practice's server, enter {data.ServerAddress}.");
        steps.Add($"Sign in with the username {data.Username} and the temporary password below.");
        steps.Add("Choose your own password when Olympus asks. The temporary password then stops working.");
        steps.Add(data.CanEnterDailyQc
            ? "Open the Client Dashboard to see your sites' reports, follow-ups and visits, and Daily QC to enter your QC results."
            : "Open the Client Dashboard to see your sites' reports, follow-ups and visits.");
        return steps;
    }

    /// <summary>The sheet as plain text, for a message or the clipboard (the temporary password included).</summary>
    public static string Text(ClientWelcomeData data)
    {
        var lines = new List<string> { $"{Title}, {data.PersonName}", "" };
        lines.AddRange(Steps(data).Select((s, i) => $"{i + 1}. {s}"));
        lines.Add("");
        lines.Add($"Username: {data.Username}");
        lines.Add($"Temporary password: {data.TemporaryPassword}");
        if (data.Sites.Count > 0) lines.Add($"Your sites: {string.Join(", ", data.Sites)}");
        if (data.Contact is { } c) lines.Add($"Questions: {ContactText(c)}");
        return string.Join(Environment.NewLine, lines);
    }

    private static string ContactText(WelcomeContact c) =>
        string.Join(" · ", new[] { c.Name, c.Email, c.Phone }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public static byte[] GeneratePdf(ClientWelcomeData data)
    {
        TestReportService.Configure();
        using var output = new MemoryStream();
        Document.Create(document => document.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(0.7f, Unit.Inch);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(s => s.FontFamily("Lato").FontSize(10).FontColor(PdfStyle.Ink));
                page.Header().Column(header =>
                {
                    header.Item().ShowOnce().Element(c => ReportLetterhead.Compose(c, data.Letterhead));
                    header.Item().BorderBottom(0.75f).BorderColor(PdfStyle.Rule).PaddingBottom(6).Column(col =>
                    {
                        col.Item().Text(Title.ToUpperInvariant()).FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text(data.PersonName).FontSize(16).SemiBold();
                        if (!string.IsNullOrWhiteSpace(data.PracticeName))
                            col.Item().Text($"Your account with {data.PracticeName}").FontColor(PdfStyle.Muted);
                    });
                });
                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(14);
                    col.Item().Text("SIGN IN").FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                    var steps = Steps(data);
                    for (var i = 0; i < steps.Count; i++)
                    {
                        var n = i + 1;
                        var step = steps[i];
                        col.Item().Row(row =>
                        {
                            row.ConstantItem(22).Text(n.ToString(CultureInfo.CurrentCulture) + ".").SemiBold();
                            row.RelativeItem().Text(step);
                        });
                    }
                    col.Item().Background(PdfStyle.HeaderFill).Border(0.75f).BorderColor(PdfStyle.Rule).Padding(10).Column(box =>
                    {
                        box.Spacing(4);
                        box.Item().Text(t =>
                        {
                            t.Span("Username  ").FontColor(PdfStyle.Muted);
                            t.Span(data.Username).SemiBold().FontSize(12);
                        });
                        box.Item().Text(t =>
                        {
                            t.Span("Temporary password  ").FontColor(PdfStyle.Muted);
                            t.Span(data.TemporaryPassword).SemiBold().FontSize(12).LetterSpacing(0.05f);
                        });
                    });
                    if (data.Sites.Count > 0)
                    {
                        col.Item().Text("YOUR SITES").FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text(string.Join(" · ", data.Sites));
                    }
                    if (data.Contact is { } contact)
                    {
                        col.Item().Text("QUESTIONS").FontSize(7.5f).SemiBold().FontColor(PdfStyle.Muted).LetterSpacing(0.08f);
                        col.Item().Text($"Your physicist: {ContactText(contact)}");
                    }
                    col.Item().PaddingTop(6).Text("Keep this sheet private: anyone with the temporary password can sign in as you until you choose your own.")
                        .FontSize(8).FontColor(PdfStyle.Muted);
                });
                page.Footer().BorderTop(0.75f).BorderColor(PdfStyle.Rule).PaddingTop(5)
                    .Text($"Generated {DateTime.Now.ToString("g", CultureInfo.CurrentCulture)} by Olympus").FontSize(7).FontColor(PdfStyle.Muted);
            }))
            .WithMetadata(new DocumentMetadata { Title = $"{Title} · {data.PersonName}", Creator = data.Letterhead.CreatorName, Producer = "Olympus (QuestPDF)" })
            .GeneratePdf(output);
        return output.ToArray();
    }
}
