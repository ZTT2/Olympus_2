namespace Olympus.PhantomQa.Xray;

/// <summary>What the header says about an image's processing (<see cref="RawImageCheck"/>).</summary>
public enum RawImageIntent
{
    /// <summary>Presentation Intent Type is FOR PROCESSING: the detector's unprocessed image.</summary>
    ForProcessing,
    /// <summary>FOR PRESENTATION: the vendor's processed, display-ready image.</summary>
    ForPresentation,
    /// <summary>The header carries no Presentation Intent Type (an older or converted file).</summary>
    Unspecified,
}

/// <summary>
/// The verdict of <see cref="RawImageCheck"/>: the intent, the Pixel Intensity Relationship as the header gives it, whether the values are
/// known to be linear in detector exposure (null when the header does not say), the reason to refuse the image (null when it may be
/// measured) and short notes for the user.
/// </summary>
public sealed record RawImageCheckResult(RawImageIntent Intent, string? Relationship, bool? IsLinear, string? Problem, IReadOnlyList<string> Notes)
{
    /// <summary>True when the image may be measured by an analysis that needs raw (For Processing) pixels.</summary>
    public bool IsAcceptable => Problem is null;
}

/// <summary>
/// The shared "raw image required" check of the detector analyses (B5.03 to B5.06, and any analysis that reads For Processing images):
/// DICOM Presentation Intent Type (0008,0068) and Pixel Intensity Relationship (0028,1040). A FOR PRESENTATION image has had the vendor's
/// flat-field gain, bad-pixel correction, edge enhancement and tone scale applied, so noise power, MTF, bad pixels, lag and grid lines
/// measured on it describe the processing, not the detector (AAPM TG-150 and IEC 62220-1-1 both ask for unprocessed images). A DISP
/// relationship is refused for the same reason. LOG pixels are accepted with a note: noise and signal are not linear in exposure until
/// the values are linearised with a measured response. A missing header value is accepted with a note.
/// </summary>
public static class RawImageCheck
{
    /// <summary>The check of <paramref name="series"/>, from its header values (<see cref="QaAttributes.PresentationIntent"/>, <see cref="QaAttributes.PixelIntensityRelationship"/>).</summary>
    public static RawImageCheckResult Evaluate(QaSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        series.Attributes.TryGetValue(QaAttributes.PresentationIntent, out var intent);
        series.Attributes.TryGetValue(QaAttributes.PixelIntensityRelationship, out var relationship);
        return Evaluate(intent, relationship);
    }

    /// <summary>The check of the two header values (either may be null or empty).</summary>
    public static RawImageCheckResult Evaluate(string? presentationIntent, string? pixelIntensityRelationship)
    {
        string intentText = (presentationIntent ?? string.Empty).Trim().ToUpperInvariant();
        string? relation = string.IsNullOrWhiteSpace(pixelIntensityRelationship) ? null : pixelIntensityRelationship.Trim().ToUpperInvariant();
        var notes = new List<string>();
        string? problem = null;
        var intent = intentText switch
        {
            "FOR PROCESSING" => RawImageIntent.ForProcessing,
            "FOR PRESENTATION" => RawImageIntent.ForPresentation,
            _ => RawImageIntent.Unspecified,
        };
        switch (intent)
        {
            case RawImageIntent.ForPresentation:
                problem = "This is a FOR PRESENTATION image: the vendor's processing is applied. Use the detector's FOR PROCESSING (raw) image.";
                break;
            case RawImageIntent.Unspecified:
                notes.Add("The header has no Presentation Intent Type: the image is taken to be raw (For Processing). Check that no processing is applied.");
                break;
        }
        bool? linear = relation switch { "LIN" => true, "LOG" => false, "DISP" => false, _ => null };
        if (relation == "DISP" && problem is null)
            problem = "The pixel values are display values (Pixel Intensity Relationship DISP), not detector exposure: use the detector's raw image.";
        else if (relation == "LOG")
            notes.Add("Pixel Intensity Relationship is LOG: the values are logarithmic in exposure. Noise and signal are not linear; give the air kerma of three or more flats so the response is measured, or read the result as a trend only.");
        else if (relation is null && problem is null)
            notes.Add("No Pixel Intensity Relationship in the header: linearity is not known. Check the detector's response (pixel value against air kerma from three or more flats) before reading absolute values.");
        else if (relation == "LIN")
            notes.Add("Pixel Intensity Relationship is LIN: linear in exposure, apart from the detector's own offset.");
        return new RawImageCheckResult(intent, relation, linear, problem, notes);
    }

    /// <summary>
    /// Adds the notes of <paramref name="series"/>' check to <paramref name="notes"/> and returns it; throws <see cref="PhantomAnalysisException"/>
    /// with the reason when the image is not raw.
    /// </summary>
    public static RawImageCheckResult Require(QaSeries series, List<string> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        var check = Evaluate(series);
        if (check.Problem is not null) throw new PhantomAnalysisException(check.Problem);
        notes.AddRange(check.Notes);
        return check;
    }

    /// <summary>Null when <paramref name="series"/> may be measured as a raw image; otherwise why not (for <c>CanAnalyse</c>).</summary>
    public static string? Reason(QaSeries series) => Evaluate(series).Problem;
}
