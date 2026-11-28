using System.ComponentModel;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Boards;
using Olympus_2.Models.Imaging;
using Olympus_2.Services.Imaging;
using Olympus_2.Models.Reporting;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.ViewModels.Boards;
using Olympus_2.Views;
using Olympus_2.Views.Boards;
using Window = Avalonia.Controls.Window;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Views;

/// <summary>
/// The drag start of the six views that begin a drag (the block canvas, the block palette, the board, the outline pane, the walkthrough
/// steps and the viewer's series list): a press followed by a move past the drag threshold calls <c>DragDrop.DoDragDropAsync</c> once with
/// the view's data and effects, the view's "drag ended" cleanup runs afterwards, also when the drag throws, and a drag that throws still
/// reaches the dispatcher's unhandled-exception path (the crash handler). Characterisation tests: they pin the behaviour of the six
/// hand-copied starts, so they pass on the old code and on <c>DragStart</c>.
/// </summary>
public class DragStartTests
{
    /// <summary>
    /// A stand-in for Avalonia's platform drag source. The interface cannot be implemented by user code (it has an internal member), so
    /// the implementation is emitted at run time into a dynamic assembly that may ignore Avalonia.Base's access checks. The headless
    /// platform has no drag source, so without this stand-in <c>DragDrop.DoDragDropAsync</c> returns at once and nothing can be observed.
    /// </summary>
    public sealed class FakeDragSource
    {
        private static readonly Type Emitted = Emit();

        /// <summary>The drag source the emitted type forwards to (the tests run one at a time in the headless session).</summary>
        public static Func<PointerPressedEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>>? Handler;

        public List<(IDataTransfer Data, DragDropEffects Effects)> Calls { get; } = new();
        public Exception? Failure { get; set; }

        public FakeDragSource()
        {
            Handler = (press, data, effects) =>
            {
                Calls.Add((data, effects));
                return Failure is { } failure ? Task.FromException<DragDropEffects>(failure) : Task.FromResult(DragDropEffects.None);
            };
            // AvaloniaLocator.CurrentMutable is internal to Avalonia: bound by reflection.
            var instance = (IPlatformDragSource)Activator.CreateInstance(Emitted)!;
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
            var mutable = typeof(AvaloniaLocator).GetProperty("CurrentMutable", all)!.GetValue(null)!;
            var helper = mutable.GetType().GetMethod("Bind", all)!.MakeGenericMethod(typeof(IPlatformDragSource)).Invoke(mutable, null)!;
            helper.GetType().GetMethod("ToConstant", all)!.MakeGenericMethod(typeof(IPlatformDragSource)).Invoke(helper, new object[] { instance });
        }

        private static Type Emit()
        {
            var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("DragStartTests.Emitted"), AssemblyBuilderAccess.Run);
            assembly.SetCustomAttribute(new CustomAttributeBuilder(
                typeof(IgnoresAccessChecksToAttribute).GetConstructor(new[] { typeof(string) })!, new object[] { "Avalonia.Base" }));
            var module = assembly.DefineDynamicModule("DragStartTests.Emitted");
            var type = module.DefineType("EmittedDragSource", TypeAttributes.Public | TypeAttributes.Sealed, typeof(object), new[] { typeof(IPlatformDragSource) });
            var handler = typeof(FakeDragSource).GetField(nameof(Handler))!;
            foreach (var method in typeof(IPlatformDragSource).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                var parameters = method.GetParameters().Select(p => p.ParameterType).ToArray();
                var builder = type.DefineMethod(method.Name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
                    method.ReturnType, parameters);
                var il = builder.GetILGenerator();
                if (method.Name == "DoDragDropAsync" && parameters.Length == 3)
                {
                    il.Emit(OpCodes.Ldsfld, handler);
                    il.Emit(OpCodes.Ldarg_1);
                    il.Emit(OpCodes.Ldarg_2);
                    il.Emit(OpCodes.Ldarg_3);
                    il.Emit(OpCodes.Callvirt, handler.FieldType.GetMethod("Invoke")!);
                    il.Emit(OpCodes.Ret);
                }
                else
                {
                    il.Emit(OpCodes.Newobj, typeof(NotSupportedException).GetConstructor(Type.EmptyTypes)!);
                    il.Emit(OpCodes.Throw);
                }
                type.DefineMethodOverride(builder, method);
            }
            return type.CreateType();
        }
    }

    private static FakeDragSource Install() => new();

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A point inside a control (fractions of its width and height), in the window's coordinates.</summary>
    private static Point At(Window window, Control control, double fx = 0.5, double fy = 0.5) =>
        control.TranslatePoint(new Point(control.Bounds.Width * fx, control.Bounds.Height * fy), window)!.Value;

    /// <summary>
    /// Presses at <paramref name="from"/>, moves a little (under the threshold: no drag) and then past it, and moves on again (the press
    /// is spent: no second drag). Returns the exception that reached the dispatcher's unhandled path, if any.
    /// </summary>
    private static Exception? Drag(Window window, FakeDragSource source, Point from)
    {
        Exception? unhandled = null;
        void OnUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs e)
        {
            unhandled = e.Exception;
            e.Handled = true;
        }

        var before = source.Calls.Count;
        Dispatcher.UIThread.UnhandledException += OnUnhandled;
        try
        {
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(from + new Vector(2, 0));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, source.Calls.Count);
            window.MouseMove(from + new Vector(20, 0));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before + 1, source.Calls.Count);
            window.MouseMove(from + new Vector(40, 0));
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before + 1, source.Calls.Count);
            window.MouseUp(from + new Vector(40, 0), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            Dispatcher.UIThread.UnhandledException -= OnUnhandled;
        }
        return unhandled;
    }

    /// <summary>Runs the drag twice: once ending normally, once throwing (the exception must still reach the unhandled path). Cleanup is armed before each.</summary>
    private static void AssertDragStart(Window window, FakeDragSource source, Point from, DragDropEffects effects,
        Action<IDataTransfer> checkData, Action arm, Action checkCleaned)
    {
        arm();
        Assert.Null(Drag(window, source, from));
        var call = Assert.Single(source.Calls);
        Assert.Equal(effects, call.Effects);
        checkData(call.Data);
        checkCleaned();

        arm();
        source.Failure = new InvalidOperationException("the drag failed");
        var unhandled = Drag(window, source, from);
        Assert.Equal(2, source.Calls.Count);
        Assert.Equal("the drag failed", unhandled?.Message);
        checkCleaned();
    }

    private static DataFormat<string> FormatOf(Type view, string field) =>
        (DataFormat<string>)view.GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    // ------------------------------------------------------------------ report designer

    private sealed class FakeHost : ILayoutHost
    {
        public FakeHost(ReportLayout layout) => Layout = layout;

        public event PropertyChangedEventHandler? PropertyChanged;

        public ReportLayout Layout { get; }

        public string? SelectedBlockId { get; set; }

        public bool CanEdit => true;

        public IReadOnlyList<TestChoice> TestChoices { get; } = Array.Empty<TestChoice>();

        public IReadOnlyList<string> SectionChoices { get; } = Array.Empty<string>();

        public bool Apply(LayoutEdit edit)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Layout)));
            return edit.Ok;
        }
    }

    private static FakeHost HostWith(params ReportBlock[] body)
    {
        var layout = new ReportLayout();
        layout.Body.AddRange(body);
        return new FakeHost(layout);
    }

    [AvaloniaFact]
    public void A_block_card_dragged_on_the_canvas_moves_and_the_drop_line_is_hidden_afterwards_even_when_the_drag_throws()
    {
        var canvas = new BlockCanvas { Host = HostWith(new ReportBlock { Type = "text", Id = "b1" }, new ReportBlock { Type = "text", Id = "b2" }) };
        var window = TestWindows.Show(canvas, 1200, 800);
        try
        {
            Settle(window);
            var source = Install();
            var card = canvas.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("BlockCard") && Equals(b.Tag, "b2"));
            var dropLine = (Border)typeof(BlockCanvas).GetField("_dropLine", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(canvas)!;
            AssertDragStart(window, source, At(window, card, 0.3, 0.5), DragDropEffects.Move,
                data => Assert.Equal(new BlockDragItem(null, "b2"), BlockDrag.TryGet(data)),
                () => dropLine.IsVisible = true,
                () => Assert.False(dropLine.IsVisible));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_palette_entry_dragged_out_of_the_palette_copies_and_a_throwing_drag_still_surfaces()
    {
        var host = HostWith(new ReportBlock { Type = "text", Id = "b1" });
        var vm = new BlockPaletteViewModel(host);
        var pane = new BlockPalettePane { DataContext = vm };
        var window = TestWindows.Show(pane, 420, 3600);
        try
        {
            Settle(window);
            var source = Install();
            var item = pane.GetVisualDescendants().OfType<ListBoxItem>().First();
            var entry = (PaletteEntry)item.DataContext!;
            // The palette has no "drag ended" cleanup: the pointer press is spent, which Drag checks (no second drag).
            AssertDragStart(window, source, At(window, item, 0.3, 0.5), DragDropEffects.Copy,
                data => Assert.Equal(new BlockDragItem(entry.Id, null), BlockDrag.TryGet(data)),
                () => { }, () => { });
        }
        finally { window.Close(); }
    }

    // ------------------------------------------------------------------ test designer

    [AvaloniaFact]
    public void A_test_row_dragged_in_the_outline_moves_and_the_drop_line_is_hidden_afterwards_even_when_the_drag_throws()
    {
        var definition = new SuiteDefinition();
        definition.Tests.Add(new SuiteTest { Id = "t1", Name = "Alpha", Section = "First" });
        definition.Tests.Add(new SuiteTest { Id = "t2", Name = "Bravo", Section = "First" });
        var pane = new OutlinePane { DataContext = new OutlineViewModel(definition, () => { }) };
        var window = TestWindows.Show(pane, 1200, 800);
        try
        {
            Settle(window);
            var source = Install();
            var row = pane.GetVisualDescendants().OfType<ListBoxItem>().First(i => (i.DataContext as OutlineRow)?.Test?.Id == "t2");
            var dropLine = pane.GetVisualDescendants().OfType<Control>().Single(c => c.Name == "DropLine");
            var format = FormatOf(typeof(OutlinePane), "TestFormat");
            AssertDragStart(window, source, At(window, row, 0.1, 0.5), DragDropEffects.Move,
                data => Assert.Equal("t2", data.TryGetValue(format)),
                () => dropLine.IsVisible = true,
                () => Assert.False(dropLine.IsVisible));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_step_card_dragged_in_the_walkthrough_moves_and_the_drop_line_is_hidden_afterwards_even_when_the_drag_throws()
    {
        var test = new SuiteTest { Id = "walk", Name = "Walkthrough", Section = "S" };
        test.Walkthrough.Steps = new List<WalkthroughStep> { new() { Text = "First step." }, new() { Text = "Second step." } };
        var folder = "TestSuites/images-drag-" + Guid.NewGuid().ToString("N");
        var editor = new TestEditorViewModel(test, () => { }, null, new TestEditorContext
        {
            ImageStore = new ContentImageStore(folder),
            Modality = Modalities.CT,
            UnitSource = () => new List<Units>()
        });
        var panel = new WalkthroughStepsPanel { DataContext = editor.Walkthrough };
        var window = TestWindows.Show(panel, 1400, 1600);
        try
        {
            Settle(window);
            var source = Install();
            var cards = panel.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "StepList").GetVisualDescendants().OfType<ListBoxItem>().ToList();
            Assert.Equal(2, cards.Count);
            var dropLine = new Border { IsVisible = true };
            var field = typeof(WalkthroughStepsPanel).GetField("_dropLine", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var format = FormatOf(typeof(WalkthroughStepsPanel), "StepFormat");
            // A card is dragged by its number or its empty parts: look for a point on the second card that is none of the excluded children.
            Point? from = null;
            for (var fy = 0.02; fy < 1 && from is null; fy += 0.04)
                foreach (var fx in new[] { 0.01, 0.03, 0.06, 0.5, 0.95, 0.98 })
                {
                    var point = At(window, cards[1], fx, fy);
                    if (window.InputHitTest(point) is not Visual hit || !ReferenceEquals(hit.FindAncestorOfType<ListBoxItem>(includeSelf: true), cards[1])) continue;
                    if (hit.FindAncestorOfType<TextBox>(includeSelf: true) != null || hit.FindAncestorOfType<Button>(includeSelf: true) != null
                        || hit.FindAncestorOfType<Image>(includeSelf: true) != null
                        || hit.GetSelfAndVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains("StepDropZone"))) continue;
                    from = point;
                    break;
                }
            Assert.NotNull(from);
            AssertDragStart(window, source, from!.Value, DragDropEffects.Move,
                data => Assert.Equal("1", data.TryGetValue(format)),
                () =>
                {
                    dropLine.IsVisible = true;
                    field.SetValue(panel, dropLine);
                },
                () =>
                {
                    Assert.False(dropLine.IsVisible);
                    Assert.Null(field.GetValue(panel));
                });
        }
        finally
        {
            window.Close();
            editor.Dispose();
        }
    }

    // ------------------------------------------------------------------ boards

    [AvaloniaFact]
    public void A_board_card_dragged_on_the_board_moves_and_the_drop_targets_are_cleared_afterwards_even_when_the_drag_throws()
    {
        using var db = TestDatabase.Create();
        var admin = AddAccount("bp-admin", AccessLevels.Administrator);
        GlobalConfig.currentUser = admin;
        var board = TaskBoardManager.GetDefaultBoard()!;
        CalendarTaskRepository.SaveTask(new CalendarTask
        {
            Name = "Annual survey", StartAt = DateTime.Today.AddHours(9), EndAt = DateTime.Today.AddHours(11), IsScheduled = true,
            AssignedUserId = admin.UserId!.Value, ColumnId = board.FirstOf(BoardColumnType.ToDo)!.Id
        }, [], [], admin);
        var page = new BoardsViewModel();
        var window = TestWindows.Show(new BoardsView { DataContext = page }, 2200, 1300);
        try
        {
            Settle(window);
            var source = Install();
            var view = window.GetVisualDescendants().OfType<BoardView>().Single();
            var item = view.GetVisualDescendants().OfType<ListBoxItem>().Single(i => (i.DataContext as BoardCardViewModel)?.Title == "Annual survey");
            var card = (BoardCardViewModel)item.DataContext!;
            AssertDragStart(window, source, At(window, item, 0.3, 0.5), DragDropEffects.Move,
                data => Assert.Same(card, BoardCardDrag.TryGet(data)),
                () => page.Board.Columns[1].IsDropTarget = true,
                () => Assert.All(page.Board.Columns, c => Assert.False(c.IsDropTarget)));
        }
        finally { window.Close(); }
    }

    // ------------------------------------------------------------------ DICOM viewer

    [AvaloniaFact]
    public async Task A_series_row_dragged_in_the_viewer_copies_and_a_throwing_drag_still_surfaces()
    {
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(Path.Combine(t.Path, "a"), 4, seriesDescription: "A");
        using var vm = new DicomViewerViewModel();
        await vm.ImportPathsAsync(new[] { t.Path });
        var view = new DicomViewerView { DataContext = vm };
        var window = TestWindows.Show(view, 1200, 800);
        try
        {
            Settle(window);
            var source = Install();
            var list = view.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "SeriesList");
            var item = list.GetVisualDescendants().OfType<ListBoxItem>().First();
            var series = (ImportedSeriesItem)item.DataContext!;
            // The series list has no "drag ended" cleanup: the pointer press is spent, which Drag checks (no second drag).
            AssertDragStart(window, source, At(window, item, 0.3, 0.5), DragDropEffects.Copy,
                data => Assert.Same(series, SeriesDrag.TryGet(data)),
                () => { }, () => { });
        }
        finally { window.Close(); }
    }
}
