using System.Text.RegularExpressions;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
///     A number resource (<c>x:Double</c>) bound to a Thickness or CornerRadius property compiles, but Avalonia throws an
///     InvalidCastException when the view is drawn (Site Workspace forecast, 2.83.1). This test finds such bindings in every view.
/// </summary>
public class ResourceTypeTests
{
    private static readonly string[] ThicknessProperties =
        ["Margin", "Padding", "BorderThickness", "CornerRadius"];

    [Fact]
    public void No_number_resource_fills_a_thickness_or_corner_property()
    {
        var root = RepoRoot.Find();
        var doubles = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "Styles"), "*.axaml"))
        foreach (Match m in Regex.Matches(File.ReadAllText(file), "<x:Double x:Key=\"([^\"]+)\""))
            doubles.Add(m.Groups[1].Value);
        Assert.NotEmpty(doubles);

        var property = string.Join('|', ThicknessProperties);
        var binding = new Regex($"\\s({property})=\"\\{{(?:Dynamic|Static)Resource ([A-Za-z0-9_.]+)\\}}\"");
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.axaml", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Split('/').Any(part => part is "bin" or "obj" or ".claude" or ".git")) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            foreach (Match m in binding.Matches(lines[i]))
                if (doubles.Contains(m.Groups[2].Value))
                    problems.Add($"{relative}:{i + 1} {m.Groups[1].Value} uses number resource {m.Groups[2].Value}");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }
}
