using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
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
        IEnumerable<CbtNode>? attachments = null, IEnumerable<CbtItemViewModel>? addenda = null, bool isAddendum = false)
    {
        Node = node;
        SectionCount = sectionCount;
        ContentCount = contentCount;
        IsFirst = isFirst;
        IsLast = isLast;
        TextBlocks = node.Kind == CbtKinds.Text && !node.IsTypst ? CbtMarkdown.Parse(node.Body) : [];
        FileMissing = node.FileMissing;
        Attachments = attachments?.Select(a => new CbtAttachmentViewModel(a)).ToList() ?? [];
        Addenda = addenda?.ToList() ?? [];
        IsAddendum = isAddendum;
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
        CbtKinds.Audio => "Play the sound recording",
        CbtKinds.Picture => "Show the picture",
        CbtKinds.File => "Open the file",
        CbtKinds.Link => "Open in the browser",
        CbtKinds.Exercise => "Start Exercise: " + CbtExercise.Where(Url),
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
    public bool IsAudio => Kind == CbtKinds.Audio;
    public bool IsPicture => Kind == CbtKinds.Picture;
    public bool IsFile => Kind == CbtKinds.File;
    public bool IsLink => Kind == CbtKinds.Link;
    public bool IsExercise => Kind == CbtKinds.Exercise;

    /// <summary>Not a section: a block of content.</summary>
    public bool IsContent => !IsSection;

    // ------------------------------------------------------------------ addenda (glossary: CBT addendum)

    /// <summary>The content added to this block later (any kind but a section), in order; empty for an addendum itself.</summary>
    public IReadOnlyList<CbtItemViewModel> Addenda { get; }

    /// <summary>This block is an addendum of another one.</summary>
    public bool IsAddendum { get; }

    public bool HasAddenda => Addenda.Count > 0;
    public string AddendaHeading => $"ADDENDA ({Addenda.Count})";
    public string AddendaCount => $"+{Addenda.Count}";
    public string AddendaTip => $"{Addenda.Count.Plural("addendum", "addenda")} added to this item";

    /// <summary>An addendum's row is open, showing all of its content (the accordion).</summary>
    [ObservableProperty] private bool _isExpanded;

    /// <summary>The content row the Cards view's side panel shows.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>A block on a page can have addenda; an addendum cannot (one level only).</summary>
    public bool CanHaveAddenda => IsContent && !IsAddendum;

    // ------------------------------------------------------------------ a text in Typst (glossary: CBT text format)

    /// <summary>A text written in Typst: it shows as white pages, drawn by <see cref="Services.TypstRenderer"/>.</summary>
    public bool IsTypst => Node.IsTypst;

    /// <summary>A text written in Markdown: it shows in the theme's colours by the text view.</summary>
    public bool IsMarkdown => IsText && !IsTypst;

    /// <summary>The Typst text's pages, once drawn.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsWaiting))] private IReadOnlyList<Bitmap> _typstPages = [];

    /// <summary>Why the Typst text could not be drawn (null while drawing and after it was drawn).</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsWaiting))] private string? _typstError;

    /// <summary>Drawn Typst pages kept for the session, by item and version, so a page shown again does not draw them again.</summary>
    private static readonly Dictionary<(int Id, DateTime? Modified, string? Body), IReadOnlyList<Bitmap>> DrawnPages = new();

    private const int DrawnPagesKept = 64;

    /// <summary>
    /// The block came within a screen of view, or the side panel shows it (CBT-05): its picture loads and its Typst pages draw, once,
    /// with its addenda. Until then <see cref="IsWaiting"/> shows a skeleton of a page's height.
    /// </summary>
    public void LoadWhenSeen()
    {
        if (IsPicture || (IsSection && HasFile)) _ = LoadPictureAsync();
        if (IsTypst) _ = LoadTypstAsync();
        foreach (var addendum in Addenda) addendum.LoadWhenSeen();
    }

    /// <summary>A picture not loaded yet or a Typst text not drawn yet: the block shows a skeleton in its place.</summary>
    public bool IsWaiting => (IsPicture && !PictureLoaded) || (IsTypst && TypstPages.Count == 0 && TypstError is null);

    private bool _typstStarted;

    /// <summary>Draws a Typst text on the thread pool, with its attached files, and shows its pages (nothing here throws).</summary>
    public async Task LoadTypstAsync()
    {
        if (!IsTypst || _typstStarted) return;
        _typstStarted = true;
        var key = (Id, Node.ModifiedDate, Body);
        if (DrawnPages.TryGetValue(key, out var kept))
        {
            TypstPages = kept;
            return;
        }
        var source = Body;
        var files = Attachments.Where(a => a.Node.ResolvedFile is not null).Select(a => (a.FileName, a.Node.ResolvedFile!)).ToList();
        var result = await Task.Run(() => Services.TypstRenderer.Render(source, files));
        TypstPages = result.Pages.Select(Decode).Where(b => b is not null).Select(b => b!).ToList();
        TypstError = result.IsSuccess ? null : string.Join(Environment.NewLine, result.Errors.Select(e => e.Text));
        if (!result.IsSuccess || TypstPages.Count == 0) return;
        if (DrawnPages.Count >= DrawnPagesKept) DrawnPages.Clear();
        DrawnPages[key] = TypstPages;
    }

    /// <summary>
    /// One plain line about the item, for the Cards view's optional description line: a block's description, or the first line of a
    /// text (its markup taken out).
    /// </summary>
    public string DescriptionLine
    {
        get
        {
            var text = IsText
                ? IsTypst ? Body : CbtMarkdown.PlainText(Body ?? string.Empty)
                : Body;
            var line = (text ?? string.Empty).Split('\n').Select(l => l.Trim().TrimStart('=', '#', '-', '*', '+', ' ')).FirstOrDefault(l => l.Length > 0);
            return line ?? string.Empty;
        }
    }

    public bool HasDescriptionLine => DescriptionLine.Length > 0;

    /// <summary>"Added by J. Lee on 2 Oct 2026 · changed 28 Nov 2026" (the side panel's details).</summary>
    public string AddedText
    {
        get
        {
            var added = Node.CreatedDate is { } c ? $"Added on {c.ToLocalTime():d MMM yyyy}" : "Added";
            if (!string.IsNullOrWhiteSpace(Node.CreatedBy)) added = added.Replace("Added", $"Added by {Node.CreatedBy}");
            return Node.ModifiedDate is { } m && Node.CreatedDate is { } c2 && m - c2 > TimeSpan.FromMinutes(1)
                ? $"{added} · changed {m.ToLocalTime():d MMM yyyy}"
                : added;
        }
    }

    // ------------------------------------------------------------------ a section's look (glossary: CBT section icon, CBT section colour)

    /// <summary>The section has an icon this build knows.</summary>
    public bool HasIcon => IsSection && CbtIcons.IsKnown(Node.Icon);

    /// <summary>A section with neither icon nor picture shows its initials (once its picture, if any, has finished loading).</summary>
    public bool ShowsInitials => IsSection && !HasIcon && Picture is null;

    /// <summary>A section's small badge (Page view rows) shows its icon: it has one and no picture.</summary>
    public bool ShowsBadgeIcon => HasIcon && Picture is null;

    /// <summary>The section's picture shows as a banner across the top of its card (and in its badge on the Page view).</summary>
    public bool HasPicture => Picture is not null;

    /// <summary>Up to two letters for a section with no icon: "NM" for Nuclear medicine, "RA" for Radiography.</summary>
    public string Initials => InitialsOf(Title);

    /// <summary>The section's colour (its own, or one picked from its title when it shows initials), or the theme's primary colour.</summary>
    public IBrush AccentBrush => BrushOf(CbtColors.ResourceKey(Node.Color ?? (IsSection && !HasIcon ? CbtColors.All[StableIndex(Title, CbtColors.All.Count)] : null))
                                         ?? "PrimaryColor");

    /// <summary>A content kind's colour, for the side panel's map of addenda.</summary>
    public IBrush KindBrush => BrushOf(CbtColors.ResourceKey(KindColorOf(Kind)) ?? "PrimaryColor");

    internal static string? KindColorOf(string kind) => kind switch
    {
        CbtKinds.Text => "Blue",
        CbtKinds.Video => "Red",
        CbtKinds.Picture => "Green",
        CbtKinds.File => "Orange",
        CbtKinds.Audio => "Purple",
        CbtKinds.Link => "Teal",
        CbtKinds.Exercise => "Pink",
        _ => null
    };

    public static string InitialsOf(string? title)
    {
        var words = (title ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => char.IsLetterOrDigit(w[0])).ToList();
        var letters = words.Count switch
        {
            0 => "?",
            1 => words[0].Length > 1 ? words[0][..2] : words[0],
            _ => $"{words[0][0]}{words[1][0]}"
        };
        return letters.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
    }

    /// <summary>The same index for the same text on every computer and run (string hash codes differ between runs).</summary>
    internal static int StableIndex(string? text, int count)
    {
        var sum = 0;
        foreach (var c in text ?? string.Empty) sum = unchecked(sum * 31 + char.ToUpperInvariant(c));
        return (int)((uint)sum % (uint)count);
    }

    /// <summary>A brush of the theme (falls back to grey when the resource is not there, as in a test with no theme).</summary>
    internal static IBrush BrushOf(string key)
    {
        var app = Avalonia.Application.Current;
        return app is not null && app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;
    }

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
    public LucideIconKind IconKind => IconOf(Node);

    /// <summary>The line under a section card or beside a block's title: "3 sections · 7 items", "Video · lesson.mp4".</summary>
    public string Summary => Kind switch
    {
        CbtKinds.Section => CountText(SectionCount, ContentCount),
        CbtKinds.Video => HasFile ? $"Video · {FileName}" : $"Video · {HostOf(Url)}",
        CbtKinds.Audio => $"Sound · {FileName}",
        CbtKinds.Picture => $"Picture · {FileName}",
        CbtKinds.File => $"File · {FileName}",
        CbtKinds.Link => HostOf(Url),
        CbtKinds.Exercise => CbtExercise.Pill(Url),
        _ => IsTypst ? "Text · Typst" : "Text"
    };

    /// <summary>
    /// The row's kind pill (CBT-08): the kind's word, with the text's format or the file's type after it ("Text · Typst",
    /// "File · PDF").
    /// </summary>
    public string KindPill => Kind switch
    {
        CbtKinds.Text => IsTypst ? "Text · Typst" : "Text",
        CbtKinds.File when Path.GetExtension(Node.FilePath) is { Length: > 1 } ext => $"File · {ext[1..].ToUpperInvariant()}",
        CbtKinds.Exercise => CbtExercise.Pill(Url),
        _ => KindLabel
    };

    /// <summary>The line beside the kind pill: the file name, the web address's host or a section's counts.</summary>
    public string Detail => Kind switch
    {
        CbtKinds.Section => CountText(SectionCount, ContentCount),
        CbtKinds.Text => AddedText,
        CbtKinds.Link => $"{HostOf(Url)} · {AddedText}",
        CbtKinds.Exercise => $"{CbtExercise.Where(Url)} · {AddedText}",
        CbtKinds.Video when !HasFile => $"{HostOf(Url)} · {AddedText}",
        _ => $"{FileName} · {AddedText}"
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
        CbtKinds.Audio => "Sound",
        CbtKinds.Picture => "Picture",
        CbtKinds.File => "File",
        CbtKinds.Exercise => "Exercise",
        _ => "Link"
    };

    /// <summary>An item's icon: a section's own icon when it has one (glossary: CBT section icon), else its kind's.</summary>
    public static LucideIconKind IconOf(CbtNode node) =>
        node.IsSection && CbtIcons.IsKnown(node.Icon) && Enum.TryParse<LucideIconKind>(CbtIcons.Current(node.Icon), out var icon) ? icon : IconOf(node.Kind);

    public static LucideIconKind IconOf(string kind) => kind switch
    {
        CbtKinds.Section => LucideIconKind.FolderOpen,
        CbtKinds.Text => LucideIconKind.FileText,
        CbtKinds.Video => LucideIconKind.CirclePlay,
        CbtKinds.Audio => LucideIconKind.EighthNotes,
        CbtKinds.Picture => LucideIconKind.Image,
        CbtKinds.File => LucideIconKind.Paperclip,
        CbtKinds.Exercise => LucideIconKind.Target,
        _ => LucideIconKind.Link
    };

    private static string HostOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url ?? string.Empty;

    // ------------------------------------------------------------------ a picture block's picture

    /// <summary>The picture, once loaded; null while loading, or when the file is missing or not a picture.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PictureUnavailable), nameof(HasPicture), nameof(ShowsInitials), nameof(ShowsBadgeIcon))]
    private Bitmap? _picture;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PictureUnavailable), nameof(IsWaiting))]
    private bool _pictureLoaded;

    private bool _pictureStarted;

    /// <summary>Loading finished without a picture: the block shows "Picture missing".</summary>
    public bool PictureUnavailable => PictureLoaded && Picture is null;

    /// <summary>The widest a picture is decoded: enough for a wide page, without holding a camera photo at full size.</summary>
    internal const int PictureDecodeWidth = 1600;

    /// <summary>Reads the picture's file on the thread pool and shows it (a picture block only; nothing here throws).</summary>
    public async Task LoadPictureAsync()
    {
        if (!(IsPicture || (IsSection && HasFile)) || PictureLoaded || _pictureStarted) return;
        _pictureStarted = true;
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

    /// <summary>The content items on this page and every page under it (the Browse rail's count).</summary>
    public int ItemCount { get; set; }

    public string CountText => ItemCount > 0 ? ItemCount.ToString(System.Globalization.CultureInfo.CurrentCulture) : string.Empty;

    [ObservableProperty] private bool _isExpanded;

    public bool Matches(string? library, int? sectionId) => Library == library && SectionId == sectionId;
}

