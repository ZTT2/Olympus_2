using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Training;

/// <summary>The machine part a case's cause sits in (SPH.16): drawn on the part picture of the imaging chain.</summary>
public enum MachinePart
{
    Generator,
    Tube,
    Filter,
    Collimator,
    Grid,
    Detector,
    Calibration
}

/// <summary>
/// A question the trainee may ask the simulated service engineer (SPH.17): what it costs in points, the answer, and whether it helps
/// find the cause (the best path asks only the useful ones, cheapest first).
/// </summary>
public sealed record CaseQuestion(string Question, string Answer, int Cost, bool IsUseful);

/// <summary>
/// One Sim Physics case (glossary: training case): the case file the trainee reads first (service log, QC numbers, symptom; SPH.03),
/// the causes to choose from and the answer, the image it shows once revealed, the names that link to CBT (SPH.13), the part the cause
/// sits in (SPH.16), the service engineer's questions (SPH.17) and hints. Built in (<see cref="PhysicsCases.BuiltIn"/>) or made by an
/// instructor with the case builder (SPH.15, <see cref="TrainingCaseStore"/>, <see cref="Id"/> set).
/// </summary>
public sealed record PhysicsCase
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Modality { get; init; }
    public string UnitLabel { get; init; } = string.Empty;
    public string? PhantomLabel { get; init; }
    public string ServiceLog { get; init; } = string.Empty;
    public IReadOnlyList<string> QcNumbers { get; init; } = [];
    public string Symptom { get; init; } = string.Empty;
    public IReadOnlyList<string> Causes { get; init; } = [];
    public required string Answer { get; init; }
    public string Explanation { get; init; } = string.Empty;
    public ArtifactKind Artifact { get; init; }
    public double Strength { get; init; }

    /// <summary>The artifact and test names on the case, each a link to its Physics library section in CBT (SPH.13).</summary>
    public IReadOnlyList<string> Terms { get; init; } = [];

    /// <summary>Words of a test name this case looks like (SPH.01: "uniformity" matches "CT Uniformity").</summary>
    public IReadOnlyList<string> TestPatterns { get; init; } = [];

    public MachinePart Part { get; init; } = MachinePart.Detector;
    public IReadOnlyList<CaseQuestion> Questions { get; init; } = [];
    public IReadOnlyList<string> Hints { get; init; } = [];

    /// <summary>The <c>TrainingCases</c> row of a case made with the case builder; null for a built-in case.</summary>
    public int? Id { get; init; }

    public string? CreatedBy { get; init; }
    public bool IsBuiltIn => Id is null;

    /// <summary>True when <paramref name="cause"/> is this case's answer (case and spaces ignored).</summary>
    public bool IsAnswer(string? cause) => string.Equals(cause?.Trim(), Answer.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>The trainee's result of the service engineer's questions (SPH.17).</summary>
public sealed record QuestionScore(int PointsLeft, int Spent, int BestCost, IReadOnlyList<CaseQuestion> BestPath, int Wasted);

/// <summary>The built-in Sim Physics cases and the rules on cases (pure).</summary>
public static class PhysicsCases
{
    /// <summary>The points a trainee starts the service engineer's questions with.</summary>
    public const int StartPoints = 100;

    public static IReadOnlyList<PhysicsCase> BuiltIn { get; } =
    [
        new()
        {
            Key = "ct-uniformity-bowtie", Title = "CT uniformity after a tube change", Modality = "CT", UnitLabel = "CT 2 · 64-slice",
            PhantomLabel = "Water phantom 20 cm",
            ServiceLog = "Tube replaced 2 weeks ago. Air calibration done the same day. No other work.",
            QcNumbers = ["Water CT number 1 HU (limit ±5)", "Edge − centre 9 HU (limit 5)", "Noise 4.1 HU (baseline 4.0)"],
            Symptom = "The radiologists see a darker centre on head scans.",
            Causes = ["Bowtie filter out of position", "Detector channel failure", "Wrong reconstruction kernel", "Tube arcing"],
            Answer = "Bowtie filter out of position",
            Explanation = "The tube assembly change moved the bowtie filter: the beam at the centre is harder than the calibration expects, " +
                          "so the centre reads low (cupping). Noise and the water CT number are normal. Re-seat the filter, then calibrate again.",
            Artifact = ArtifactKind.Cupping, Strength = 9, Part = MachinePart.Filter,
            Terms = ["CT uniformity", "Cupping", "Beam hardening"], TestPatterns = ["uniformity"],
            Questions =
            [
                new("When was the last service?", "Two weeks ago: the tube was replaced.", 5, true),
                new("Any error codes on the console?", "None.", 10, false),
                new("Was the filter assembly touched?", "It comes off with the tube housing, so yes.", 10, true),
                new("What is the room temperature?", "21 °C, as always.", 5, false)
            ],
            Hints = ["Look at which number fails and which do not.", "What came off the gantry two weeks ago?"]
        },
        new()
        {
            Key = "ct-rings", Title = "Rings on the water phantom", Modality = "CT", UnitLabel = "CT 1 · 16-slice", PhantomLabel = "Water phantom 20 cm",
            ServiceLog = "No service for 5 months. Daily air calibrations stopped 3 weeks ago (the tech left).",
            QcNumbers = ["Water CT number 0 HU (limit ±5)", "Edge − centre 2 HU (limit 5)", "Artifact check: rings seen"],
            Symptom = "Faint circles in uniform areas, centred on the isocentre.",
            Causes = ["Detector channel out of calibration", "Bowtie filter out of position", "Patient motion", "Low tube output"],
            Answer = "Detector channel out of calibration",
            Explanation = "Rings centred on the isocentre come from one detector channel that reads differently from its neighbours. " +
                          "Daily air calibrations correct the drift; restart them, and call service if the rings stay.",
            Artifact = ArtifactKind.Ring, Strength = 25, Part = MachinePart.Detector,
            Terms = ["Ring artifact", "Air calibration", "CT artifacts"], TestPatterns = ["artifact", "ring"],
            Questions =
            [
                new("When was the last air calibration?", "Three weeks ago.", 5, true),
                new("Any detector error codes?", "One warning: channel gain out of range.", 10, true),
                new("Was the tube replaced?", "No.", 10, false),
                new("Was the table serviced?", "No.", 5, false)
            ],
            Hints = ["Circles centred on the isocentre point at the detector."]
        },
        new()
        {
            Key = "ct-noise", Title = "Noisy images at the usual technique", Modality = "CT", UnitLabel = "CT 3 · 128-slice", PhantomLabel = "Water phantom 20 cm",
            ServiceLog = "mA calibration due last month, not done. Tube has 310,000 scan seconds.",
            QcNumbers = ["Noise 5.4 HU (baseline 4.0, limit +20 %)", "Water CT number 1 HU", "CTDIvol 18 % below the console's value"],
            Symptom = "Images look grainy; the dose measured is lower than the console shows.",
            Causes = ["Low tube output (mA calibration)", "Wrong reconstruction kernel", "Detector channel failure", "Bowtie filter out of position"],
            Answer = "Low tube output (mA calibration)",
            Explanation = "Noise up by a third and measured dose 18 % low point at the tube giving fewer photons than set: the mA " +
                          "calibration has drifted on an ageing tube. Calibrate mA and check the output again.",
            Artifact = ArtifactKind.Noise, Strength = 7, Part = MachinePart.Tube,
            Terms = ["CT noise", "CTDIvol", "Tube output"], TestPatterns = ["noise", "ctdi", "output"],
            Questions =
            [
                new("When was the mA calibration?", "Overdue by a month.", 5, true),
                new("How old is the tube?", "310,000 scan seconds.", 5, true),
                new("Was the kernel changed in the protocol?", "No.", 10, false),
                new("Any error codes?", "None.", 10, false)
            ],
            Hints = ["Compare the measured dose with the console."]
        },
        new()
        {
            Key = "ct-water-offset", Title = "Water reads 8 HU", Modality = "CT", UnitLabel = "CT 2 · 64-slice", PhantomLabel = "Water phantom 20 cm",
            ServiceLog = "Software upgrade last week. Calibration files restored by the engineer.",
            QcNumbers = ["Water CT number 8 HU (limit ±5)", "Edge − centre 1 HU", "Noise 4.0 HU"],
            Symptom = "Kidney cysts measure 12–15 HU and are reported as indeterminate.",
            Causes = ["Water calibration offset", "Bowtie filter out of position", "Low tube output (mA calibration)", "Stationary grid"],
            Answer = "Water calibration offset",
            Explanation = "Every pixel is shifted by the same amount and nothing else changed: the water calibration was restored from " +
                          "an old file. Run the water calibration again.",
            Artifact = ArtifactKind.Offset, Strength = 8, Part = MachinePart.Calibration,
            Terms = ["CT number accuracy", "Water calibration"], TestPatterns = ["ct number", "water", "accuracy"],
            Questions =
            [
                new("What was the last work on the unit?", "A software upgrade; calibration files restored.", 5, true),
                new("Is the room temperature normal?", "Yes.", 5, false),
                new("Any error codes?", "None.", 10, false),
                new("Which calibration files were restored?", "The set from last year.", 10, true)
            ]
        },
        new()
        {
            Key = "dx-grid-lines", Title = "Mobile X-ray after a grid change", Modality = "DX", UnitLabel = "Mobile X-ray · ward 4",
            ServiceLog = "Grid changed 3 weeks ago (cracked frame). Exposure index up 20 % since then.",
            QcNumbers = ["Exposure index 480 (target 400)", "Uniformity 4 % (limit 10 %)", "Grid lines visible on the flat-field image"],
            Symptom = "Fine vertical lines on chest films; technologists raised mAs to get the usual exposure index.",
            Causes = ["Grid upside down or wrong focus distance", "Dead detector line", "Collimator misaligned", "Low tube output"],
            Answer = "Grid upside down or wrong focus distance",
            Explanation = "A grid fitted upside down, or one made for another focus distance, cuts off primary beam toward the edges and " +
                          "shows its lines; the exposure index rises because less beam reaches the panel. Check the grid label and fit.",
            Artifact = ArtifactKind.GridLines, Strength = 30, Part = MachinePart.Grid,
            Terms = ["Grid lines", "Exposure index", "Anti-scatter grid"], TestPatterns = ["grid", "exposure index", "artifact"],
            Questions =
            [
                new("When was the grid changed?", "Three weeks ago.", 5, true),
                new("Which grid was fitted?", "A 100 cm focus grid; the unit is used at 180 cm.", 10, true),
                new("Any generator error codes?", "None.", 10, false),
                new("Was the detector dropped?", "Not that anyone said.", 5, false)
            ],
            Hints = ["When did the exposure index start to rise?"]
        },
        new()
        {
            Key = "dx-dead-line", Title = "A white line across every film", Modality = "DX", UnitLabel = "DX room 2 · wall stand",
            ServiceLog = "Detector dropped by a technologist last Friday. No service since.",
            QcNumbers = ["Uniformity 3 %", "Detector defect map: 1 full row missing", "Exposure index 405 (target 400)"],
            Symptom = "One straight line across every image, at the same place.",
            Causes = ["Dead detector line", "Grid upside down or wrong focus distance", "Collimator misaligned", "Tube arcing"],
            Answer = "Dead detector line",
            Explanation = "A line at the same place on every image is in the detector: a row of the flat panel stopped reading after the " +
                          "drop. Redo the defect map; if the row is still lost, the panel needs repair.",
            Artifact = ArtifactKind.DeadLine, Strength = 120, Part = MachinePart.Detector,
            Terms = ["Detector defects", "Flat-panel detector"], TestPatterns = ["detector", "defect", "artifact"],
            Questions =
            [
                new("Was the detector handled or dropped?", "Yes, dropped last Friday.", 5, true),
                new("Does the line move with the collimator?", "No, it stays put.", 10, true),
                new("Any generator error codes?", "None.", 10, false)
            ]
        },
        new()
        {
            Key = "dx-heel", Title = "One side of the field is darker", Modality = "DX", UnitLabel = "DX room 1 · table",
            ServiceLog = "Collimator replaced last month. Light-field check not recorded.",
            QcNumbers = ["Uniformity 14 % (limit 10 %)", "Light field vs X-ray field: 2.6 cm off (limit 2 % SID)", "Exposure index 410"],
            Symptom = "Abdomen films are darker on one side.",
            Causes = ["Collimator misaligned", "Dead detector line", "Water calibration offset", "Low tube output (mA calibration)"],
            Answer = "Collimator misaligned",
            Explanation = "The X-ray field is off the light field after the collimator change, so one side of the field gets more of the " +
                          "heel and edge of the beam. Realign the collimator and record the light-field check.",
            Artifact = ArtifactKind.Gradient, Strength = 30, Part = MachinePart.Collimator,
            Terms = ["Light field alignment", "Heel effect", "Uniformity"], TestPatterns = ["collimat", "alignment", "light field", "uniformity"],
            Questions =
            [
                new("What was replaced last?", "The collimator, last month.", 5, true),
                new("Was the light-field check done after?", "Not recorded.", 5, true),
                new("Any error codes?", "None.", 10, false),
                new("What is the room temperature?", "22 °C.", 5, false)
            ]
        },
        new()
        {
            Key = "ct-streaks", Title = "Streaks on one scan only", Modality = "CT", UnitLabel = "CT 1 · 16-slice", PhantomLabel = "Water phantom 20 cm",
            ServiceLog = "Tube arc counter up by 14 this month (usually 1 or 2).",
            QcNumbers = ["Water CT number 0 HU", "Edge − centre 1 HU", "One of 20 daily scans had streaks"],
            Symptom = "Now and then a scan shows bright and dark lines through the centre.",
            Causes = ["Tube arcing", "Detector channel out of calibration", "Bowtie filter out of position", "Water calibration offset"],
            Answer = "Tube arcing",
            Explanation = "Streaks on single scans, with a rising arc counter, point at the tube spitting: a short loss of output during " +
                          "one view. The tube is near its end; plan a replacement.",
            Artifact = ArtifactKind.Streak, Strength = 60, Part = MachinePart.Tube,
            Terms = ["Streak artifact", "Tube arcing"], TestPatterns = ["streak", "artifact"],
            Questions =
            [
                new("What does the arc counter show?", "14 arcs this month.", 5, true),
                new("Is it every scan?", "No, one in twenty.", 5, true),
                new("Was the table serviced?", "No.", 10, false)
            ]
        }
    ];

    /// <summary>The case with <paramref name="key"/> among <paramref name="cases"/> (the built-in ones when null).</summary>
    public static PhysicsCase? Find(string? key, IEnumerable<PhysicsCase>? cases = null) =>
        key is null ? null : (cases ?? BuiltIn).FirstOrDefault(c => c.Key == key);

    /// <summary>
    /// The case that looks like a failed test (SPH.01): the first case of the test's modality family whose patterns are in the test name;
    /// null when none fits. CT and the planar X-ray modalities (DX, CR, RF, mobile) are matched within their family.
    /// </summary>
    public static PhysicsCase? LookAlikeFor(string? testName, string? modality, IEnumerable<PhysicsCase>? cases = null)
    {
        if (string.IsNullOrWhiteSpace(testName)) return null;
        var family = Family(modality);
        if (family is null && !string.IsNullOrWhiteSpace(modality)) return null; // MR, US, NM …: no cases yet
        return (cases ?? BuiltIn).FirstOrDefault(c =>
            (family is null || Family(c.Modality) == family)
            && c.TestPatterns.Any(p => testName.Contains(p, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>"CT" or "XR" for the modalities Sim Physics has cases for; null for any other.</summary>
    public static string? Family(string? modality) => modality?.Trim().ToUpperInvariant() switch
    {
        "CT" => "CT",
        "DX" or "CR" or "RF" or "XR" or "X-RAY" or "MOBILE" or "FLUORO" or "RAD" => "XR",
        _ => null
    };

    /// <summary>
    /// Scores the service engineer's questions (SPH.17): points left from <see cref="StartPoints"/>, points wasted on questions that do
    /// not help, and the best path (every useful question, cheapest first) with its cost.
    /// </summary>
    public static QuestionScore ScoreQuestions(PhysicsCase physicsCase, IEnumerable<CaseQuestion> asked)
    {
        ArgumentNullException.ThrowIfNull(physicsCase);
        var list = asked.Distinct().ToList();
        var spent = list.Sum(q => q.Cost);
        var best = physicsCase.Questions.Where(q => q.IsUseful).OrderBy(q => q.Cost).ToList();
        return new QuestionScore(Math.Max(0, StartPoints - spent), spent, best.Sum(q => q.Cost), best,
            list.Where(q => !q.IsUseful).Sum(q => q.Cost));
    }

    /// <summary>The label of a machine part on the part picture.</summary>
    public static string PartLabel(MachinePart part) => part switch
    {
        MachinePart.Generator => "Generator",
        MachinePart.Tube => "X-ray tube",
        MachinePart.Filter => "Filter (bowtie or added filtration)",
        MachinePart.Collimator => "Collimator",
        MachinePart.Grid => "Anti-scatter grid",
        MachinePart.Detector => "Detector",
        _ => "Calibration data (software, no part)"
    };

    /// <summary>Where the part sits in the imaging chain, in a sentence (the part picture's caption).</summary>
    public static string PartWhere(MachinePart part) => part switch
    {
        MachinePart.Generator => "Feeds the tube its kV and mA; in the cabinet or the gantry's rotating side.",
        MachinePart.Tube => "Makes the beam; at the top of the chain, inside the tube housing.",
        MachinePart.Filter => "Right after the tube window: shapes and hardens the beam before the collimator.",
        MachinePart.Collimator => "Below the filter: its blades set the field size and the light field.",
        MachinePart.Grid => "Between the patient and the detector: lets the primary beam through and stops scatter.",
        MachinePart.Detector => "At the end of the chain: turns the beam that reaches it into the image.",
        _ => "Not a part: the tables the unit uses to correct the detector's readings."
    };

    /// <summary>The Resources component catalogue that holds models of a part (SPH.16), or null when no catalogue has it.</summary>
    public static ReferenceComponentKind? CatalogueOf(MachinePart part) =>
        part is MachinePart.Detector ? ReferenceComponentKind.XrayDetector : null;  // the Collimator catalogue holds NM collimators
}
