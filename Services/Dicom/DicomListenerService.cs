using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using FellowOakDicom;
using FellowOakDicom.Network;
using Microsoft.Extensions.Logging;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// One association of the <see cref="DicomListener"/> (fo-dicom makes one per connection): checks the called AE title, accepts the
/// image storage SOP classes and Verification, stores each C-STORE through the listener and answers C-ECHO.
/// </summary>
internal sealed partial class DicomListenerService : DicomService, IDicomServiceProvider, IDicomCStoreProvider, IDicomCEchoProvider
{
    /// <summary>The image storage SOP classes accepted: CT, MR, DX/CR/MG, RF/XA, US, secondary capture, enhanced CT/MR and a few more.</summary>
    internal static readonly IReadOnlySet<DicomUID> StorageClasses = new HashSet<DicomUID>
    {
        DicomUID.CTImageStorage,
        DicomUID.EnhancedCTImageStorage,
        DicomUID.MRImageStorage,
        DicomUID.EnhancedMRImageStorage,
        DicomUID.ComputedRadiographyImageStorage,
        DicomUID.DigitalXRayImageStorageForPresentation,
        DicomUID.DigitalXRayImageStorageForProcessing,
        DicomUID.DigitalMammographyXRayImageStorageForPresentation,
        DicomUID.DigitalMammographyXRayImageStorageForProcessing,
        DicomUID.BreastTomosynthesisImageStorage,
        DicomUID.XRayAngiographicImageStorage,
        DicomUID.EnhancedXAImageStorage,
        DicomUID.XRayRadiofluoroscopicImageStorage,
        DicomUID.EnhancedXRFImageStorage,
        DicomUID.UltrasoundImageStorage,
        DicomUID.UltrasoundMultiFrameImageStorage,
        DicomUID.SecondaryCaptureImageStorage,
        DicomUID.MultiFrameGrayscaleByteSecondaryCaptureImageStorage,
        DicomUID.MultiFrameGrayscaleWordSecondaryCaptureImageStorage,
        DicomUID.MultiFrameTrueColorSecondaryCaptureImageStorage,
    };

    /// <summary>The transfer syntaxes accepted for images, most preferred first (uncompressed, then lossless, then lossy).</summary>
    private static readonly DicomTransferSyntax[] ImageSyntaxes =
    [
        DicomTransferSyntax.ExplicitVRLittleEndian,
        DicomTransferSyntax.ImplicitVRLittleEndian,
        DicomTransferSyntax.JPEGLSLossless,
        DicomTransferSyntax.JPEG2000Lossless,
        DicomTransferSyntax.JPEGProcess14SV1,
        DicomTransferSyntax.JPEGProcess14,
        DicomTransferSyntax.RLELossless,
        DicomTransferSyntax.JPEGLSNearLossless,
        DicomTransferSyntax.JPEG2000Lossy,
        DicomTransferSyntax.JPEGProcess1,
        DicomTransferSyntax.JPEGProcess2_4,
        DicomTransferSyntax.ExplicitVRBigEndian,
    ];

    private static readonly DicomTransferSyntax[] VerificationSyntaxes =
    [
        DicomTransferSyntax.ExplicitVRLittleEndian,
        DicomTransferSyntax.ImplicitVRLittleEndian,
        DicomTransferSyntax.ExplicitVRBigEndian,
    ];

    public DicomListenerService(INetworkStream stream, Encoding fallbackEncoding, ILogger log, DicomServiceDependencies dependencies)
        : base(stream, fallbackEncoding, log, dependencies)
    {
    }

    private DicomListener? Owner => UserState as DicomListener;

    public Task OnReceiveAssociationRequestAsync(DicomAssociation association)
    {
        if (Owner is not { } owner || !owner.AcceptsCalledAe(association.CalledAE))
        {
            Owner?.CountRejected(association.CallingAE, association.CalledAE);
            return SendAssociationRejectAsync(DicomRejectResult.Permanent, DicomRejectSource.ServiceUser, DicomRejectReason.CalledAENotRecognized);
        }
        foreach (var context in association.PresentationContexts)
        {
            if (context.AbstractSyntax == DicomUID.Verification) context.AcceptTransferSyntaxes(VerificationSyntaxes);
            else if (StorageClasses.Contains(context.AbstractSyntax)) context.AcceptTransferSyntaxes(ImageSyntaxes);
            else context.SetResult(DicomPresentationContextResult.RejectAbstractSyntaxNotSupported);
        }
        return SendAssociationAcceptAsync(association);
    }

    public Task OnReceiveAssociationReleaseRequestAsync() => SendAssociationReleaseResponseAsync();

    public void OnReceiveAbort(DicomAbortSource source, DicomAbortReason reason) =>
        LogService.Warn($"DICOM listener: the sender aborted the association ({source}, {reason})");

    public void OnConnectionClosed(Exception exception)
    {
        if (exception is not null) LogService.Warn("DICOM listener: a connection closed with an error", exception);
    }

    public async Task<DicomCStoreResponse> OnCStoreRequestAsync(DicomCStoreRequest request)
    {
        if (Owner is not { } owner) return new DicomCStoreResponse(request, DicomStatus.ProcessingFailure);
        if (!StorageClasses.Contains(request.SOPClassUID)) return new DicomCStoreResponse(request, DicomStatus.SOPClassNotSupported);
        if (owner.IsClinicalAe(Association?.CalledAE) && owner.ClinicalMonitor is { } monitor)
        {
            // Clinical images (B4.06) arrive in memory (CreateCStoreReceiveStream), are measured and dropped; the sender gets
            // Success, or Out of resources once this association has sent more than its share.
            if (!CountClinical(request.Dataset)) return new DicomCStoreResponse(request, DicomStatus.StorageStorageOutOfResources);
            monitor.Receive(request.Dataset);
            return new DicomCStoreResponse(request, DicomStatus.Success);
        }
        var status = await owner.StoreAsync(request.File, request.SOPInstanceUID?.UID, Association?.CallingAE).ConfigureAwait(false);
        return new DicomCStoreResponse(request, status);
    }

    public Task OnCStoreRequestExceptionAsync(string tempFileName, Exception e)
    {
        LogService.Error("DICOM listener: an image could not be received", e);
        return Task.CompletedTask;
    }

    public Task<DicomCEchoResponse> OnCEchoRequestAsync(DicomCEchoRequest request) =>
        Task.FromResult(new DicomCEchoResponse(request, DicomStatus.Success));
}
