using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Olympus_2.Data;

/// <summary>One practice on this computer (Q86): its id, which also names its folder, and the name people see.</summary>
public sealed record PracticeEntry(string Id, string Name);

/// <summary>The practices on this computer and which of them opens when Olympus starts.</summary>
public sealed record PracticeList(IReadOnlyList<PracticeEntry> Practices, string OpenId)
{
    public PracticeEntry Open => Practices.First(p => p.Id == OpenId);

    /// <summary>Two or more: the window says which one is open, and Switch Practice shows.</summary>
    public bool HasSeveral => Practices.Count > 1;
}

/// <summary>
/// What a start found. With a <see cref="Problem"/> nothing opens: the person chooses one of <see cref="Choices"/>, because the
/// wrong practice, or an empty one in its place, would look like lost data.
/// </summary>
/// <param name="Listed">The practices that are written back with the choice.</param>
public sealed record PracticeStart(PracticeList List, string? Problem, IReadOnlyList<PracticeEntry> Choices, IReadOnlyList<PracticeEntry> Listed);

/// <summary>
/// The practice list (glossary; Q86): <c>practices.json</c> beside the shipped data folder, never inside one. Every practice has
/// a data folder of its own with its own database, device key, settings, logs, backups and sync identity. The first practice is
/// the folder that the installation always had: it is never moved, copied or renamed, and while it is the only one there is no list
/// file at all. Later practices are <c>Practices/&lt;id&gt;</c>. The file holds ids and names only, never a path, so an edited file can
/// not point Olympus at another folder. Nothing here deletes a data folder: a removed practice is only left out of the list, and
/// <see cref="Found"/> offers it again.
/// </summary>
public sealed class PracticeStore(string root, string firstFolder)
{
    public const string FileName = "practices.json";
    public const string FoldersName = "Practices";

    /// <summary>The small file in each later practice's folder that says whose folder it is.</summary>
    public const string MarkerName = "practice.json";

    /// <summary>The id of the practice in the shipped data folder.</summary>
    public const string FirstId = "first";
    public const string DefaultFirstName = "Practice 1";
    public const int MaxNameLength = 60;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private sealed record ListFile(string? Open, List<PracticeEntry?>? Practices);

    private enum FileState { Missing, Unreadable, Read }

    private string ListPath => Path.Combine(root, FileName);

    /// <summary>The data folder of the practice.</summary>
    public string FolderOf(string id)
    {
        if (id == FirstId) return firstFolder;
        if (!IsId(id)) throw new ArgumentException("This is not the id of a practice.", nameof(id));
        return Path.Combine(root, FoldersName, id);
    }

    /// <summary>True when the practice's folder is there with its marker: one that is gone is never opened as a new, empty practice.</summary>
    public bool Exists(string id) => id == FirstId || (IsId(id) && MarkerOf(id)?.Id == id);

    /// <summary>
    /// The list for the start of the process. A list file that is there and can't be read, a list that is gone while practice folders
    /// are there, and an open practice without its folder are a <see cref="PracticeStart.Problem"/>: nothing is chosen for the person.
    /// Never throws and never writes.
    /// </summary>
    public PracticeStart ReadAtStart()
    {
        var (state, file) = ReadFile(ListPath);
        var (copyState, copy) = ReadFile(ListPath + ".bak");
        if (state == FileState.Missing && copyState == FileState.Read) (state, file) = (copyState, copy);
        var list = ListOf(file ?? copy);
        var folders = FoldersHere();

        if (state == FileState.Unreadable || copyState == FileState.Unreadable && state == FileState.Missing)
            return Ask("The list of the practices on this computer is damaged, so Olympus does not know which practice was open.", fromFolders: true);
        if (state == FileState.Missing && folders.Count > 0)
            return Ask("The list of the practices on this computer is gone, so Olympus does not know which practice was open.", fromFolders: true);
        if (state == FileState.Read && !IsHere(list.OpenId))
            return Ask($"The folder of {list.Open.Name} was not found on this computer. Connect its drive or put the folder back, then start Olympus again. Or open another practice.",
                fromFolders: false);
        return new PracticeStart(list, null, [], list.Practices);

        PracticeStart Ask(string problem, bool fromFolders)
        {
            // The names of the list win over the ones in the folders, and a damaged list can have lost any of them.
            var all = fromFolders ? list.Practices.Concat(folders).DistinctBy(p => p.Id).ToList() : list.Practices;
            var choices = all.Where(p => IsHere(p.Id)).ToList();
            return choices.Count == 0
                ? new PracticeStart(list with { OpenId = FirstId }, null, [], all)   // nothing of any practice is left: a first start
                : new PracticeStart(list, problem, choices, all);
        }
    }

    // Unlike Exists, the first practice must have its folder too: it is asked only when a list or another practice shows that this
    // computer was used before.
    private bool IsHere(string id) => id == FirstId ? Directory.Exists(firstFolder) : Exists(id);

    /// <summary>When the practice's database last changed, to tell the practices apart in the question at start; null without one.</summary>
    public DateTime? LastUsed(string id)
    {
        var database = new FileInfo(Path.Combine(FolderOf(id), Path.GetFileName(GlobalConfig.currentDBPath)));
        return database.Exists && database.Length > 0 ? database.LastWriteTime : null;
    }

    /// <summary>
    /// Writes the list again with the practice that the person chose after a <see cref="PracticeStart.Problem"/>. A damaged file is kept
    /// beside the list as <c>….damaged</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The practice is not one of the choices.</exception>
    public void Choose(PracticeStart start, string id)
    {
        if (start.Choices.All(p => p.Id != id)) throw new InvalidOperationException("This practice can't be opened.");
        foreach (var path in new[] { ListPath, ListPath + ".bak" })
            if (ReadFile(path).State == FileState.Unreadable) File.Copy(path, path + ".damaged", overwrite: true);
        Write(new PracticeList(start.Listed, id));
    }

    /// <summary>
    /// The list while Olympus runs. No file, or one that can't be read (its copy neither), is the first practice alone; entries with a
    /// bad id, a second entry of the same id and an unknown open practice are left out. Never throws and never writes.
    /// </summary>
    public PracticeList Read() => ListOf(ReadFile(ListPath).File ?? ReadFile(ListPath + ".bak").File);

    /// <summary>The list for a change: a damaged one is not written over, because its other practices would go from it.</summary>
    private PracticeList ReadToChange() =>
        ReadFile(ListPath).State switch
        {
            FileState.Read => true,
            FileState.Missing => ReadFile(ListPath + ".bak").State != FileState.Unreadable,
            _ => false
        }
            ? Read()
            : throw new InvalidOperationException("The list of the practices on this computer can't be read. Close Olympus and start it again: it then asks which practice to open.");

    private static PracticeList ListOf(ListFile? file)
    {
        var practices = (file?.Practices ?? [])
            .OfType<PracticeEntry>()
            .Where(p => p.Id == FirstId || IsId(p.Id))
            .DistinctBy(p => p.Id)
            .Select(p => p with { Name = Clean(p.Name) is { Length: > 0 } name ? name : DefaultFirstName })
            .ToList();
        if (practices.All(p => p.Id != FirstId)) practices.Insert(0, new PracticeEntry(FirstId, DefaultFirstName));
        var open = practices.Any(p => p.Id == file?.Open) ? file!.Open! : FirstId;
        return new PracticeList(practices, open);
    }

    /// <summary>What is wrong with a practice name, or null. <paramref name="exceptId"/> keeps its own name.</summary>
    public string? NameProblem(string? name, string? exceptId = null)
    {
        var clean = Clean(name);
        if (clean.Length == 0) return "Enter a name for the practice.";
        if (clean.Length > MaxNameLength) return $"Use at most {MaxNameLength} characters for the name.";
        return Read().Practices.Any(p => p.Id != exceptId && string.Equals(p.Name, clean, StringComparison.CurrentCultureIgnoreCase))
            ? "Another practice on this computer has this name."
            : null;
    }

    /// <summary>Makes the folder of a new practice and puts it on the list; the practice that is open stays open.</summary>
    /// <exception cref="ArgumentException">The name can't be used.</exception>
    /// <param name="beforeListed">Runs when the folder is there and before the practice is on the list; when it throws, nothing is on the list.</param>
    public PracticeEntry Add(string name, Action<PracticeEntry>? beforeListed = null)
    {
        if (NameProblem(name) is { } problem) throw new ArgumentException(problem, nameof(name));
        var entry = new PracticeEntry(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)), Clean(name));
        var list = ReadToChange();
        // The folder first: after a crash here it is not on the list yet, and Found offers it.
        WriteMarker(entry);
        beforeListed?.Invoke(entry);
        Write(list with { Practices = [.. list.Practices, entry] });
        return entry;
    }

    /// <exception cref="ArgumentException">The name can't be used.</exception>
    public void Rename(string id, string name)
    {
        if (NameProblem(name, id) is { } problem) throw new ArgumentException(problem, nameof(name));
        var list = ReadToChange();
        var renamed = list.Practices.First(p => p.Id == id) with { Name = Clean(name) };
        if (id != FirstId) WriteMarker(renamed);
        Write(list with { Practices = [.. list.Practices.Select(p => p.Id == id ? renamed : p)] });
    }

    /// <summary>
    /// Takes the practice off the list. Its folder and everything in it stay where they are. When it was the one that opens at the next
    /// start, the first practice opens then.
    /// </summary>
    /// <exception cref="InvalidOperationException">The first practice.</exception>
    public void Remove(string id)
    {
        var list = ReadToChange();
        if (id == FirstId) throw new InvalidOperationException("The first practice of this computer can't be removed from the list.");
        Write(new PracticeList([.. list.Practices.Where(p => p.Id != id)], id == list.OpenId ? FirstId : list.OpenId));
    }

    /// <summary>The practices that have a folder here and are not on the list: removed ones, and all of them after the list file was lost.</summary>
    public IReadOnlyList<PracticeEntry> Found()
    {
        var listed = Read().Practices.Select(p => p.Id).ToHashSet();
        return FoldersHere().Where(p => !listed.Contains(p.Id)).ToList();
    }

    private List<PracticeEntry> FoldersHere()
    {
        var folder = Path.Combine(root, FoldersName);
        if (!Directory.Exists(folder)) return [];
        return Directory.GetDirectories(folder).Select(d => Path.GetFileName(d)).Where(IsId).Select(MarkerOf).OfType<PracticeEntry>()
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Puts a practice of <see cref="Found"/> on the list again.</summary>
    /// <exception cref="InvalidOperationException">Its folder is not there any more.</exception>
    public void PutBack(string id)
    {
        if (Found().FirstOrDefault(p => p.Id == id) is not { } found) throw new InvalidOperationException("The folder of this practice was not found.");
        var name = NameProblem(found.Name) is null ? found.Name : $"{Clean(found.Name)} ({id[..4]})";
        var list = ReadToChange();
        Write(list with { Practices = [.. list.Practices, found with { Name = name }] });
    }

    /// <summary>Stores which practice opens at the next start. One write in one step, so a crash leaves the old choice or the new one.</summary>
    /// <exception cref="InvalidOperationException">The practice is not on the list or its folder is gone.</exception>
    public void SetOpen(string id)
    {
        var list = ReadToChange();
        if (list.Practices.All(p => p.Id != id)) throw new InvalidOperationException("This practice is not on this computer's list.");
        if (!Exists(id)) throw new InvalidOperationException("The folder of this practice was not found, so it can't be opened.");
        Write(list with { OpenId = id });
    }

    private void Write(PracticeList list)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new ListFile(list.OpenId, [.. list.Practices]), Json);
        DeviceSecrets.WriteAtomically(ListPath, bytes);
        DeviceSecrets.WriteAtomically(ListPath + ".bak", bytes);
    }

    private void WriteMarker(PracticeEntry entry) =>
        DeviceSecrets.WriteAtomically(Path.Combine(FolderOf(entry.Id), MarkerName), JsonSerializer.SerializeToUtf8Bytes(entry, Json));

    private PracticeEntry? MarkerOf(string id) =>
        ReadJson<PracticeEntry>(Path.Combine(FolderOf(id), MarkerName)).Value is { } marker && marker.Id == id
            ? marker with { Name = Clean(marker.Name) is { Length: > 0 } name ? name : id }
            : null;

    // A list that names no practice, or an open one that is not on it, is as good as unreadable: it can't say which one was open.
    private static (FileState State, ListFile? File) ReadFile(string path)
    {
        var (state, file) = ReadJson<ListFile>(path);
        if (state != FileState.Read) return (state, null);
        return file is { Open: { } open, Practices: { } practices } && practices.Any(p => p?.Id == open && (open == FirstId || IsId(open)))
            ? (FileState.Read, file)
            : (FileState.Unreadable, null);
    }

    private static (FileState State, T? Value) ReadJson<T>(string path) where T : class
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return (FileState.Missing, null);
                return JsonSerializer.Deserialize<T>(File.ReadAllBytes(path)) is { } value ? (FileState.Read, value) : (FileState.Unreadable, null);
            }
            catch (IOException) when (attempt < 5)
            {
                System.Threading.Thread.Sleep(100);   // a virus scanner or a backup program can hold the file for a moment
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                // Not to the log: it opens in the data folder, which is not chosen yet when the list is read.
                return (FileState.Unreadable, null);
            }
        }
    }

    private static bool IsId(string? id) => id is { Length: 16 } && id.All(char.IsAsciiHexDigitLower);

    // One line without control characters, inner runs of spaces made one.
    private static string Clean(string? name) =>
        string.Join(' ', new string((name ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
