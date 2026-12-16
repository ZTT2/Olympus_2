using System;

namespace Olympus.Browser.Services;

/// <summary>Something did not work; <see cref="Exception.Message"/> is a sentence for the person (never a status code or a stack trace).</summary>
public sealed class ClientProblemException(string message) : Exception(message);

/// <summary>The sign-in is over (signed out, or the service no longer takes it): the pages of that sign-in show nothing more.</summary>
public sealed class SessionOverException() : Exception("The sign-in is over.");

/// <summary>The pages' sentences, in the style of <see cref="Olympus.Sync.Contracts.ClientSignIn"/>.</summary>
public static class PageText
{
    public const string SignInExpired = "Your sign-in has ended. Sign in again to go on.";
    public static readonly string SignedOutIdle = $"You were signed out after {IdleSignOut.Minutes} minutes without activity.";
    public const string SignedOut = "You are signed out.";
    public const string Unexpected = "Something went wrong on this page. Try again, or ask your physicist.";

    /// <summary>The sentence for a refused read or write of the client endpoints.</summary>
    public static string Refused(int status) => status switch
    {
        404 => "This is not here any more, or your account cannot see it.",
        403 => "Your account may not do this. Ask your physicist.",
        409 => "The sync server did not accept this. Reload the page and try again.",
        429 => "Too many requests. Wait a few minutes and try again.",
        400 => "The sync server did not understand this. Check this device's date and time, then try again.",
        >= 500 => "The sync server had a problem. Try again in a few minutes.",
        _ => Unexpected
    };
}
