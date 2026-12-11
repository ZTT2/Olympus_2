using System;
using Olympus_2.Models;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models.Testing;

namespace Olympus_2.Services;

/// <summary>What a client notice about a follow-up is made from (FUP.02).</summary>
public sealed record FollowUpNoticeInput(
    string SiteName,
    string? ContactName,
    string? ContactEmail,
    string UnitText,
    string TestName,
    string Severity,
    FollowUpResultFacts? Facts,
    DateTime Opened,
    string? ClinicalImpact,
    string? ImpactNote,
    string? Recommendation,
    string? SignedBy);

/// <summary>
/// The client notice of a follow-up (FUP.02), the first user of the letters block (<see cref="LetterDrafts"/>): a template that
/// names the unit, the failed test, the measured value and the limit, and a suggested action (the clinical impact first, else a
/// matching standard finding's recommendation, else the severity's).
/// </summary>
public static class FollowUpNotices
{
    /// <summary>The notice's text with its tokens.</summary>
    public const string Template =
        "Dear {contact},\n\n" +
        "On {test.date}, during the {test.type} of {unit.label}, the {test.name} test did not pass.[[ It measured {result.measured}]][[; the limit is {result.limit}]].\n\n" +
        "{advice}\n" +
        "Please tell us when the fault is fixed, so that we can retest the unit.\n\n" +
        "Kind regards,[[\n{user.name}]]";

    public const string SubjectTemplate = "{unit.label}: {test.name} did not pass";

    /// <summary>The token values of a notice.</summary>
    public static Dictionary<string, string?> Values(FollowUpNoticeInput input) => new(StringComparer.Ordinal)
    {
        ["contact"] = string.IsNullOrWhiteSpace(input.ContactName) ? $"{input.SiteName} team" : input.ContactName.Trim(),
        ["site.name"] = input.SiteName,
        ["unit.label"] = input.UnitText,
        ["test.name"] = input.TestName,
        ["test.date"] = (input.Facts?.TestDate ?? input.Opened.ToLocalTime()).ToIsoDay(),
        ["test.type"] = string.IsNullOrWhiteSpace(input.Facts?.TestType) ? "testing" : input.Facts!.TestType!.Trim().ToLowerInvariant(),
        ["result.measured"] = input.Facts?.MeasuredText,
        ["result.limit"] = input.Facts?.MeasuredText is null ? null : input.Facts.LimitText,
        ["severity"] = input.Severity,
        ["advice"] = Advice(input),
        ["user.name"] = input.SignedBy,
    };

    /// <summary>Drafts the notice.</summary>
    public static LetterDraft Build(FollowUpNoticeInput input)
    {
        var values = Values(input);
        var to = string.IsNullOrWhiteSpace(input.ContactName) ? input.SiteName : $"{input.ContactName.Trim()}, {input.SiteName}";
        var recipient = input.ContactEmail.NullIfBlank() is { } email ? new EmailAddress(email, input.ContactName.NullIfBlank()) : null;
        return new LetterDraft(to, recipient, LetterDrafts.Fill(SubjectTemplate, values),
            LetterDrafts.Fill(Template, values).Replace("\n", Environment.NewLine));
    }

    /// <summary>The suggested action: the clinical impact first, else the standard finding's recommendation, else the severity.</summary>
    private static string Advice(FollowUpNoticeInput input)
    {
        var note = string.IsNullOrWhiteSpace(input.ImpactNote) ? null : input.ImpactNote!.Trim().TrimEnd('.');
        return input.ClinicalImpact switch
        {
            ClinicalImpacts.RemoveFromUse => "Please remove the unit from clinical use until it is repaired and retested." + (note is null ? "" : $" ({note}.)"),
            ClinicalImpacts.Restricted => "The unit can stay in use with a restriction until it is repaired" + (note is null ? "." : $": {note}."),
            _ when !string.IsNullOrWhiteSpace(input.Recommendation) => input.Recommendation!.Trim(),
            _ => input.Severity switch
            {
                TestIssues.Critical => "We advise a service visit as soon as possible.",
                TestIssues.Minor => "We advise that the service engineer checks this at the next planned service.",
                _ => "We advise a service visit to correct this."
            }
        };
    }

    /// <summary>The recommendation of the first active standard finding that matches the test and modality, or null.</summary>
    public static string? RecommendationFor(string testId, string testName, string? modality) =>
        StandardFindings.List().FirstOrDefault(f => f.IsActive && StandardFindings.FitsModality(f, modality) && StandardFindings.MatchesTest(f, testId, testName)
                                                    && !string.IsNullOrWhiteSpace(f.Recommendation))?.Recommendation;
}

/// <summary>The plain colours of the follow-up PDFs (the same greys as the protocol review PDF).</summary>
internal static class PdfStyle
{
    public const string Ink = "#111113", Muted = "#5F5F66", Rule = "#D4D4D8", HeaderFill = "#F4F4F5", Bad = "#B42318", Warn = "#B54708";
}
