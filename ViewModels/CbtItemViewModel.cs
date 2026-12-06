using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;
using Olympus_2.Models;
using Olympus_2.Models.Cbt;

namespace Olympus_2.ViewModels;

/// <summary>
/// One block on a CBT page (glossary: CBT item): a section (a card that opens its page) or a content block (text, a video, a picture,
/// a file or a link). Built by <see cref="CbtViewModel"/> on each load; it holds no reference to the page (D52).
/// </summary>
public sealed partial class CbtItemViewModel : ObservableObject
{
    public CbtItemViewModel(CbtNode node, int sectionCount = 0, int contentCount = 0, bool isFirst = false, bool isLast = false,
        IEnumerable<CbtNode>? attachments = null)
    {
        Node = node;
        SectionCount = sectionCount;
        ContentCount = contentCount;
        IsFirst = isFirst;
        IsLast = isLast;
        TextBlocks = node.Kind == CbtKinds.Text ? CbtMarkdown.Parse(node.Body) : [];
        FileMissing = node.FileMissing;
        Attachments = attachments?.Select(a => new CbtAttachmentViewModel(a)).ToList() ?? [];
    }

    /// <summary>A text block's attached files, in order (glossary: CBT attachment).</summary>
    public IReadOnlyList<CbtAttachmentViewModel> Attachments { get; }

    public bool HasAttachments => Attachments.Count > 0;

    /// <summary>Where a dragged block would land: above this one, below it, or neither (the drop line).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DropAbove), nameof(DropBelow))]
    private CbtDropMarker _dropMarker;

    public bool DropAbove => DropMarker == CbtDropMarker.Above;
    public bool DropBelow => DropMarker == CbtDropMarker.Below;

    /// <summary>A shelf tile opens it: a section's page, a video's player, a picture or a file; text shows on its page.</summary>
    public string TileAction => Kind switch
    {
        CbtKinds.Section => "Open section",
        CbtKinds.Video => PlayTip,
        CbtKinds.Picture => "Show the picture",
        CbtKinds.File => "Open the file",
        CbtKinds.Link => "Open in the browser",
        _ => "Read on its page"
    };

    public CbtNode Node { get; }
    public int Id => Node.Id;
    public string Title => Node.Title;
    public string Kind => Node.Kind;
    public string? Body => Node.Body;
    public string? Url => Node.Url;

    public bool IsSection => Kind == CbtKinds.Section;
    public bool IsText => Kind == CbtKinds.Text;
    public bool IsVideo => Kind == CbtKinds.Video;
    public bool IsPicture => Kind == CbtKinds.Picture;
    public bool IsFile => Kind == CbtKinds.File;
    public bool IsLink => Kind == CbtKinds.Link;

    /// <summary>Not a section: a block of content.</summary>
    public bool IsContent => !IsSection;

    public bool IsFirst { get; }
    public bool IsLast { get; }
    public bool CanMoveUp => !IsFirst;
    public bool CanMoveDown => !IsLast;

    public int SectionCount { get; }
    public int ContentCount { get; }

    /// <summary>A text block's parsed text, for the text view.</summary>
    public IReadOnlyList<CbtTextBlock> TextBlocks { get; }

    public bool HasDescription => !IsText && !string.IsNullOrWhiteSpace(Body);

    /// <summary>The card has something under its title row (a section only when it has a description).</summary>
    public bool HasBody => !IsSection || HasDescription;

    public bool HasFile => !string.IsNullOrWhiteSpace(Node.FilePath);
    public bool HasUrl => !string.IsNullOrWhiteSpace(Url);

    /// <summary>The file is named but not on this computer (not downloaded yet, or moved away).</summary>
    public bool FileMissing { get; }

    public string FileName => HasFile ? Path.GetFileName(Node.FilePath!) : string.Empty;

    /// <summary>A file block's file is a PDF, shown in Olympus.</summary>
    public bool IsPdf => string.Equals(Path.GetExtension(Node.FilePath), ".pdf", StringComparison.OrdinalIgnoreCase);

    public string KindLabel => KindLabelOf(Kind);

    /// <summary>The Lucide icon of the kind (also used by the outline and the Add menu).</summary>
    public LucideIconKind IconKind => IconOf(Kind);

    /// <summary>The line under a section card or beside a block's title: "3 sections · 7 items", "Video · lesson.mp4".</summary>
    public string Summary => Kind switch
    {
        CbtKinds.Section => CountText(SectionCount, ContentCount),
        CbtKinds.Video => HasFile ? $"Video · {FileName}" : $"Video · {HostOf(Url)}",
        CbtKinds.Picture => $"Picture · {FileName}",
        CbtKinds.File => $"File · {FileName}",
        CbtKinds.Link => HostOf(Url),
        _ => "Text"
    };

    /// <summary>The play button's tooltip: where the video plays.</summary>
    public string PlayTip => HasFile ? "Play in this computer's video player" : "Open the video in the browser";

    public static string CountText(int sections, int items) =>
        sections == 0 && items == 0 ? "Empty" :
        string.Join(" · ", new[] { sections > 0 ? sections.Plural("section") : null, items > 0 ? items.Plural("item") : null }
            .Where(s => s is not null));

    public static string KindLabelOf(string kind) => kind switch
    {
        CbtKinds.Section => "Section",
        CbtKinds.Text => "Text",
        CbtKinds.Video => "Video",
        CbtKinds.Picture => "Picture",
        CbtKinds.File => "File",
        _ => "Link"
    };

    public static LucideIconKind IconOf(string kind) => kind switch
    {
        CbtKinds.Section => LucideIconKind.FolderOpen,
        CbtKinds.Text => LucideIconKind.FileText,
        CbtKinds.Video => LucideIconKind.CirclePlay,
        CbtKinds.Picture => LucideIconKind.Image,
        CbtKinds.File => LucideIconKind.Paperclip,
        _ => LucideIconKind.Link
    };

    private static string HostOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url ?? string.Empty;

    // ------------------------------------------------------------------ a picture block's picture

    /// <summary>The picture, once loaded; null while loading, or when the file is missing or not a picture.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PictureUnavailable))]
    private Bitmap? _picture;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PictureUnavailable))]
    private bool _pictureLoaded;

    /// <summary>Loading finished without a picture: the block shows "Picture missing".</summary>
    public bool PictureUnavailable => PictureLoaded && Picture is null;

    /// <summary>The widest a picture is decoded: enough for a wide page, without holding a camera photo at full size.</summary>
    internal const int PictureDecodeWidth = 1600;

    /// <summary>Reads the picture's file on the thread pool and shows it (a picture block only; nothing here throws).</summary>
    public async Task LoadPictureAsync()
    {
        if (!IsPicture || PictureLoaded) return;
        var file = Node.ResolvedFile;
        var bytes = file is null ? null : await Task.Run(() => ReadOrNull(file));
        Picture = Decode(bytes);
        PictureLoaded = true;
    }

    private static byte[]? ReadOrNull(string file)
    {
        try
        {
            return File.Exists(file) ? File.ReadAllBytes(file) : null;
        }
        catch (IOException e)
        {
            Services.LogService.Warn($"Could not read the CBT picture '{file}': {e.Message}");
            return null;
        }
        catch (UnauthorizedAccessException e)
        {
            Services.LogService.Warn($"Could not read the CBT picture '{file}': {e.Message}");
            return null;
        }
    }

    internal static Bitmap? Decode(byte[]? bytes)
    {
        if (bytes is null) return null;
        try
        {
            using var stream = new MemoryStream(bytes);
            using var probe = new Bitmap(stream);
            if (probe.PixelSize.Width <= PictureDecodeWidth) return new Bitmap(new MemoryStream(bytes));
            stream.Position = 0;
            return Bitmap.DecodeToWidth(stream, PictureDecodeWidth);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>Where a dragged CBT block would land, next to this one.</summary>
public enum CbtDropMarker
{
    None,
    Above,
    Below
}

/// <summary>One file attached to a CBT text block, shown as a chip under the text.</summary>
public sealed class CbtAttachmentViewModel
{
    public CbtAttachmentViewModel(CbtNode node)
    {
        Node = node;
        FileMissing = node.FileMissing;
    }

    public CbtNode Node { get; }
    public int Id => Node.Id;
    public string Title => Node.Title;
    public string FileName => string.IsNullOrWhiteSpace(Node.FilePath) ? string.Empty : Path.GetFileName(Node.FilePath);
    public bool FileMissing { get; }

    private string Extension => Path.GetExtension(Node.FilePath ?? string.Empty).TrimStart('.');
    public bool IsVideo => Services.AttachableFileTypes.Videos.Contains(Extension, StringComparer.OrdinalIgnoreCase);
    public bool IsPicture => Services.AttachableFileTypes.Images.Contains(Extension, StringComparer.OrdinalIgnoreCase);
    public bool IsPdf => Extension.Equals("pdf", StringComparison.OrdinalIgnoreCase);

    public LucideIconKind IconKind => IsVideo ? LucideIconKind.CirclePlay : IsPicture ? LucideIconKind.Image : LucideIconKind.Paperclip;

    public string Tip => FileMissing ? $"{FileName}: not on this computer yet; it comes down with the next sync" : $"Open {FileName}";
}

/// <summary>One step of the CBT page's breadcrumb: CBT, a library, or a section. The last one is where the page is.</summary>
/// <param name="SectionId">The section, or null for a library's top page (and for CBT itself, whose <paramref name="Library"/> is null).</param>
public sealed record CbtCrumb(string Title, string? Library, int? SectionId, bool IsCurrent)
{
    public bool IsLink => !IsCurrent;
    public bool IsFirst => Library is null;
}

/// <summary>
/// One line of the CBT page's outline: a library or a section, with the sections under it. Expanded along the path to the page that
/// is shown, so the outline and the breadcrumb agree.
/// </summary>
public sealed partial class CbtOutlineItem : ObservableObject
{
    public CbtOutlineItem(string title, string library, int? sectionId, int depth)
    {
        Title = title;
        Library = library;
        SectionId = sectionId;
        Depth = depth;
    }

    public string Title { get; }
    public string Library { get; }
    public int? SectionId { get; }
    public int Depth { get; }
    public bool IsLibrary => SectionId is null;

    public List<CbtOutlineItem> Children { get; } = new();

    [ObservableProperty] private bool _isExpanded;

    public bool Matches(string? library, int? sectionId) => Library == library && SectionId == sectionId;
}
