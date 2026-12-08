using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Olympus_2.Models.Testing.Suites;

// The reader's optional test properties that need more than a plain read: previous ids and the change flag.
public static partial class SuiteJson
{
    /// <summary>The largest change flag a test may have, in percent.</summary>
    public const double MaxChangeFlagPercent = 1000;

    private sealed partial class Reader
    {
        /// <summary>The <c>previousIds</c> of a test; each must follow the id rule. Null when there are none.</summary>
        private List<string>? PreviousIdList(JsonObject t, string path)
        {
            if (Arr(t, path, "previousIds", false) is not { } arr) return null;
            var result = new List<string>();
            for (var i = 0; i < arr.Count; i++)
            {
                var p = $"{path}.previousIds[{i.ToString(CultureInfo.InvariantCulture)}]";
                if (arr[i] is not JsonValue v || v.GetValueKind() != JsonValueKind.String) { Error(p, "Must be a string."); continue; }
                var id = v.GetValue<string>().Trim();
                if (id.Length > MaxId || !IdPattern.IsMatch(id))
                    Error(p, $"The previous id '{id}' must match ^[a-z][A-Za-z0-9]*$ and be at most {MaxId.ToString(CultureInfo.InvariantCulture)} characters.");
                else if (!result.Contains(id, StringComparer.Ordinal)) result.Add(id);
            }

            return result.Count == 0 ? null : result;
        }

        /// <summary>The <c>changeFlagPercent</c> of a test: above 0 and at most <see cref="MaxChangeFlagPercent"/>. Null when absent (10 %).</summary>
        private double? ChangeFlag(JsonObject t, string path)
        {
            var value = Num(t, path, "changeFlagPercent", false);
            if (value is { } percent && (percent <= 0 || percent > MaxChangeFlagPercent))
                Error(path + ".changeFlagPercent", $"Must be above 0 and at most {MaxChangeFlagPercent.ToString(CultureInfo.InvariantCulture)}.");
            return value;
        }
    }
}
