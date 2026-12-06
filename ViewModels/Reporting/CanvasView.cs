namespace Olympus_2.ViewModels;

/// <summary>How the report designer's canvas lays out the sheets of a test report template (the View choice above the canvas).</summary>
public enum CanvasView
{
    /// <summary>The pages one under the other (the default).</summary>
    Pages,

    /// <summary>Every page side by side, small, to see the whole report at once.</summary>
    Spread,

    /// <summary>The client copy (read-only, internal blocks left out) beside the internal copy.</summary>
    ClientAndInternal
}

/// <summary>One choice of a picker above the canvas: the value and its label.</summary>
/// <typeparam name="T">The value's type.</typeparam>
public sealed record CanvasChoice<T>(T Value, string Label);
