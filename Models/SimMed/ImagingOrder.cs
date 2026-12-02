using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.SimMed;

/// <summary>A study the team can send the simulated patient for (Run, Resus bay › Door to CT).</summary>
public sealed record ImagingStudy(string Key, string Name, string Modality, string BodyPart);

public static class ImagingStudies
{
    public static readonly IReadOnlyList<ImagingStudy> All =
    [
        new("ct-head", "CT head without contrast", "CT", "Head"),
        new("cta-head-neck", "CT angiogram head and neck", "CT", "Head and neck"),
        new("ct-trauma", "CT trauma series", "CT", "Whole body"),
        new("ctpa", "CT pulmonary angiogram", "CT", "Chest"),
        new("ct-abdomen", "CT abdomen and pelvis with contrast", "CT", "Abdomen and pelvis"),
        new("cxr", "Chest X-ray, portable", "DX", "Chest"),
        new("pelvis-xr", "Pelvis X-ray", "DX", "Pelvis"),
        new("mri-stroke", "MRI brain, stroke protocol", "MR", "Head"),
        new("fast", "FAST ultrasound", "US", "Abdomen"),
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

    /// <summary>The image set the imaging provider made, once ready (a series reference for the DICOM Viewer, later).</summary>
    public string? ImagesReference { get; internal set; }
}

/// <summary>
/// The Sim Rad tie-in: makes the images for an order from a phantom that matches the patient's state. Until Sim Rad has
/// anthropomorphic phantoms the pending provider makes none, and orders end at "no images yet".
/// </summary>
public interface ISimImagingProvider
{
    /// <summary>Images for <paramref name="study"/> of a patient with these complications, or null when none can be made.</summary>
    string? MakeImages(ImagingStudy study, SimPatient patient, IReadOnlyCollection<ComplicationKind> complications);
}

/// <summary>The imaging provider before Sim Rad phantoms exist: never has images.</summary>
public sealed class PendingSimImaging : ISimImagingProvider
{
    public string? MakeImages(ImagingStudy study, SimPatient patient, IReadOnlyCollection<ComplicationKind> complications) => null;
}
