using System.Globalization;

namespace Olympus.Tools.XsecGen;

/// <summary>
/// One XCOM 3.1 element data file (MDATX3.nnn) as read by XCOM.f: energies in eV, cross sections in barns/atom.
/// Edge indices are 1-based positions in <see cref="EnergyEv"/> of the above-edge entry (the below-edge entry is the one before it).
/// </summary>
internal sealed record XcomElementFile(
    int Z,
    int[] EdgeIndex,
    string[] EdgeShell,
    double[] EdgeEnergyEv,
    double[] EnergyEv,
    double[] Coherent,
    double[] Incoherent,
    double[] Photoelectric,
    double[][] SubshellEnergyMeV,
    double[][] SubshellPhotoelectric)
{
    /// <summary>
    /// Parses a file. Edge lists are stored in file order, which is descending energy (K first); <see cref="SubshellEnergyMeV"/> is in
    /// ascending energy (segment 0 lies below the lowest edge, the last segment ends at the K edge).
    /// </summary>
    public static XcomElementFile Parse(string text, string name)
    {
        // Some files (e.g. MDATX3.042) end with a DOS end-of-file mark (Ctrl-Z, 0x1A); nothing after it is data.
        int eof = text.IndexOf('\u001A');
        var t = new TokenReader(eof >= 0 ? text[..eof] : text, name);
        int z = t.Int();
        t.Double(); // header atomic weight; XCOM uses ATWTS.DAT instead (see AtomicWeights)
        int edges = t.Int(), points = t.Int();
        int[] index = t.Ints(edges);
        string[] shell = t.Words(edges);
        double[] edgeEv = t.Doubles(edges);
        double[] e = t.Doubles(points), coh = t.Doubles(points), incoh = t.Doubles(points), photo = t.Doubles(points);
        t.Doubles(points); // pair production, nuclear field (zero below 1.022 MeV)
        t.Doubles(points); // pair production, electron field (zero below 2.044 MeV)
        double[][] segE = [], segV = [];
        if (edges > 0)
        {
            int segments = t.Int();
            int[] counts = t.Ints(segments);
            segE = counts.Select(t.Doubles).ToArray();
            segV = counts.Select(t.Doubles).ToArray();
        }
        if (!t.AtEnd)
            throw new InvalidDataException($"{name}: unexpected trailing data.");
        // Energies increase, except that an edge pair can print as one value at 5 significant figures (MDATX3.087 K: 1.01137E+05 twice).
        var aboveEdge = new HashSet<int>(index.Select(i => i - 1));
        for (int i = 1; i < e.Length; i++)
            if (e[i] < e[i - 1] || (e[i] == e[i - 1] && !aboveEdge.Contains(i)))
                throw new InvalidDataException($"{name}: energies are not increasing at index {i}.");
        // The above-edge grid entry normally equals the edge energy; a few files differ by under 1 eV (MDATX3.075 M5: 1822.4 vs 1822.9 eV).
        // XCOM.f itself prints the edge at the listed energy with the values at the listed index, and so does this tool.
        const double EdgeMatchTolerance = 1e-3;
        for (int k = 0; k < edges; k++)
            if (index[k] < 2 || index[k] > points || Math.Abs(e[index[k] - 1] / edgeEv[k] - 1.0) > EdgeMatchTolerance)
                throw new InvalidDataException($"{name}: edge {shell[k]} at {edgeEv[k]} eV does not sit at grid index {index[k]}.");
        return new XcomElementFile(z, index, shell, edgeEv, e, coh, incoh, photo, segE, segV);
    }

    /// <summary>Whitespace-separated token reader for XCOM's fixed-format files (fields there are always blank-separated).</summary>
    private sealed class TokenReader(string text, string name)
    {
        private readonly string[] _tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        private int _pos;

        public bool AtEnd => _pos == _tokens.Length;

        private string Next() =>
            _pos < _tokens.Length ? _tokens[_pos++] : throw new InvalidDataException($"{name}: file ends early.");

        public int Int() => int.Parse(Next(), NumberStyles.Integer, CultureInfo.InvariantCulture);

        public double Double() => double.Parse(Next(), NumberStyles.Float, CultureInfo.InvariantCulture);

        public int[] Ints(int n) => Enumerable.Range(0, n).Select(_ => Int()).ToArray();

        public double[] Doubles(int n) => Enumerable.Range(0, n).Select(_ => Double()).ToArray();

        public string[] Words(int n) => Enumerable.Range(0, n).Select(_ =>
        {
            string w = Next();
            return char.IsLetter(w[0]) ? w : throw new InvalidDataException($"{name}: expected an edge label, found '{w}'.");
        }).ToArray();
    }
}

/// <summary>Atomic weights from XCOM's ATWTS.DAT (a Fortran DATA statement with 100 values, g/mol).</summary>
internal static class AtomicWeights
{
    /// <summary>Number of elements XCOM tabulates.</summary>
    public const int Count = 100;

    /// <summary>Parses ATWTS.DAT; index 0 is Z = 1.</summary>
    public static double[] Parse(string text)
    {
        int open = text.IndexOf('/'), close = text.LastIndexOf('/');
        if (open < 0 || close <= open)
            throw new InvalidDataException("ATWTS.DAT: no DATA list found.");
        var values = new List<double>();
        string[] lines = text[(open + 1)..close].Split('\n');
        if (!string.IsNullOrWhiteSpace(lines[0]))
            throw new InvalidDataException("ATWTS.DAT: expected the values to start on the line after 'DATA ATWTS/'.");
        // Fortran fixed form: each continuation line has a character in column 6 and its data from column 7.
        const int FortranDataColumn = 6;
        foreach (string line in lines.Skip(1))
        {
            string data = line.Length > FortranDataColumn ? line[FortranDataColumn..] : "";
            foreach (string field in data.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                values.Add(double.Parse(field, NumberStyles.Float, CultureInfo.InvariantCulture));
        }
        if (values.Count != Count)
            throw new InvalidDataException($"ATWTS.DAT: expected {Count} atomic weights, found {values.Count}.");
        return values.ToArray();
    }
}
