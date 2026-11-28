using Olympus.Tools.XsecGen;

// XsecGen: regenerates Olympus.Simulation/Resources/xcom.bin from the NIST XCOM 3.1 data files.
// Usage: XsecGen --xcom <dir with MDATX3.nnn and ATWTS.DAT> --date yyyy-MM-dd --out <file> [--muen <dir with NISTIR 5632 zNN.html>] [--z 1-100]
return Cli.Run(args, Console.Out, Console.Error);

namespace Olympus.Tools.XsecGen
{
    /// <summary>Command-line front end; all output goes to the injected writers.</summary>
    internal static class Cli
    {
        private const int MaxZ = 100;

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                TableGenerator.Run(ParseArgs(args), output);
                return 0;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or FormatException or KeyNotFoundException or InvalidOperationException or OverflowException)
            {
                error.WriteLine("XsecGen: " + ex.Message);
                error.WriteLine("Usage: XsecGen --xcom <dir> --date yyyy-MM-dd --out <file> [--muen <dir>] [--z 1-100 | --z 1,8,82]");
                return 1;
            }
        }

        internal static GeneratorOptions ParseArgs(string[] args)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < args.Length; i += 2)
            {
                if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
                    throw new ArgumentException($"Expected '--name value' pairs, got '{args[i]}'.");
                map[args[i][2..]] = args[i + 1];
            }
            string Required(string key) => map.TryGetValue(key, out var v) ? v : throw new ArgumentException($"Missing --{key}.");
            return new GeneratorOptions(
                Required("xcom"),
                map.GetValueOrDefault("muen"),
                Required("out"),
                Required("date"),
                ParseZ(map.GetValueOrDefault("z") ?? $"1-{MaxZ}"));
        }

        private static int[] ParseZ(string spec)
        {
            var list = new List<int>();
            foreach (string part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string[] range = part.Split('-');
                int lo = int.Parse(range[0], System.Globalization.CultureInfo.InvariantCulture);
                int hi = range.Length > 1 ? int.Parse(range[1], System.Globalization.CultureInfo.InvariantCulture) : lo;
                if (lo < 1 || hi > MaxZ || hi < lo) throw new ArgumentException($"Atomic numbers must be within 1-{MaxZ}: '{part}'.");
                for (int z = lo; z <= hi; z++) list.Add(z);
            }
            return list.Distinct().ToArray();
        }
    }
}
