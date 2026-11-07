using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FellowOakDicom;
using FellowOakDicom.Imaging.NativeCodec;

namespace Olympus_2.Services.Dicom;

/// <summary>
/// One-time fo-dicom set-up. Registers the native transcoder from fo-dicom.Codecs so compressed pixel data
/// (JPEG, JPEG-LS, JPEG 2000, RLE) can be decoded. If that can't be set up, fo-dicom's default transcoder is
/// used and <see cref="CodecsAvailable"/> is false; compressed slices are then reported as skipped.
/// </summary>
public static class DicomSetup
{
    private static readonly object Gate = new();
    private static bool _initialised;

    /// <summary>False when the native codecs could not be registered.</summary>
    public static bool CodecsAvailable { get; private set; }

    public static void EnsureInitialised()
    {
        if (_initialised) return;
        lock (Gate)
        {
            if (_initialised) return;
            try
            {
                new DicomSetupBuilder()
                    .RegisterServices(s => s.AddFellowOakDicom().AddTranscoderManager<NativeTranscoderManager>())
                    .SkipValidation()
                    .Build();
                CodecsAvailable = true;
            }
            catch (Exception e)
            {
                LogService.Warn("[Olympus] DICOM codecs could not be loaded; compressed images can't be shown.", e);
                new DicomSetupBuilder()
                    .RegisterServices(s => s.AddFellowOakDicom())
                    .SkipValidation()
                    .Build();
                CodecsAvailable = false;
            }
            _initialised = true;
        }
    }
}
