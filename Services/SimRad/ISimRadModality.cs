using System.Threading;
using System.Threading.Tasks;
using Olympus.Simulation.Phantoms.Anatomy;
using Olympus_2.Models.SimMed;

namespace Olympus_2.Services.SimRad;

/// <summary>
/// One imaging modality of Sim Rad (architecture D162): makes the images of a Sim Med order for its DICOM modality code (an
/// <see cref="ImagingStudy.Modality"/>: "CT", "DX", "MR", "US"). <see cref="SimRadImaging"/> picks the modality and runs it off the
/// simulation thread; a modality writes its series into the job's empty folder and returns where it is.
/// </summary>
public interface ISimRadModality
{
    /// <summary>The DICOM modality code of the studies this modality images.</summary>
    string Modality { get; }

    /// <summary>Makes the images, or returns null when it cannot; <paramref name="cancellationToken"/> fires at Sim Med's time-out.</summary>
    Task<SimImagingResult?> MakeAsync(SimRadJob job, CancellationToken cancellationToken);
}

/// <summary>What a modality gets: Sim Med's request, the anatomy to image and the (new, empty) folder for its series.</summary>
public sealed record SimRadJob(SimImagingRequest Request, AnatomicalPhantom Anatomy, string OutputFolder);
