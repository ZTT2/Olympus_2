using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Reporting;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Xunit;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Reporting;

/// <summary>A client always gets a client copy; a physicist or administrator gets one unless Internal Copy is ticked (spec section 5.3).</summary>
public sealed class ClientCopyTests
{
    private const string InternalText = "InternalOnlyMarker";
    private const string PublicText = "PublicMarker";

    private static User UserAt(int level) => new() { Username = "u" + level, AccessLevel = level };

    [Theory]
    [InlineData(AccessLevels.Client, false, true)]
    [InlineData(AccessLevels.Client, true, true)]
    [InlineData(AccessLevels.Physicist, false, true)]
    [InlineData(AccessLevels.Physicist, true, false)]
    [InlineData(AccessLevels.Administrator, false, true)]
    [InlineData(AccessLevels.Administrator, true, false)]
    public void Render_options_follow_the_access_level_and_the_tick(int level, bool ticked, bool expectedClientCopy)
    {
        Assert.Equal(expectedClientCopy, UnitTestingViewModel.RenderOptionsFor(UserAt(level), ticked).ClientCopy);
    }

    [Fact]
    public void Nobody_signed_in_always_gets_a_client_copy()
    {
        Assert.True(UnitTestingViewModel.RenderOptionsFor(null, true).ClientCopy);
    }

    [AvaloniaTheory]   // builds the unit's testing view model, whose row selection belongs to the UI thread
    [InlineData(AccessLevels.Client, false)]
    [InlineData(AccessLevels.Physicist, true)]
    [InlineData(AccessLevels.Administrator, true)]
    public void Only_physicists_and_administrators_can_choose_an_internal_copy(int level, bool expected)
    {
        var previous = GlobalConfig.currentUser;
        try
        {
            GlobalConfig.currentUser = UserAt(level);
            var vm = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
            Assert.Equal(expected, vm.CanChooseInternalCopy);
            vm.InternalCopy = true;
            Assert.Equal(!expected, vm.CurrentRenderOptions().ClientCopy);
        }
        finally { GlobalConfig.currentUser = previous; }
    }

    [AvaloniaFact]
    public async Task A_real_pdf_leaves_the_internal_block_out_unless_a_physicist_ticks_Internal_Copy()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var previous = GlobalConfig.currentUser;
        try
        {
            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            var fixture = ReportFixtureSessions.Create().First();
            fixture.Session.TemplateVersionID = PublishTemplateWithInternalBlock();

            Assert.DoesNotContain(InternalText, await PdfTextFor(fixture, UserAt(AccessLevels.Client), true));
            Assert.DoesNotContain(InternalText, await PdfTextFor(fixture, UserAt(AccessLevels.Physicist), false));
            var internalCopy = await PdfTextFor(fixture, UserAt(AccessLevels.Physicist), true);
            Assert.Contains(InternalText, internalCopy);
            Assert.Contains(PublicText, internalCopy);
        }
        finally { GlobalConfig.currentUser = previous; }
    }

    private static int PublishTemplateWithInternalBlock()
    {
        var template = ReportTemplateManager.CreateTemplate("Client copy " + Guid.NewGuid().ToString("N"), "Any", null);
        var draft = ReportTemplateManager.CreateDraft(template.Id, null);
        var layout = new ReportLayout();
        layout.Body.Add(new ReportBlock { Type = "text", Id = "b1", Props = new JsonObject { ["text"] = PublicText } });
        var secret = new ReportBlock { Type = "text", Id = "b2", Props = new JsonObject { ["text"] = InternalText } };
        secret.Tags.Add("internal");
        layout.Body.Add(secret);
        ReportTemplateManager.SaveDraft(draft.Id, layout);
        Assert.True(ReportTemplateManager.Publish(draft.Id, "Client copy test").Published);
        return draft.Id;
    }

    /// <summary>The PDF text the unit testing view model's own producer makes for View Report and Export PDF, for the user and tick.</summary>
    private static async Task<string> PdfTextFor(ReportFixtureSession fixture, User user, bool ticked)
    {
        var previous = GlobalConfig.currentUser;
        try
        {
            GlobalConfig.currentUser = user;
            var vm = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
            vm.InternalCopy = ticked;
            var pdf = await vm.CreateReportPdfAsync(fixture.Site, fixture.Unit, fixture.Session);
            return string.Join("\n", PdfText.PageTexts(pdf));
        }
        finally { GlobalConfig.currentUser = previous; }
    }

    [AvaloniaFact]
    public void Loading_another_unit_clears_the_Internal_Copy_tick()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var previous = GlobalConfig.currentUser;
        try
        {
            GlobalConfig.currentUser = UserAt(AccessLevels.Physicist);
            var fixture = ReportFixtureSessions.Create().First();
            var vm = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
            vm.Load(fixture.Unit, fixture.Site);
            vm.InternalCopy = true;
            Assert.False(vm.CurrentRenderOptions().ClientCopy);

            vm.Load(fixture.Unit, fixture.Site);

            Assert.False(vm.InternalCopy);
            Assert.True(vm.CurrentRenderOptions().ClientCopy);
        }
        finally { GlobalConfig.currentUser = previous; }
    }

    [AvaloniaTheory]
    [InlineData(AccessLevels.Physicist, true)]
    [InlineData(AccessLevels.Administrator, true)]
    [InlineData(AccessLevels.Client, false)]
    public void The_testing_tab_shows_Internal_Copy_only_to_a_user_who_can_choose_it(int level, bool visible)
    {
        using var db = TestDatabase.Create(includeSuites: true);
        db.SkipAdminPasswordChange();
        var previous = GlobalConfig.currentUser;
        try
        {
            var fixture = ReportFixtureSessions.Create().First();
            GlobalConfig.currentUser = UserAt(level);
            var vm = new UnitTestingViewModel(new DialogManager(), readOnly: level == AccessLevels.Client, (_, _, _) => { });
            vm.Load(fixture.Unit, fixture.Site);
            var window = TestWindows.Show(new UnitTestingPanel { DataContext = vm }, 1200, 700);

            var panel = window.GetVisualDescendants().OfType<UnitTestingPanel>().Single();
            Assert.True(panel.Bounds.Width > 0 && panel.Bounds.Height > 0, $"panel bounds {panel.Bounds}");
            var box = panel.GetVisualDescendants().OfType<CheckBox>().SingleOrDefault(c => Equals(c.Content, "Internal Copy"));
            Assert.NotNull(box);
            Assert.Equal(visible, box!.IsEffectivelyVisible);
            window.Close();
        }
        finally { GlobalConfig.currentUser = previous; }
    }
}
