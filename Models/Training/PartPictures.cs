using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Training;

/// <summary>A picture of a machine part from Resources: the component model it shows and the picture file.</summary>
public sealed record PartPicture(string ComponentName, string FileName, byte[] Data)
{
    /// <summary>"GE FlashPad (flashpad.jpg)": the picture's label.</summary>
    public string Label => $"{ComponentName} ({FileName})";
}

/// <summary>
/// The picture of a case's machine part (SPH.16): the first picture file on a Resources component model of the part's catalogue
/// (<see cref="PhysicsCases.CatalogueOf"/>; files on a record, shared block 1). Null when no catalogue holds the part or no model
/// has a picture; the case then shows the drawn imaging chain only. Reads the database (call it off the UI thread for a long list).
/// </summary>
public static class PartPictures
{
    /// <summary>The component catalogue's table (files on a record name it).</summary>
    public const string ComponentTable = "ReferenceComponents";

    public static PartPicture? For(MachinePart part)
    {
        if (PhysicsCases.CatalogueOf(part) is not { } kind) return null;
        using (var connection = Db.Open())
            if (!Db.TableExists(connection, "RecordAttachments")) return null;
        var models = ReferenceComponents.GetComponents(kind).Where(m => m.Id is not null).ToList();
        if (models.Count == 0) return null;
        var counts = RecordAttachments.Counts(ComponentTable, models.Select(m => m.Id!.Value));
        foreach (var model in models.Where(m => counts.ContainsKey(m.Id!.Value)))
        {
            var picture = RecordAttachments.For(ComponentTable, model.Id!.Value).FirstOrDefault(f => f.IsImage);
            if (picture is not null && RecordAttachments.Data(picture.Id) is { Length: > 0 } data)
                return new PartPicture(model.DisplayName, picture.FileName, data);
        }

        return null;
    }
}
