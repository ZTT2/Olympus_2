using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Olympus_2.Models.SimMed;

/// <summary>A study the team can send the simulated patient for (Run, Resus bay › Door to CT).</summary>
public sealed record ImagingStudy(string Key, string Name, string Modality, string BodyPart,
    SimImagingRegion Region = SimImagingRegion.WholeBody, bool WithContrast = false);

public static class ImagingStudies
{
    public static readonly IReadOnlyList<ImagingStudy> All =
    [
        new("ct-head", "CT head without contrast", "CT", "Head", SimImagingRegion.Head),
        new("cta-head-neck", "CT angiogram head and neck", "CT", "Head and neck", SimImagingRegion.HeadAndNeck, true),
        new("ct-trauma", "CT trauma series", "CT", "Whole body", SimImagingRegion.WholeBody, true),
        new("ctpa", "CT pulmonary angiogram", "CT", "Chest", SimImagingRegion.Chest, true),
        new("ct-abdomen", "CT abdomen and pelvis with contrast", "CT", "Abdomen and pelvis", SimImagingRegion.AbdomenAndPelvis, true),
        new("ct-abdomen-nc", "CT abdomen and pelvis without contrast", "CT", "Abdomen and pelvis", SimImagingRegion.AbdomenAndPelvis),
        new("cxr", "Chest X-ray, portable", "DX", "Chest", SimImagingRegion.Chest),
        new("cxr-pa-lat", "Chest X-ray, PA and lateral", "DX", "Chest", SimImagingRegion.Chest),
        new("pelvis-xr", "Pelvis X-ray", "DX", "Pelvis", SimImagingRegion.Pelvis),
        new("mri-stroke", "MRI brain, stroke protocol", "MR", "Head", SimImagingRegion.Head),
        new("mri-abdomen", "MRI abdomen and pelvis without contrast", "MR", "Abdomen and pelvis", SimImagingRegion.AbdomenAndPelvis),
        new("mri-chest", "MRI chest without contrast", "MR", "Chest", SimImagingRegion.Chest),
        new("fast", "FAST ultrasound", "US", "Abdomen", SimImagingRegion.AbdomenAndPelvis),
    ];

    public static ImagingStudy? Find(string key) => All.FirstOrDefault(s => s.Key == key);
}

/// <summary>Where an imaging order is.</summary>
public enum ImagingOrderStatus { Ordered, OnTable, ImagesReady, NoImagesYet }

/// <summary>One study the team ordered during a run.</summary>
public sealed class ImagingOrder(int id, ImagingStudy study, double orderedAt)
{
    /// <summary>Seconds from order to the patient being on the table, and from there to images.</summary>
    public const double ToTableSeconds = 60, ScanSeconds = 120;

    public int Id { get; } = id;
    public ImagingStudy Study { get; } = study;
    public double OrderedAt { get; } = orderedAt;
    public ImagingOrderStatus Status { get; internal set; } = ImagingOrderStatus.Ordered;

    /// <summary>The image set the imaging provider made, once ready (a series reference for the DICOM Viewer).</summary>
    public string? ImagesReference { get; internal set; }

    /// <summary>The provider's short report of what the images show, once ready.</summary>
    public string? Findings { get; internal set; }

    /// <summary>The provider's work while the patient is on the table (null before the scan ends).</summary>
    internal Task<SimImagingResult?>? Making { get; set; }
}
