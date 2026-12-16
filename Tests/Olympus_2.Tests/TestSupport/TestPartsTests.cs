using System.Reflection;
using Olympus_2.Data;
using Olympus_2.Tests.Ui;

namespace Olympus_2.Tests.TestSupport;

/// <summary>The tests that are split into parts (<see cref="TestParts"/>) check together what the whole test checked.</summary>
public sealed class TestPartsTests
{
    /// <summary>Not pages of the sidebar: the sign-in page, the shell itself and the unlock page.</summary>
    private static readonly ApplicationPageNames[] NotSidebarPages = [ApplicationPageNames.Login, ApplicationPageNames.Home, ApplicationPageNames.UnlockDatabase];

    /// <summary>Sidebar pages that the page list never had. Take one out when it goes in the list; a new page goes in the list, not here.</summary>
    private static readonly ApplicationPageNames[] NeverListed =
        [ApplicationPageNames.DailyQc, ApplicationPageNames.HealthSystems, ApplicationPageNames.Logbook, ApplicationPageNames.ServiceAgreements];

    private static List<(MethodInfo Method, string Test, int Part, int Parts)> SplitMethods() =>
        typeof(TestPartsTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => TestParts.Parse(m.Name) is not null)
            .Select(m => (m, $"{m.DeclaringType!.FullName}.{TestParts.Parse(m.Name)!.Value.Test}", TestParts.Parse(m.Name)!.Value.Part, TestParts.Parse(m.Name)!.Value.Parts))
            .ToList();

    [Fact]
    public void Every_part_of_a_split_test_is_there_once_and_runs()
    {
        var tests = SplitMethods().GroupBy(m => m.Test).ToList();
        Assert.NotEmpty(tests);
        foreach (var test in tests)
        {
            var parts = Assert.Single(test.Select(m => m.Parts).Distinct());
            Assert.True(Enumerable.Range(1, parts).SequenceEqual(test.Select(m => m.Part).Order()), $"{test.Key}: the parts are {string.Join(", ", test.Select(m => m.Part).Order())} of {parts}");
            foreach (var (method, _, part, _) in test)
            {
                var fact = method.GetCustomAttributes().OfType<FactAttribute>().SingleOrDefault();
                Assert.True(fact is { Skip: null, Explicit: false }, $"{test.Key}: part {part} does not run");

                // A theory gets its rows from its member data: they must be those of the part in its name.
                if (method.GetParameters().Length == 0) continue;
                var data = Assert.Single(method.GetCustomAttributes<MemberDataAttribute>());
                Assert.Equal(new object?[] { part, parts }, data.Arguments);
            }
        }
    }

    [Fact]
    public void The_parts_hold_every_case_once_however_long_the_list_is()
    {
        for (var count = 0; count <= 60; count++)
        for (var parts = 1; parts <= 15; parts++)
        {
            var all = Enumerable.Range(0, count).ToList();
            Assert.Equal(all, Enumerable.Range(1, parts).SelectMany(part => TestParts.Of(all, part, parts)).Order());
        }
    }

    [Fact]
    public void A_new_page_must_be_in_the_list_that_the_page_tests_share_out()
    {
        var listed = PageScreenshotTests.Pages.Select(p => p.Page).ToList();
        Assert.Equal(listed.Count, listed.Distinct().Count());
        Assert.Equal(Enum.GetValues<ApplicationPageNames>().Except(NotSidebarPages).Except(NeverListed).Order(), listed.Order());
    }
}
