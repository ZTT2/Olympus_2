using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>The Standard template reproduces the text of today's test report, page by page, for every fixture session (spec section 4.2).</summary>
public sealed class StandardTemplateGoldenTests
{
    private const string PageMarker = "=== PAGE ===";
    private const int Context = 60;

    [AvaloniaFact]
    public async Task The_standard_template_matches_every_fixture_page_by_page()
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            CultureInfo.CurrentUICulture = new CultureInfo("en-US");

            using var database = TestDatabase.Create(includeSuites: true);
            database.SkipAdminPasswordChange();

            var failures = new List<string>();
            foreach (var fixture in ReportFixtureSessions.Create())
            {
                var layout = ReportTemplateManager.StandardLayout();
                var context = await ReportContextBuilder.CreateAsync(fixture.Site, fixture.Unit, fixture.Session, layout, default);
                context = context with { KeyImages = fixture.Images, Letterhead = fixture.Letterhead };
                var pdf = ReportRenderer.Render(layout, context, new RenderOptions());
                var actual = PdfText.PageTexts(pdf).Select(ReportFixtureText.Normalise).ToList();
                var problem = FirstDifference(fixture.Name, ReadFixturePages(fixture.Name), actual);
                if (problem is not null) failures.Add(problem);
            }

            Assert.True(failures.Count == 0, string.Join(Environment.NewLine + Environment.NewLine, failures));
        }
        finally
        {
            GlobalConfig.currentUser = null;
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    /// <summary>The page header's two lines the text comparison can't see: today's PDF sets the small heading semi-bold with letter spacing and the site line at 8.5 pt.</summary>
    [Fact]
    public void The_standard_template_header_keeps_the_weight_size_and_spacing_of_todays_pdf()
    {
        var header = ReportTemplateManager.StandardLayout().Header
            .SelectMany(b => b.Children?.SelectMany(c => c) ?? new[] { b })
            .Where(b => b.Type == "text").ToList();

        var label = Assert.Single(header, b => b.Str("text") == "MEDICAL PHYSICS TEST REPORT");
        Assert.Equal("small", label.Str("style"));
        Assert.True(label.Flag("semibold"));
        Assert.Equal(0.08, label.Num("letterSpacing"));

        var site = Assert.Single(header, b => b.Str("text") == "{site.name} · {unit.label}");
        Assert.Equal(8.5, site.Num("size"));
    }

    [Fact]
    public void The_standard_template_is_valid_and_its_block_ids_are_unique()
    {
        var layout = ReportTemplateManager.StandardLayout();

        var errors = TemplateValidator.Validate(layout, "Any", null).Where(p => p.Severity == ProblemSeverity.Error).ToList();
        Assert.True(errors.Count == 0, string.Join("; ", errors.Select(e => $"{e.Code} {e.BlockId}: {e.Message}")));

        var ids = layout.Header.Concat(layout.Body).Concat(layout.Footer).SelectMany(Flatten).Select(b => b.Id).ToList();
        Assert.NotEmpty(ids);
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    private static IEnumerable<ReportBlock> Flatten(ReportBlock block) =>
        new[] { block }.Concat(block.Children?.SelectMany(column => column).SelectMany(Flatten) ?? Enumerable.Empty<ReportBlock>());

    private static List<string> ReadFixturePages(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "reports", name + ".txt");
        var pages = new List<string>();
        var current = new List<string>();
        foreach (var line in File.ReadAllLines(path))
        {
            if (line == PageMarker)
            {
                pages.Add(string.Join("\n", current));
                current.Clear();
            }
            else
            {
                current.Add(line);
            }
        }

        pages.Add(string.Join("\n", current));
        return pages.Select(ReportFixtureText.Normalise).ToList();
    }

    private static string? FirstDifference(string name, IReadOnlyList<string> expected, IReadOnlyList<string> actual)
    {
        if (expected.Count != actual.Count)
        {
            var firstPage = Enumerable.Range(0, Math.Min(expected.Count, actual.Count)).FirstOrDefault(i => expected[i] != actual[i], -1);
            var where = firstPage < 0 ? string.Empty : Environment.NewLine + Describe(name, firstPage, expected[firstPage], actual[firstPage]);
            return $"{name}: expected {expected.Count} page(s) but the template made {actual.Count}.{where}";
        }

        for (var page = 0; page < expected.Count; page++)
            if (expected[page] != actual[page])
                return Describe(name, page, expected[page], actual[page]);
        return null;
    }

    private static string Describe(string name, int page, string expected, string actual)
    {
        var length = Math.Min(expected.Length, actual.Length);
        var at = 0;
        while (at < length && expected[at] == actual[at]) at++;
        return $"{name}, page {page + 1}, character {at}:{Environment.NewLine}" +
               $"  expected: ...{Around(expected, at)}...{Environment.NewLine}" +
               $"  actual:   ...{Around(actual, at)}...";
    }

    private static string Around(string text, int at)
    {
        var start = Math.Max(0, at - Context / 2);
        return text.Substring(start, Math.Min(Context, text.Length - start));
    }
}
