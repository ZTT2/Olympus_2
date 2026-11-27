using System.Collections;
using System.Reflection;

namespace Olympus_2.Tests.TestSupport;

/// <summary>
/// Every stored number of a record and of the records it holds, as "path = bits" (A17-07, A19-09): two snapshots are equal only
/// when every number is bit-identical. Stored means a public property with a setter; computed ones are left out.
/// </summary>
internal static class StoredNumberSnapshot
{
    public static List<string> Of(object record, params string[] skip)
    {
        var list = new List<string>();
        Walk(record, record.GetType().Name, list, new HashSet<object>(ReferenceEqualityComparer.Instance), skip.ToHashSet(StringComparer.Ordinal));
        return list;
    }

    private static void Walk(object o, string path, List<string> list, HashSet<object> seen, HashSet<string> skip)
    {
        if (!seen.Add(o)) return;
        foreach (var p in o.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || !p.CanRead || !p.CanWrite || skip.Contains(p.Name)) continue;
            var type = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            var value = p.GetValue(o);
            if (type == typeof(double))
                list.Add($"{path}.{p.Name} = {(value is double d ? BitConverter.DoubleToInt64Bits(d).ToString("X16", System.Globalization.CultureInfo.InvariantCulture) : "null")}");
            else if (value is IEnumerable items and not string)
            {
                var i = 0;
                foreach (var item in items)
                    if (item is not null && IsRecord(item.GetType())) Walk(item, $"{path}.{p.Name}[{i++}]", list, seen, skip);
            }
            else if (value is not null && IsRecord(type)) Walk(value, $"{path}.{p.Name}", list, seen, skip);
        }
    }

    private static bool IsRecord(Type t) => t.IsClass && t.Namespace?.StartsWith("Olympus_2.Models", StringComparison.Ordinal) == true;
}
