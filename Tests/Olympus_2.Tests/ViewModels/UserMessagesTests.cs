using System.Text.Json;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// A20-20 (WP-74): every screen shows only the messages Olympus wrote itself (the WP-09f rule, now the default for
/// <see cref="UserMessages.For"/>); framework exception text becomes the screen's standard message and goes to the log.
/// </summary>
public class UserMessagesTests
{
    /// <summary>A throw site in an Olympus namespace, as every model and service is.</summary>
    private static void ThrowOwn(Exception e) => throw e;

    private sealed class Probe : ViewModelBase
    {
        public string? Run(Action action) => Attempt(action, "Fallback.");
    }

    [Fact]
    public void Text_thrown_by_Olympus_code_is_shown_as_written()
    {
        var invalid = Assert.Throws<InvalidOperationException>(() => ThrowOwn(new InvalidOperationException("That board no longer exists.")));
        var argument = Assert.Throws<ArgumentException>(() => ThrowOwn(new ArgumentException("Enter a scan setting.")));

        Assert.Equal("That board no longer exists.", UserMessages.For(invalid, "Fallback."));
        Assert.Equal("Enter a scan setting.", UserMessages.For(argument, "Fallback."));
    }

    [Fact]
    public void An_argument_message_written_by_Olympus_is_shown_without_its_parameter_name()
    {
        var argument = Assert.Throws<ArgumentException>(() => ThrowOwn(new ArgumentException("Enter a scan setting.", "r")));
        var range = Assert.Throws<ArgumentOutOfRangeException>(() => ThrowOwn(new ArgumentOutOfRangeException("slice", 9, "Pick a slice of the series.")));

        Assert.Equal("Enter a scan setting.", UserMessages.For(argument, "Fallback."));
        Assert.Equal("Pick a slice of the series.", UserMessages.For(range, "Fallback."));
    }

    [Fact]
    public void The_framework_default_text_of_an_error_thrown_by_Olympus_gets_the_standard_message()
    {
        Exception[] defaults =
        [
            new ArgumentNullException("unit"), new ArgumentNullException(), new ArgumentOutOfRangeException("slice"),
            new ArgumentOutOfRangeException("slice", 9, null), new ObjectDisposedException("Viewer"), new ObjectDisposedException(null),
        ];
        foreach (var e in defaults)
        {
            var thrown = Assert.ThrowsAny<Exception>(() => ThrowOwn(e));
            Assert.Equal("Fallback.", UserMessages.For(thrown, "Fallback."));
        }
    }

    [Fact]
    public void Framework_text_gets_the_standard_message()
    {
        var linq = Assert.Throws<InvalidOperationException>(() => new List<int>().First());
        var parse = Assert.Throws<ArgumentException>(() => Enum.Parse<DayOfWeek>("Someday"));
        var json = Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<int[]>("{ not json"));

        Assert.Equal("Fallback.", UserMessages.For(linq, "Fallback."));
        Assert.Equal("Fallback.", UserMessages.For(parse, "Fallback."));
        Assert.Equal("Fallback.", UserMessages.For(json, "Fallback."));
    }

    [Fact]
    public void Lifecycle_rules_and_our_exception_types_are_shown_wherever_they_come_from()
    {
        Assert.Equal("Rule.", UserMessages.For(new SuiteLifecycleException("Rule."), "Fallback."));
        Assert.Equal("Template rule.", UserMessages.For(new TemplateLifecycleException("Template rule."), "Fallback."));
        Assert.Equal("Not enough space.", UserMessages.For(new Olympus_2.Services.Simulation.SimulationStorageException("Not enough space."), "Fallback."));
    }

    [Fact]
    public void Every_screen_uses_the_rule()
    {
        var probe = new Probe();
        Assert.Equal("Fallback.", probe.Run(() => _ = new List<int>().First()));
        Assert.Equal("That task no longer exists.", probe.Run(() => ThrowOwn(new InvalidOperationException("That task no longer exists."))));
    }

    [Fact]
    public void A_refusal_thrown_by_Olympus_is_shown_and_a_framework_access_error_is_not()
    {
        var refused = Assert.Throws<UnauthorizedAccessException>(() => Olympus_2.Models.CalendarTaskRepository.Approve(1, null!));
        Assert.Equal(Olympus_2.Models.CalendarTaskRepository.ApproveRefusal, UserMessages.For(refused, "Fallback."));
        Assert.Equal("Fallback.", UserMessages.For(new UnauthorizedAccessException("Access to the path 'C:\\x' is denied."), "Fallback."));
    }

    [Fact]
    public void A_framework_file_access_error_gets_the_standard_message()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Opening a folder as a file is an access error only on Windows.");
        var folder = Directory.CreateTempSubdirectory("olympus-um-").FullName;
        try
        {
            var denied = Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(folder, "x"));
            Assert.Equal("Fallback.", UserMessages.For(denied, "Fallback."));
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    [Fact]
    public void A_simulation_job_that_failed_with_text_only_keeps_its_text()
    {
        var failure = Olympus_2.Services.Simulation.SimulationJobs.FailureOf(null, "The run stopped: not enough memory for the phantom.");
        Assert.Equal("The run stopped: not enough memory for the phantom.", UserMessages.For(failure, "Fallback."));
    }
}
