using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Shielding;

/// <summary>When a barrier was inspected (Phase 8 of the shielding verification plan).</summary>
public static class InspectionStages
{
    public const string BeforeDrywall = "Before drywall";
    public const string DuringConstruction = "During construction";
    public const string Final = "Final";

    public static readonly IReadOnlyList<string> All = new[] { BeforeDrywall, DuringConstruction, Final };
}

/// <summary>The answer to one inspection item.</summary>
public static class InspectionItemResults
{
    public const string Pass = "Pass";
    public const string Fail = "Fail";
    public const string NotApplicable = "N/A";

    public static readonly IReadOnlyList<string> All = new[] { Pass, Fail, NotApplicable };
}

/// <summary>The fixed inspection checklist: a stable code (stored) and the label shown.</summary>
public static class InspectionItems
{
    public const string Labelling = "labelling";
    public const string Seams = "seams";
    public const string Penetrations = "penetrations";
    public const string Frames = "frames";
    public const string Height = "height";
    public const string Continuity = "continuity";

    public sealed record Item(string Code, string Name, string Hint);

    public static readonly IReadOnlyList<Item> All = new[]
    {
        new Item(Labelling, "Labelling and observed thickness", "Sheets labelled with their lead thickness; the thickness seen matches the specification."),
        new Item(Seams, "Seams overlapped", "Joints between sheets overlap or are backed by strips (at least 13 mm / ½ in)."),
        new Item(Penetrations, "Penetrations backed", "Outlets, pipes, ducts and fixings through the barrier are backed with shielding."),
        new Item(Frames, "Door and window frames", "Frames are lined and lap the wall shielding; doors and glazing match the specification."),
        new Item(Height, "Height", "The shielding reaches the inspection height."),
        new Item(Continuity, "Floor and ceiling continuity", "No gap at the floor, or at the ceiling or deck where shielding continues above.")
    };

    public static Item? Find(string? code) => All.FirstOrDefault(i => i.Code == code);

    /// <summary>The item's place in <see cref="All"/>, which is the order its rows are stored and shown in; -1 for an unknown code.</summary>
    public static int IndexOf(string? code)
    {
        for (var i = 0; i < All.Count; i++)
            if (All[i].Code == code) return i;
        return -1;
    }
}

/// <summary>How a barrier was checked for voids.</summary>
public static class VoidTestMethods
{
    public const string CheckSourceScan = "Scan with check source";
    public const string XRay = "X-ray";
    public const string Visual = "Visual";

    public static readonly IReadOnlyList<string> All = new[] { CheckSourceScan, XRay, Visual };
}

/// <summary>How much of a barrier the void test covered.</summary>
public static class VoidTestCoverages
{
    public const string Full = "Full";
    public const string SeamsJointsPenetrations = "Seams, joints and penetrations";
    public const string Spot = "Spot";

    public static readonly IReadOnlyList<string> All = new[] { Full, SeamsJointsPenetrations, Spot };
}

/// <summary>The outcome of a barrier's void test as entered (any recorded void makes it Fail).</summary>
public static class VoidTestResults
{
    public const string Pass = VerificationResults.Pass;
    public const string Fail = VerificationResults.Fail;
    public const string NotTested = VerificationResults.NotTested;

    public static readonly IReadOnlyList<string> All = new[] { NotTested, Pass, Fail };
}

/// <summary>What a verification photo belongs to.</summary>
public static class PhotoOwnerKinds
{
    public const string Verification = "Verification";
    public const string Point = "Point";
    public const string Inspection = "Inspection";
    public const string Void = "Void";

    public static readonly IReadOnlyList<string> All = new[] { Verification, Point, Inspection, Void };
}

/// <summary>One answered item of a barrier's inspection checklist (see <see cref="InspectionItems"/>).</summary>
public sealed class ShieldingInspectionItem
{
    public int? Id { get; set; }
    public int VerificationId { get; set; }
    public string BarrierKey { get; set; } = string.Empty;

    /// <summary>See <see cref="InspectionItems"/>.</summary>
    public string ItemCode { get; set; } = string.Empty;

    public string? ItemName { get; set; }

    /// <summary>See <see cref="InspectionItemResults"/>; null = not answered.</summary>
    public string? Result { get; set; }

    public string? Notes { get; set; }
    public int SortOrder { get; set; }

    public bool IsAnswered => !string.IsNullOrWhiteSpace(Result);
    public bool HasContent => IsAnswered || !string.IsNullOrWhiteSpace(Notes);
    public string Label => ItemName ?? InspectionItems.Find(ItemCode)?.Name ?? ItemCode;
}

/// <summary>A gap found in a barrier's shielding (even where its thickness is sufficient). Any void fails the barrier.</summary>
public sealed class ShieldingVoid
{
    public int? Id { get; set; }
    public int VerificationId { get; set; }

    /// <summary>Stable across saves (rows are replaced): photos and the void's follow-up refer to it.</summary>
    public string VoidKey { get; set; } = NewKey();

    public string BarrierKey { get; set; } = string.Empty;

    /// <summary>"V1", "V2" … unless the user names it.</summary>
    public string? Label { get; set; }

    /// <summary>Floorplan position of the ✕ marker, metres (null for listed barriers).</summary>
    public double? X { get; set; }
    public double? Y { get; set; }

    /// <summary>Height above the floor, metres.</summary>
    public double? HeightAboveFloor { get; set; }

    public string? Description { get; set; }

    /// <summary>The reading over the void, in the verification's reading unit.</summary>
    public double? Reading { get; set; }

    /// <summary>Approximate size as typed (e.g. "5 × 20 mm").</summary>
    public string? ApproximateSize { get; set; }

    public string? Notes { get; set; }
    public int SortOrder { get; set; }

    public static string NewKey() => Guid.NewGuid().ToString("N");

    public string DisplayName(int index) =>
        string.IsNullOrWhiteSpace(Label) ? $"V{(index + 1).ToString(CultureInfo.CurrentCulture)}" : Label!;
}

/// <summary>
/// A photo attached to a verification, a measurement point, an inspection item or a void. The file lives under
/// <c>Assets/Shielding/Verifications/&lt;id&gt;/</c> and <see cref="FilePath"/> is portable (architecture.md §5.5).
/// </summary>
public sealed class ShieldingVerificationPhoto
{
    public int? Id { get; set; }
    public int VerificationId { get; set; }

    /// <summary>See <see cref="PhotoOwnerKinds"/>.</summary>
    public string OwnerKind { get; set; } = PhotoOwnerKinds.Verification;

    /// <summary>The barrier of a point, inspection item or void; null for the verification.</summary>
    public string? BarrierKey { get; set; }

    /// <summary>The point's <c>PointKey</c>, the inspection item code or the void's <c>VoidKey</c>; null for the verification.</summary>
    public string? OwnerKey { get; set; }

    /// <summary>Portable path under the asset folder (<c>GlobalConfig.ToStoredAssetPath</c>).</summary>
    public string FilePath { get; set; } = string.Empty;

    public string? Caption { get; set; }
    public int SortOrder { get; set; }
    public DateTime? AddedDate { get; set; }

    public bool BelongsTo(string kind, string? barrierKey, string? ownerKey) =>
        OwnerKind == kind && (kind == PhotoOwnerKinds.Verification || (BarrierKey == barrierKey && OwnerKey == ownerKey));
}
