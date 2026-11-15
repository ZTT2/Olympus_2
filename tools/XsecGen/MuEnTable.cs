using System.Globalization;
using System.Text.RegularExpressions;

namespace Olympus.Tools.XsecGen;

/// <summary>
/// Reads one NISTIR 5632 element page (ElemTab/zNN.html): rows of energy (MeV), mu/rho and mu_en/rho (cm²/g) inside the PRE block.
/// A row starting with a shell label (K, L1, ...) is the above-edge row at the same energy as the row before it.
/// </summary>
internal static partial class MuEnTable
{
    [GeneratedRegex(@"^\s*(?:(?<shell>[KLMNOP][1-7]?)\s+)?(?<e>\d\.\d+E[+-]\d+)\s+(?<mu>\d\.\d+E[+-]\d+)\s+(?<muen>\d\.\d+E[+-]\d+)\s*$")]
    private static partial Regex Row();

    private const double KeVPerMeV = 1000.0;

    /// <summary>
    /// Fewest rows a NISTIR 5632 element page yields up to 1 MeV: the standard grid has 25 rows from 1 keV to 1 MeV (H and O fixtures: 25
    /// each, Pb: 47), and an element with no edge in that range adds none. Hence 25 is the floor.
    /// </summary>
    private const int MinPlausibleRows = 25;

    /// <summary>Energies (keV, edges repeated) and mu_en/rho (cm²/g), up to and including <paramref name="maxKeV"/>.</summary>
    public static (double[] EnergyKeV, double[] MuEn) Parse(string html, string name, double maxKeV)
    {
        int start = html.IndexOf("<PRE>", StringComparison.OrdinalIgnoreCase);
        int end = start < 0 ? -1 : html.IndexOf("</PRE>", start, StringComparison.OrdinalIgnoreCase);
        if (start < 0 || end < 0)
            throw new InvalidDataException($"{name}: no <PRE> table found.");
        var energy = new List<double>();
        var muEn = new List<double>();
        foreach (string line in html[start..end].Split('\n'))
        {
            var m = Row().Match(line.TrimEnd('\r'));
            if (!m.Success) continue;
            double kev = double.Parse(m.Groups["e"].Value, NumberStyles.Float, CultureInfo.InvariantCulture) * KeVPerMeV;
            if (kev > maxKeV * (1 + 1e-9)) break;
            bool edge = m.Groups["shell"].Success;
            if (edge != (energy.Count > 0 && energy[^1] == kev))
                throw new InvalidDataException($"{name}: row at {kev} keV is {(edge ? "an edge without a matching below-edge row" : "a repeated energy without an edge label")}.");
            energy.Add(kev);
            muEn.Add(double.Parse(m.Groups["muen"].Value, NumberStyles.Float, CultureInfo.InvariantCulture));
        }
        // Rows that do not match Row() are skipped, so a changed page layout would silently thin the table: fail loudly instead.
        if (energy.Count < MinPlausibleRows)
            throw new InvalidDataException($"{name}: only {energy.Count} table rows parsed (expected at least {MinPlausibleRows}); the page layout may have changed.");
        return (energy.ToArray(), muEn.ToArray());
    }
}
