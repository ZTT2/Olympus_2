using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing;

/// <summary>
/// A chamber and electrometer calibrated together as one system (TEQ.08; <see cref="TestInstrument.PairedInstrumentId"/>): warns
/// when a test uses one of them without its partner. Pure.
/// </summary>
public static class InstrumentPairing
{
    /// <summary>
    /// The warnings for the instruments <paramref name="used"/> in a test (<paramref name="all"/> names the partners): one per
    /// paired instrument whose partner is not used, naming what is used in its place when one of the partner's type is.
    /// </summary>
    public static List<string> Problems(IReadOnlyCollection<TestInstrument> used, IEnumerable<TestInstrument> all)
    {
        var byId = all.Where(i => i.Id is not null).GroupBy(i => i.Id!.Value).ToDictionary(g => g.Key, g => g.First());
        var usedIds = used.Select(i => i.Id).OfType<int>().ToHashSet();
        var problems = new List<string>();
        var reported = new HashSet<(int, int)>();
        foreach (var instrument in used)
        {
            if (instrument.Id is not { } id || instrument.PairedInstrumentId is not { } partnerId || usedIds.Contains(partnerId)) continue;
            if (!reported.Add((id, partnerId))) continue;
            var partner = byId.GetValueOrDefault(partnerId);
            var partnerName = partner?.Label ?? "an instrument no longer in the list";
            var substitute = partner is null
                ? null
                : used.FirstOrDefault(u => u.Id != id && u.Category is not null && u.Category == partner.Category);
            problems.Add(substitute is null
                ? $"{instrument.Name} is calibrated together with {partnerName}, which is not ticked."
                : $"{instrument.Name} is calibrated together with {partnerName}, but this test uses {substitute.Label}: the certificate's factors do not apply to that pairing.");
        }

        return problems;
    }
}
