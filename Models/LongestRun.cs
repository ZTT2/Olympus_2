using System.Collections.Generic;

namespace Olympus_2.Models;

/// <summary>
/// The longest increasing run of a sequence, shared by the suite and the template comparisons to tell the items that kept
/// their relative order from the ones that moved.
/// </summary>
internal static class LongestRun
{
    /// <summary>
    /// Marks the members of the first longest strictly increasing run of <paramref name="values"/> (the earliest run when two
    /// are equally long). Quadratic, which is fine for the few dozen tests or blocks of one definition.
    /// </summary>
    public static bool[] Mark(IReadOnlyList<int> values)
    {
        var n = values.Count;
        var length = new int[n];
        var previous = new int[n];
        var best = -1;
        for (var i = 0; i < n; i++)
        {
            length[i] = 1;
            previous[i] = -1;
            for (var j = 0; j < i; j++)
                if (values[j] < values[i] && length[j] + 1 > length[i])
                {
                    length[i] = length[j] + 1;
                    previous[i] = j;
                }
            if (best < 0 || length[i] > length[best]) best = i;
        }

        var inRun = new bool[n];
        for (var k = best; k >= 0; k = previous[k]) inRun[k] = true;
        return inRun;
    }
}
