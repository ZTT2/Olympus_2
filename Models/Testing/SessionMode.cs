namespace Olympus_2.Models.Testing;

/// <summary>How the testing dialog runs a test session.</summary>
public enum SessionMode
{
    /// <summary>The ordinary test session: readings are saved, the session can be completed and exported.</summary>
    Normal,

    /// <summary>
    /// A trial run: the testing dialog opened on a draft suite version. Nothing is saved; Save Draft, Complete and
    /// Export PDF are hidden and closing discards everything (spec §8.4).
    /// </summary>
    Trial
}
