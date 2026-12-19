using System;
using Olympus.Look;

namespace Olympus.Browser.Services;

/// <summary>Something did not work; <see cref="Exception.Message"/> is a sentence for the person (never a status code or a stack trace).</summary>
public sealed class ClientProblemException(string message) : Exception(message);

/// <summary>The sign-in is over (signed out, or the service no longer takes it): the pages of that sign-in show nothing more.</summary>
public sealed class SessionOverException() : Exception("The sign-in is over.");

/// <summary>The pages' sentences, in the style of <see cref="Olympus.Sync.Contracts.ClientSignIn"/>, in the account's language (<see cref="ClientText"/>).</summary>
public static class PageText
{
    public static string SignInExpired => ClientText.Get("Problem.SignInExpired");
    public static string SignedOutIdle => ClientText.Format("Problem.SignedOutIdle", IdleSignOut.Minutes);
    public static string SignedOut => ClientText.Get("Problem.SignedOut");
    public static string Unexpected => ClientText.Get("Problem.Unexpected");

    /// <summary>The sentence for a refused read or write of the client endpoints.</summary>
    public static string Refused(int status) => status switch
    {
        404 or 403 or 409 or 429 or 400 => ClientText.Get($"Problem.{status}"),
        >= 500 => ClientText.Get("Problem.500"),
        _ => Unexpected
    };
}
