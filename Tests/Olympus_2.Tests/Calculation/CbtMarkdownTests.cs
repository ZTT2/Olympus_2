using Olympus_2.Models.Cbt;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Calculation;

/// <summary>The small Markdown of CBT text blocks, and the editor toolbar that writes it.</summary>
public class CbtMarkdownTests
{
    [Fact]
    public void Lines_become_headings_paragraphs_and_lists()
    {
        var blocks = CbtMarkdown.Parse("# Dose\n\nCTDIvol is\nper rotation.\n\n## Steps\n- One\n* Two\n1. First\n12. Twelfth\n### Note");
        Assert.Equal(
            [CbtTextBlockKind.Heading1, CbtTextBlockKind.Paragraph, CbtTextBlockKind.Heading2, CbtTextBlockKind.Bullet, CbtTextBlockKind.Bullet,
                CbtTextBlockKind.Numbered, CbtTextBlockKind.Numbered, CbtTextBlockKind.Heading3],
            blocks.Select(b => b.Kind));
        Assert.Equal("CTDIvol is per rotation.", string.Concat(blocks[1].Spans.Select(s => s.Text)));
        Assert.Equal(12, blocks[6].Number);
    }

    [Fact]
    public void Inline_marks_style_their_text_and_links_need_a_web_address()
    {
        var spans = CbtMarkdown.Inline("Keep **dose** *low*, see [ACR](https://www.acr.org) and `kVp`.");
        Assert.Contains(spans, s => s is { Text: "dose", Bold: true });
        Assert.Contains(spans, s => s is { Text: "low", Italic: true });
        Assert.Contains(spans, s => s is { Text: "ACR", Url: "https://www.acr.org" });
        Assert.Contains(spans, s => s is { Text: "kVp", Code: true });

        var unsafeLink = CbtMarkdown.Inline("[click](javascript:alert(1))");
        Assert.DoesNotContain(unsafeLink, s => s.Url is not null);
    }

    [Fact]
    public void A_stray_mark_shows_as_plain_text()
    {
        Assert.Equal("2 * 3 = 6 and snake_case_name, **open", CbtMarkdown.PlainText("2 * 3 = 6 and snake_case_name, **open"));
        Assert.Empty(CbtMarkdown.Parse("   \n  "));
    }

    [Fact]
    public void The_toolbar_wraps_the_selection_and_prefixes_lines()
    {
        var editor = new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Physics, null, CbtKinds.Text) { Body = "Dose matters" };
        (int, int)? requested = null;
        editor.SelectionRequested += (s, l) => requested = (s, l);

        editor.Selection = (0, 4);
        editor.BoldCommand.Execute(null);
        Assert.Equal("**Dose** matters", editor.Body);
        Assert.Equal((2, 4), requested);

        editor.Body = "one\ntwo";
        editor.Selection = (0, 7);
        editor.NumberedListCommand.Execute(null);
        Assert.Equal("1. one\n2. two", editor.Body);

        editor.Body = string.Empty;
        editor.Selection = (0, 0);
        editor.InsertLinkCommand.Execute(null);
        Assert.Equal("[link text](https://)", editor.Body);
    }

    [Fact]
    public void Source_and_Preview_are_tabs_and_opening_the_source_keeps_the_preview()
    {
        var editor = new CbtItemEditorViewModel(new ShadUI.DialogManager(), CbtLibraries.Physics, null, CbtKinds.Text);
        Assert.Equal(CbtItemEditorViewModel.SideBySideTab, editor.TextTab);            // a new text: source beside the preview
        Assert.True(editor.IsSourceOpen && editor.IsPreviewOpen);

        editor.TextTab = CbtItemEditorViewModel.SourceTab;
        Assert.True(editor.IsSourceOpen);
        Assert.False(editor.IsPreviewOpen);

        editor.TextTab = CbtItemEditorViewModel.PreviewTab;
        Assert.False(editor.IsSourceOpen);
        Assert.True(editor.IsPreviewOpen);

        editor.IsSourceOpen = true;                                                    // as Typst errors do
        Assert.Equal(CbtItemEditorViewModel.SideBySideTab, editor.TextTab);
        Assert.False(editor.IsDirty);
    }
}
