using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Olympus.SyncService.Mail;

/// <summary>
/// Keeps the mail server settings in <c>mail-settings.json</c> in the data folder (D330). The SMTP and IMAP passwords are
/// encrypted with ASP.NET Core data protection (keys in <c>keys/</c> beside it), so the file alone, a copy of it or a backup of
/// <c>rows.db</c> does not give them away. Nothing here is synced; no value is logged.
/// </summary>
public sealed class MailSettingsStore
{
    public const string FileName = "mail-settings.json";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _file;
    private readonly IDataProtector _protector;
    private readonly ILogger<MailSettingsStore> _log;
    private readonly Lock _gate = new();
    private MailConfig? _cached;   // read once; Save and Clear keep it current (every push asks whether mail is on)

    public MailSettingsStore(DataPaths paths, IDataProtectionProvider protection, ILogger<MailSettingsStore> log)
    {
        _file = Path.Combine(paths.Root, FileName);
        _protector = protection.CreateProtector("Olympus.SyncService.MailPasswords.v1");
        _log = log;
    }

    /// <summary>The stored settings; <see cref="MailConfig.Empty"/> when none (or the file can't be read: logged, mail stays off).</summary>
    public MailConfig Load()
    {
        lock (_gate)
        {
            if (_cached is not null) return _cached;
            return _cached = Read();
        }
    }

    private MailConfig Read()
    {
        if (!File.Exists(_file)) return MailConfig.Empty;
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(_file), Json);
            if (stored is null) return MailConfig.Empty;
            return new MailConfig(stored.SmtpHost, stored.SmtpPort, stored.SmtpSecurity, stored.SmtpUsername, Unprotect(stored.SmtpPassword),
                stored.FromAddress, stored.FromName, stored.ImapHost, stored.ImapPort, stored.ImapSecurity, stored.ImapUsername,
                Unprotect(stored.ImapPassword), stored.ReplyAddress, stored.MaxPerHour, stored.VerifyingServer, stored.AllowedRecipients);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            _log.LogError("The mail settings could not be read ({Error}); email stays off until an administrator saves them again.", e.GetType().Name);
            return MailConfig.Empty;
        }
    }

    /// <summary>Writes the settings (to a temporary file, then moved over the old one).</summary>
    public void Save(MailConfig config)
    {
        var stored = new Stored(config.SmtpHost, config.SmtpPort, config.SmtpSecurity, config.SmtpUsername, Protect(config.SmtpPassword), config.FromAddress,
            config.FromName, config.ImapHost, config.ImapPort, config.ImapSecurity, config.ImapUsername, Protect(config.ImapPassword), config.ReplyAddress,
            config.MaxPerHour, config.VerifyingServer, config.AllowedRecipients);
        lock (_gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + ".tmp";
            // Owner-only, like refresh.key: the passwords in it are encrypted, but with keys in the same data folder.
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            if (File.Exists(temp)) File.Delete(temp);
            using (var writer = new StreamWriter(temp, new System.Text.UTF8Encoding(false), options)) writer.Write(JsonSerializer.Serialize(stored, Json));
            File.Move(temp, _file, overwrite: true);
            _cached = config;
        }
    }

    /// <summary>Removes the settings: the service stops sending and reading email.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            if (File.Exists(_file)) File.Delete(_file);
            _cached = MailConfig.Empty;
        }
    }

    private string? Protect(string? secret) => string.IsNullOrEmpty(secret) ? null : _protector.Protect(secret);

    private string? Unprotect(string? sealedSecret)
    {
        if (string.IsNullOrEmpty(sealedSecret)) return null;
        try
        {
            return _protector.Unprotect(sealedSecret);
        }
        catch (CryptographicException)
        {
            // The keys are gone (a new data folder): the password must be typed again; the rest of the settings stay.
            _log.LogWarning("A stored mail password could not be decrypted; enter it again in Administration.");
            return null;
        }
    }

    private sealed record Stored(
        string? SmtpHost,
        int SmtpPort,
        string SmtpSecurity,
        string? SmtpUsername,
        string? SmtpPassword,
        string? FromAddress,
        string? FromName,
        string? ImapHost,
        int ImapPort,
        string ImapSecurity,
        string? ImapUsername,
        string? ImapPassword,
        string? ReplyAddress,
        int MaxPerHour,
        string? VerifyingServer = null,
        string? AllowedRecipients = null);
}
