using Olympus_2.Models;

namespace Olympus_2.Tests.Suites;

/// <summary>WP-60 (S15-2): the shared longest-run routine marks the same members as the two private copies it replaced.</summary>
public class LongestRunTests
{
    /// <summary>The routine as SuiteDiff.MovedIds had it before WP-60 (the oracle).</summary>
    private static HashSet<int> OldKeep(List<int> seq)
    {
        var n = seq.Count;
        var len = new int[n];
        var prev = new int[n];
        for (var i = 0; i < n; i++)
        {
            len[i] = 1;
            prev[i] = -1;
            for (var j = 0; j < i; j++)
                if (seq[j] < seq[i] && len[j] + 1 > len[i]) { len[i] = len[j] + 1; prev[i] = j; }
        }

        var best = -1;
        for (var i = 0; i < n; i++) if (best < 0 || len[i] > len[best]) best = i;
        var keep = new HashSet<int>();
        for (var i = best; i >= 0; i = prev[i]) keep.Add(i);
        return keep;
    }

    [Theory]
    [InlineData(new int[0], new int[0])]
    [InlineData(new[] { 0, 1, 2, 3 }, new[] { 0, 1, 2, 3 })]
    [InlineData(new[] { 3, 2, 1, 0 }, new[] { 0 })]                 // all runs one long: the first index
    [InlineData(new[] { 1, 0, 2, 3 }, new[] { 0, 2, 3 })]
    [InlineData(new[] { 0, 2, 1, 3 }, new[] { 0, 1, 3 })]           // values 0, 2, 3 are the run (indexes 0, 1, 3)
    [InlineData(new[] { 2, 3, 0, 1 }, new[] { 0, 1 })]              // runs 2, 3 and 0, 1 are equally long: the first
    public void It_marks_the_first_longest_increasing_run(int[] values, int[] expectedIndexes)
    {
        var marked = LongestRun.Mark(values);
        Assert.Equal(values.Length, marked.Length);
        Assert.Equal(expectedIndexes, Enumerable.Range(0, marked.Length).Where(i => marked[i]).ToArray());
    }

    [Fact]
    public void It_agrees_with_the_old_routine_on_every_permutation_of_up_to_seven_items()
    {
        for (var n = 0; n <= 7; n++)
            foreach (var permutation in Permutations(Enumerable.Range(0, n).ToArray()))
            {
                var marked = LongestRun.Mark(permutation);
                var old = OldKeep(permutation.ToList());
                Assert.Equal(old.OrderBy(i => i), Enumerable.Range(0, n).Where(i => marked[i]));
            }
    }

    [Fact]
    public void It_agrees_with_the_old_routine_on_sequences_with_repeated_values()
    {
        var random = new Random(60);
        for (var round = 0; round < 500; round++)
        {
            var values = Enumerable.Range(0, random.Next(0, 12)).Select(_ => random.Next(0, 6)).ToArray();
            var marked = LongestRun.Mark(values);
            Assert.Equal(OldKeep(values.ToList()).OrderBy(i => i), Enumerable.Range(0, values.Length).Where(i => marked[i]));
        }
    }

    private static IEnumerable<int[]> Permutations(int[] items)
    {
        if (items.Length <= 1) { yield return items; yield break; }
        for (var i = 0; i < items.Length; i++)
        {
            var rest = items.Where((_, k) => k != i).ToArray();
            foreach (var tail in Permutations(rest)) yield return [items[i], .. tail];
        }
    }
}
