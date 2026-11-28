using Olympus.Simulation.Physics.Ct;
using Olympus.Tools.IrStrengthCal;

// IrStrengthCal: regenerates Olympus.Simulation/Resources/kernels/ir-strength.json (plan step 5.9c).
// Usage: IrStrengthCal --out <file> [--threads N] [--unit generic-ct-64@1] [--groups regular,fine-noise,...] [--profile safire|admire] [--merge <table.json>]
//        | --refit <table.json> --out <file>
return Cli.Run(args, Console.Out, Console.Error);

namespace Olympus.Tools.IrStrengthCal
{
    /// <summary>Command-line front end; all output goes to the injected writers.</summary>
    internal static class Cli
    {
        private const string Usage = "Usage: IrStrengthCal --out <file> [--threads N] [--unit generic-ct-64@1] [--groups regular,fine-noise,vascular-lung,quantitative] [--profile safire|admire] [--merge <table.json>]"
            + " | IrStrengthCal --refit <table.json> --out <file>";

        public static int Run(string[] args, TextWriter output, TextWriter error)
        {
            try
            {
                (GeneratorOptions options, string? refit) = ParseArgs(args);
                if (refit is null) StrengthTableGenerator.Run(options, output);
                else StrengthTableGenerator.RunRefit(refit, options.OutputPath, output);
                return 0;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or FormatException or KeyNotFoundException or InvalidOperationException or OverflowException)
            {
                error.WriteLine("IrStrengthCal: " + ex.Message);
                error.WriteLine(Usage);
                return 1;
            }
        }

        internal static (GeneratorOptions Options, string? RefitFrom) ParseArgs(string[] args)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < args.Length; i += 2)
            {
                if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
                    throw new ArgumentException($"Expected '--name value' pairs, got '{args[i]}'.");
                map[args[i][2..]] = args[i + 1];
            }
            string output = map.TryGetValue("out", out var o) ? o : throw new ArgumentException("Missing --out.");
            int threads = map.TryGetValue("threads", out var t) ? int.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : 0;
            if (threads < 0) throw new ArgumentException("--threads must not be negative (0 = all cores).");
            string[]? groups = map.TryGetValue("groups", out var g) ? g.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : null;
            IrProfile profile = map.GetValueOrDefault("profile") switch
            {
                null or "safire" => IrProfile.SafireStyle,
                "admire" => IrProfile.AdmireStyle,
                string other => throw new ArgumentException($"Unknown --profile '{other}' (safire or admire)."),
            };
            return (new GeneratorOptions(output, map.GetValueOrDefault("unit") ?? GeneratorOptions.DefaultUnit, threads, Groups: groups, Profile: profile,
                MergeWith: map.GetValueOrDefault("merge")), map.GetValueOrDefault("refit"));
        }
    }
}
