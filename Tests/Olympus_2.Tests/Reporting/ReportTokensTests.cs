using System;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Reporting;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Reporting;

public sealed class ReportTokensTests
{
    private const string LineWithRoom = "{site.name} · {unit.modality}[[ · Room {unit.room}]]";

    /// <summary>The sample context with the fields the token table reads set to known values.</summary>
    private static ReportContext Prepared()
    {
        var context = ReportTestContext.Sample() with
        {
            ReleaseName = "Release 2026.1",
            UserName = "Test User",
            UserCredentials = "CRS",
            Now = new DateTime(2026, 3, 3, 9, 30, 0)
        };
        context.Site.AddressLine1 = "1 River Road";
        context.Site.AddressLine2 = "Suite 4";
        context.Session.OverallResult = TestStatus.Fail;
        context.Session.Version = 2;
        context.Session.SignedBy = "Sam Signer";
        context.Session.SignedCredentials = "MSc";
        context.Session.SignedDate = new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Local);
        context.Session.AmendmentReason = "Re-test after tube change";
        return context;
    }

    private static void InCulture(string name, Action assertion)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            assertion();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("{site.name}", "Riverside Imaging")]
    [InlineData("{site.facility}", "Riverside Medical Center")]
    [InlineData("{site.address}", "1 River Road, Suite 4")]
    [InlineData("{site.city}", "Springfield")]
    [InlineData("{site.state}", "IL")]
    [InlineData("{site.zip}", "62701")]
    [InlineData("{unit.label}", "Acme RX-100")]
    [InlineData("{unit.make}", "Acme")]
    [InlineData("{unit.model}", "RX-100")]
    [InlineData("{unit.serial}", "SN-1234")]
    [InlineData("{unit.localId}", "XR-01")]
    [InlineData("{unit.modality}", "X-Ray (Fixed)")]
    [InlineData("{unit.room}", "Room 2")]
    [InlineData("{session.testDate}", "3/2/2026")]
    [InlineData("{session.testDateLong}", "Monday, March 2, 2026")]
    [InlineData("{session.testType}", "Annual survey")]
    [InlineData("{session.status}", "Draft")]
    [InlineData("{session.overall}", "Fail")]
    [InlineData("{session.physicist}", "Pat Physicist")]
    [InlineData("{session.version}", "2")]
    [InlineData("{session.signedBy}", "Sam Signer")]
    [InlineData("{session.signedCredentials}", "MSc")]
    [InlineData("{session.signedDate}", "Wednesday, March 4, 2026 12:00 PM")]
    [InlineData("{session.amendmentReason}", "Re-test after tube change")]
    [InlineData("{session.passCount}", "1")]
    [InlineData("{session.failCount}", "1")]
    [InlineData("{session.recordedCount}", "1")]
    [InlineData("{session.notDoneCount}", "0")]
    [InlineData("{suite.name}", "Sample protocol")]
    [InlineData("{suite.version}", "1")]
    [InlineData("{release.name}", "Release 2026.1")]
    [InlineData("{user.name}", "Test User")]
    [InlineData("{user.credentials}", "CRS")]
    [InlineData("{now}", "3/3/2026 9:30 AM")]
    public void Every_token_of_section_3_2_expands_to_its_value(string token, string expected)
    {
        // macOS culture data (newer ICU) puts a narrow no-break space (U+202F) before AM/PM; Windows uses a plain space.
        InCulture("en-US", () => Assert.Equal(expected, ReportTokens.Expand(token, Prepared()).Replace('\u202F', ' ')));
    }

    [Fact]
    public void Overall_is_Incomplete_when_the_session_has_no_result()
    {
        var context = ReportTestContext.Sample();
        InCulture("en-US", () => Assert.Equal("Incomplete", ReportTokens.Expand("{session.overall}", context)));
    }

    [Fact]
    public void Signed_date_is_empty_when_the_session_is_unsigned()
    {
        var context = ReportTestContext.Sample();
        Assert.Equal(string.Empty, ReportTokens.Expand("{session.signedDate}", context));
    }

    [Fact]
    public void A_null_value_expands_to_the_empty_string()
    {
        var context = ReportTestContext.Sample();
        context.Site.Name = null;
        Assert.Equal("[]", ReportTokens.Expand("[{site.name}]", context));
    }

    [Fact]
    public void Every_known_token_except_the_page_tokens_has_a_value()
    {
        var context = Prepared();
        foreach (var name in ReportTokenNames.All.Where(n => !n.StartsWith("page.", StringComparison.Ordinal)))
        {
            var token = "{" + name + "}";
            Assert.NotEqual(token, ReportTokens.Expand(token, context));
        }
    }

    [Fact]
    public void Optional_segment_is_dropped_when_the_unit_has_no_room()
    {
        var context = ReportTestContext.Sample();
        context.Unit.Room = null;
        InCulture("en-US", () =>
            Assert.Equal("Riverside Imaging · X-Ray (Fixed)", ReportTokens.Expand(LineWithRoom, context)));
    }

    [Fact]
    public void Optional_segment_is_printed_without_brackets_when_the_unit_has_a_room()
    {
        var context = ReportTestContext.Sample();
        context.Unit.Room = "2";
        InCulture("en-US", () =>
            Assert.Equal("Riverside Imaging · X-Ray (Fixed) · Room 2", ReportTokens.Expand(LineWithRoom, context)));
    }

    [Fact]
    public void A_zero_count_is_dropped_inside_a_segment_and_printed_outside()
    {
        var context = ReportTestContext.Sample();
        Assert.Equal("Result0", ReportTokens.Expand("Result{session.notDoneCount}", context));
        Assert.Equal("Done", ReportTokens.Expand("Done[[, {session.notDoneCount} not done]]", context));
        Assert.Equal("Done, 1 passed", ReportTokens.Expand("Done[[, {session.passCount} passed]]", context));
    }

    [Fact]
    public void An_unknown_token_stays_literal_and_drops_a_segment_that_holds_it()
    {
        var context = ReportTestContext.Sample();
        Assert.Equal("{unit.serialNo}", ReportTokens.Expand("{unit.serialNo}", context));
        Assert.Equal("Serial", ReportTokens.Expand("Serial[[ {unit.serialNo}]]", context));
    }

    [Fact]
    public void An_unknown_token_suggests_the_closest_known_name()
    {
        var unknown = ReportTokenNames.UnknownTokens("{unit.serialNo}").Single();
        Assert.Equal("unit.serialNo", unknown.Token);
        Assert.Equal("unit.serial", unknown.Suggestion);
    }

    [Fact]
    public void Unclosed_segment_marker_is_plain_text()
    {
        var context = ReportTestContext.Sample();
        Assert.Equal("Open [[ SN-1234", ReportTokens.Expand("Open [[ {unit.serial}", context));
    }

    [Fact]
    public void Text_without_braces_comes_back_unchanged()
    {
        var context = ReportTestContext.Sample();
        Assert.Equal("Plain text", ReportTokens.Expand("Plain text", context));
    }

    [Fact]
    public void Optional_segment_markers_are_removed_when_the_text_has_no_token()
    {
        var context = ReportTestContext.Sample();
        Assert.Equal("Draft copy", ReportTokens.Expand("Draft[[ copy]]", context));
    }

    [Fact]
    public void German_culture_prints_dates_and_counts_in_its_own_format()
    {
        var context = ReportTestContext.Sample() with { Now = new DateTime(2030, 1, 15, 8, 5, 0) };
        context.Session.Results.Add(new TestResult { Id = 4, SessionId = 1, TestId = "a", TestName = "A", Status = TestStatus.Pass, SortOrder = 4 });
        context.Session.Results.Add(new TestResult { Id = 5, SessionId = 1, TestId = "b", TestName = "B", Status = TestStatus.Pass, SortOrder = 5 });

        InCulture("de-DE", () =>
        {
            Assert.Equal("02.03.2026", ReportTokens.Expand("{session.testDate}", context));
            Assert.Equal("Montag, 2. März 2026", ReportTokens.Expand("{session.testDateLong}", context));
            Assert.Equal("3", ReportTokens.Expand("{session.passCount}", context));
            Assert.Equal("15.01.2030 08:05", ReportTokens.Expand("{now}", context));
        });
    }

    [Fact]
    public void Page_tokens_survive_expansion_and_split_into_segments()
    {
        var context = ReportTestContext.Sample();
        var expanded = ReportTokens.Expand("Page {page.number} of {page.count}, {site.name}", context);
        Assert.Equal("Page {page.number} of {page.count}, Riverside Imaging", expanded);

        var segments = ReportTokens.Segments(expanded);
        Assert.Equal(
            new[] { TextSegmentKind.Text, TextSegmentKind.PageNumber, TextSegmentKind.Text, TextSegmentKind.PageCount, TextSegmentKind.Text },
            segments.Select(s => s.Kind));
        Assert.Equal(
            new[] { "Page ", "{page.number}", " of ", "{page.count}", ", Riverside Imaging" },
            segments.Select(s => s.Text));
    }

    [Fact]
    public void Page_tokens_inside_a_segment_are_kept()
    {
        var context = ReportTestContext.Sample();
        Assert.Equal("Page {page.number}", ReportTokens.Expand("[[Page {page.number}]]", context));
    }
}
