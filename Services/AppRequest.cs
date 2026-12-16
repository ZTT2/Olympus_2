using System;
using System.Linq;

namespace Olympus_2.Services;

public enum AppRequestKind
{
    /// <summary>Bring the window to the front.</summary>
    Show,
    /// <summary>Open a unit of the taskbar list (Q85); the value is its Uid.</summary>
    OpenUnit,
    /// <summary>New follow-up from the taskbar list (Q85).</summary>
    NewFollowUp,
    /// <summary>Quick capture by the key for every program (Q85). It has no word: no command line and no other process can ask for it.</summary>
    QuickCapture,
}

/// <summary>
/// What a start of Olympus asks for (Q85, Q86): its command line, or the same words from a second start. Only these words are
/// known; anything else is <see cref="AppRequestKind.Show"/> on a command line and refused from the pipe. A request never
/// signs in, unlocks or writes: it opens a place in the window, after sign-in and unlock.
/// </summary>
public sealed record AppRequest(AppRequestKind Kind, string? Value = null)
{
    public const string OpenUnitWord = "--open-unit";
    public const string NewFollowUpWord = "--new-follow-up";
    private const string ShowWord = "--show";

    public static readonly AppRequest Show = new(AppRequestKind.Show);

    /// <summary>The request of a command line; <see cref="Show"/> when there is none.</summary>
    public static AppRequest FromArguments(string[] args) => Parse(string.Join(' ', args.Take(2))) ?? Show;

    public string ToLine() => Kind switch
    {
        AppRequestKind.OpenUnit => $"{OpenUnitWord} {Value}",
        AppRequestKind.NewFollowUp => NewFollowUpWord,
        _ => ShowWord,
    };

    public static AppRequest? Parse(string? line)
    {
        var words = (line ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words switch
        {
            [ShowWord] => Show,
            [NewFollowUpWord] => new AppRequest(AppRequestKind.NewFollowUp),
            [OpenUnitWord, var uid] when uid.Length <= 64 && uid.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') => new AppRequest(AppRequestKind.OpenUnit, uid),
            _ => null,
        };
    }
}
