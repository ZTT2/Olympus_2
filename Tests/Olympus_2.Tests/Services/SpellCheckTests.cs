using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Services;
using Xunit;

namespace Olympus_2.Tests.Services;

[Collection("SpellCheck")]
public sealed class SpellCheckTests : IDisposable
{
    private sealed class FakeEngine : ISpellEngine
    {
        private static readonly HashSet<string> Good = new(StringComparer.OrdinalIgnoreCase)
            { "the", "check", "was", "passed", "and", "before", "service", "dose", "result", "retest", "write", "see", "name" };
        public bool IsCorrect(string word) => Good.Contains(word);
        public IReadOnlyList<string> Suggest(string word) => word == "chek" ? ["check", "chuck"] : [];
    }

    private readonly WritingOptions? _saved;

    public SpellCheckTests()
    {
        _saved = UiScaleService.Settings.Writing;
        UiScaleService.Settings.Writing = new WritingOptions();
        SpellCheck.ResetForTests();
        SpellCheck.NameSource = () => ["Mercy General", "Revolution"];
        SpellCheck.Engine = new FakeEngine();
    }

    public void Dispose()
    {
        UiScaleService.Settings.Writing = _saved ?? new WritingOptions();
        SpellCheck.ResetForTests();
    }

    [Fact]
    public void An_unknown_word_is_marked_with_its_place()
    {
        var found = SpellCheck.Find("The chek was passed");
        var one = Assert.Single(found);
        Assert.Equal(new Misspelling(4, 4, "chek"), one);
        Assert.Equal(["check", "chuck"], SpellCheck.Suggest("chek"));
    }

    [Fact]
    public void Physics_words_names_digits_capitals_and_addresses_are_left_alone()
    {
        Assert.Empty(SpellCheck.Find("Kerma and collimator and Siemens and mercy and Revolution"));
        Assert.Empty(SpellCheck.Find("CTDIvol kVp mAs AGD 5mm mm2 abc123 x2y"));
        Assert.Empty(SpellCheck.Find("write to name@example.com or see www.example.org or C:\\temp\\file"));
        Assert.Empty(SpellCheck.Find("an of is"));
        Assert.Empty(SpellCheck.Find("{Clientt} {Datee}"));   // a report token
    }

    [Fact]
    public void Adding_a_word_and_ignoring_a_word_stop_the_marks()
    {
        Assert.Single(SpellCheck.Find("the zorblax"));
        SpellCheck.IgnoreForNow("zorblax");
        Assert.Empty(SpellCheck.Find("the zorblax"));
        Assert.Single(SpellCheck.Find("the quibble"));
        UiScaleService.Settings.Writing!.PersonalWords.Add("Quibble");
        Assert.Empty(SpellCheck.Find("the quibble"));
    }

    [Fact]
    public void Every_make_and_model_in_Resources_is_in_the_dictionary()
    {
        using var db = Olympus_2.Tests.Infrastructure.TestDatabase.Create();
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.CT, Make = "Zyxtron", Model = "Quorbex 64" });
        ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Blorptek", Model = "Flumdrive" });
        SpellCheck.ResetForTests();
        SpellCheck.Engine = new FakeEngine();
        Assert.Empty(SpellCheck.Find("the zyxtron quorbex and blorptek flumdrive"));
        Assert.Equal(["xyzzy"], SpellCheck.Find("the xyzzy").Select(m => m.Word));
    }

    [Fact]
    public void Without_an_engine_nothing_is_marked()
    {
        SpellCheck.Engine = null;
        Assert.Empty(SpellCheck.Find("zzzz qqqq"));
    }

    [Fact]
    public void The_Windows_engine_when_present_knows_common_words_and_a_typo()
    {
        if (!OperatingSystem.IsWindows()) return;
        SpellCheck.ResetForTests();
        var engine = SpellCheck.Engine;
        if (engine is null) return;   // no English dictionary on this computer
        Assert.True(engine.IsCorrect("patient"));
        Assert.False(engine.IsCorrect("pateint"));
        Assert.Contains("patient", engine.Suggest("pateint"));
    }
}

[CollectionDefinition("SpellCheck", DisableParallelization = true)]
public sealed class SpellCheckCollection;
