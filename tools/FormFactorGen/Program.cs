using System.Globalization;
using Olympus.Simulation.Reference;
using Olympus.Tools.FormFactorGen;

// FormFactorGen: regenerates Olympus.Simulation/Resources/scattering-factors.bin from xraylib's data/FF.dat and data/SF.dat
// (Hubbell et al. 1975 tabulation). Raw files stay outside the repository.
// Usage: FormFactorGen --data <dir with FF.dat and SF.dat> --date yyyy-MM-dd --out <file>
return Cli.Run(args, Console.Out, Console.Error);

namespace Olympus.Tools.FormFactorGen
{
    /// <summary>Command-line front end; all output goes to the injected writers.</summary>
    internal static class Cli
    {
        /// <summary>Source tag written into the file header.</summary>
        public const string SourceTag = "Hubbell et al. 1975 F(x,Z) and S(x,Z) via xraylib data/FF.dat, data/SF.dat (commit 17c3e72), retrieved 2026-11-15";

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                var map = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int i = 0; i < args.Length; i += 2)
                {
                    if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
                        throw new ArgumentException($"Expected '--name value' pairs, got '{args[i]}'.");
                    map[args[i][2..]] = args[i + 1];
                }
                string Required(string key) => map.TryGetValue(key, out var v) ? v : throw new ArgumentException($"Missing --{key}.");
                string date = Required("date");
                if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    throw new ArgumentException($"Generation date '{date}' is not yyyy-MM-dd.");
                string dir = Required("data");
                Generator.Run(File.ReadAllText(Path.Combine(dir, "FF.dat")), File.ReadAllText(Path.Combine(dir, "SF.dat")), date, Required("out"), output);
                return 0;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or FormatException or KeyNotFoundException or InvalidOperationException or OverflowException)
            {
                error.WriteLine("FormFactorGen: " + ex.Message);
                error.WriteLine("Usage: FormFactorGen --data <dir with FF.dat and SF.dat> --date yyyy-MM-dd --out <file>");
                return 1;
            }
        }
    }

    /// <summary>Parses xraylib's FF.dat / SF.dat (per element: a node count, then rows "x value d2y") and writes scattering-factors.bin.</summary>
    internal static class Generator
    {
        /// <summary>Elements written (xraylib tabulates Z 1-100 in order).</summary>
        public const int MaxZ = 100;

        /// <summary>Writes the file; returns the payload SHA-256 (hex) and writes it to a .sha256 file next to the output.</summary>
        public static string Run(string ffText, string sfText, string date, string outFile, TextWriter log)
        {
            List<(double[] X, double[] Y)> ff = ParseBlocks(ffText, "FF.dat"), sf = ParseBlocks(sfText, "SF.dat");
            int n = Math.Min(MaxZ, Math.Min(ff.Count, sf.Count));
            var records = new List<ScatteringFactorRecord>();
            for (int z = 1; z <= n; z++)
            {
                records.Add(new ScatteringFactorRecord(z, ff[z - 1].X, ff[z - 1].Y, sf[z - 1].X, sf[z - 1].Y));
                log.WriteLine(FormattableString.Invariant($"Z={z,3}  F nodes={ff[z - 1].X.Length,3} (F(0)={ff[z - 1].Y[0]:G5})  S nodes={sf[z - 1].X.Length,3} (S(max)={sf[z - 1].Y[^1]:G5})"));
            }
            byte[] sha;
            using (var stream = new MemoryStream())
            {
                sha = ScatteringFactorFormat.Write(stream, Cli.SourceTag, date, records);
                File.WriteAllBytes(outFile, stream.ToArray());
            }
            string hex = Convert.ToHexString(sha);
            File.WriteAllText(outFile + ".sha256", hex + "\n");
            log.WriteLine($"Wrote {records.Count} elements to {outFile}; payload SHA-256 {hex}.");
            return hex;
        }

        /// <summary>Splits a file into element blocks; a node whose x does not exceed the previous one is dropped (strictly ascending x).</summary>
        internal static List<(double[] X, double[] Y)> ParseBlocks(string text, string name)
        {
            string[] tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var blocks = new List<(double[], double[])>();
            int t = 0;
            while (t < tokens.Length)
            {
                int count = int.Parse(tokens[t++], CultureInfo.InvariantCulture);
                if (count < 2 || t + 3 * count > tokens.Length) throw new InvalidDataException($"{name}: block {blocks.Count + 1} declares {count} nodes but the file ends.");
                var xs = new List<double>();
                var ys = new List<double>();
                for (int i = 0; i < count; i++)
                {
                    double x = double.Parse(tokens[t], CultureInfo.InvariantCulture), y = double.Parse(tokens[t + 1], CultureInfo.InvariantCulture);
                    t += 3; // third column: spline second derivatives, not used (Olympus interpolates linearly)
                    if (xs.Count > 0 && !(x > xs[^1])) continue;
                    xs.Add(x);
                    ys.Add(y);
                }
                blocks.Add((xs.ToArray(), ys.ToArray()));
            }
            return blocks;
        }
    }
}
