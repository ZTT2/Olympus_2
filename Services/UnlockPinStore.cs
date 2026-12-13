using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>An account's unlock PIN on this computer (SET.06): a PBKDF2-SHA512 hash with its own salt, never the PIN itself.</summary>
public sealed class UnlockPin
{
    /// <summary>The account's user name when the PIN was set: a PIN never unlocks another account that later has the same ID.</summary>
    public string Username { get; set; } = string.Empty;
    public string Salt { get; set; } = string.Empty;
    public string Hash { get; set; } = string.Empty;
    public int Iterations { get; set; }

    public bool IsSet => Hash.Length > 0 && Salt.Length > 0 && Iterations > 0;
}

/// <summary>
/// Settings › Password › Unlock PIN (SET.06): a short PIN that lifts the idle lock instead of the full password, kept per account
/// on this computer in <c>unlock-pins.json</c> (local, never synced). Only the idle lock takes it; signing in always needs the
/// password. Changing the password removes the PIN.
/// </summary>
public sealed class UnlockPinStore(Func<string> path) : AccountStateStore<UnlockPin>(path, FileName)
{
    public const string FileName = "unlock-pins.json";
    public const int MinLength = 4;
    public const int MaxLength = 8;

    /// <summary>Hash rounds (PBKDF2-SHA512); a short PIN needs a slow hash, and the lock allows only a few tries.</summary>
    public const int Rounds = 210_000;

    public static UnlockPinStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));

    /// <summary>What is wrong with <paramref name="pin"/> as a new PIN, or null when it may be used.</summary>
    public static string? Problem(string? pin)
    {
        if (string.IsNullOrEmpty(pin)) return "Enter a PIN.";
        if (!pin.All(char.IsAsciiDigit)) return "Use digits only.";
        if (pin.Length is < MinLength or > MaxLength) return $"Use {MinLength} to {MaxLength} digits.";
        if (pin.Distinct().Count() == 1) return "Use more than one digit.";
        return null;
    }

    /// <summary>The account has a PIN on this computer.</summary>
    public bool HasPin(int userId, string? username)
    {
        var pin = Load(userId);
        return pin.IsSet && !string.IsNullOrEmpty(username) && string.Equals(pin.Username, username, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Sets the account's PIN; false when the PIN breaks a rule or the file can't be written.</summary>
    public bool SetPin(int userId, string? username, string pin)
    {
        if (Problem(pin) is not null || string.IsNullOrEmpty(username)) return false;
        var salt = RandomNumberGenerator.GetBytes(16);
        return Save(userId, new UnlockPin
        {
            Username = username,
            Salt = Convert.ToBase64String(salt),
            Hash = Convert.ToBase64String(Derive(pin, salt, Rounds)),
            Iterations = Rounds
        });
    }

    /// <summary>Removes the account's PIN (Remove PIN, or a changed password).</summary>
    public bool Clear(int userId) => !Load(userId).IsSet || Save(userId, new UnlockPin());

    /// <summary>True when <paramref name="pin"/> is the account's PIN; false when it is not or the account has none.</summary>
    public bool Check(int userId, string? username, string? pin)
    {
        if (string.IsNullOrEmpty(pin) || pin.Length > MaxLength || string.IsNullOrEmpty(username)) return false;
        var stored = Load(userId);
        if (!stored.IsSet || !string.Equals(stored.Username, username, StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            var salt = Convert.FromBase64String(stored.Salt);
            var hash = Convert.FromBase64String(stored.Hash);
            return CryptographicOperations.FixedTimeEquals(Derive(pin, salt, stored.Iterations), hash);
        }
        catch (FormatException e)
        {
            LogService.Warn($"Unlock PIN unreadable in {FileName}", e);
            return false;
        }
    }

    private static byte[] Derive(string pin, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, salt, iterations, HashAlgorithmName.SHA512, 64);
}
