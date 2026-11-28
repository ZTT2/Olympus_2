using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// A28-01 (WP-33c): the Set-up chrome (Preview Image and Auto Preview, the read-only note, the estimate) is written once and placed by
/// every workspace, and the Physics hints have one wording, so a changed tooltip or hint cannot drift between the four arrangements and
/// the simulated unit's dialog again. Reads the markup under Views.
/// </summary>
public class SetupChromeSharingTests
{
    private static readonly string[] Markup = Directory.GetFiles(Path.Combine(RepoRoot.Find(), "Views"), "*.axaml", SearchOption.AllDirectories);

    private static List<string> FilesWith(string text) =>
        Markup.Where(path => File.ReadAllText(path).Contains(text, StringComparison.Ordinal)).Select(Path.GetFileName).OfType<string>().ToList();

    [Theory]
    [InlineData("A fast, approximate slice of the set-up in about 2 s; never stored (Ctrl+P)")]
    [InlineData("Runs Preview Image again 600 ms after each change (saved for your account)")]
    [InlineData("A new Draft with the same settings, to change and acquire")]
    [InlineData("Text=\"Duplicate to Change…\"")]
    [InlineData("<TextBlock Classes=\"GroupLabel\" Text=\"ESTIMATE\" />")]
    public void A_piece_of_the_Set_up_chrome_is_written_in_one_view(string text)
    {
        var files = FilesWith(text);
        Assert.True(files.Count == 1, $"\"{text}\" is in {files.Count} views: {string.Join(", ", files)}");
    }

    [Theory]
    [InlineData("Approximate: the time comes from a short benchmark")]
    [InlineData("Preview is fast and approximate")]
    [InlineData("Monte Carlo is the most faithful")]
    [InlineData("before reconstruction, as a scanner does")]
    [InlineData("bone reading low")]
    [InlineData("noise-free images")]
    [InlineData("A grid in front of the detector")]
    public void A_shared_hint_is_bound_from_its_constant_never_typed_into_a_view(string text)
    {
        var files = FilesWith(text);
        Assert.True(files.Count == 0, $"\"{text}\" is typed into {string.Join(", ", files)}; bind the StudySetupViewModel or StudyScreenViewModel constant");
    }
}
