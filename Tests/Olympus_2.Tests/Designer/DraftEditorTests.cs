using System.Text.Json;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Designer;

/// <summary>The shared draft editing core: dirty tracking, Undo / Redo, coalescing, the 100-deep limit and autosave.</summary>
public sealed class DraftEditorTests
{
    private sealed class Doc
    {
        public string Name { get; set; } = "";
        public int Count { get; set; }
    }

    private sealed class FakeTimer : IDraftTimer
    {
        public event Action? Tick;
        public bool Running;
        public TimeSpan? Interval;

        public void Start(TimeSpan interval)
        {
            Running = true;
            Interval = interval;
        }

        public void Stop() => Running = false;

        public void Fire() => Tick?.Invoke();
    }

    private sealed class Rig
    {
        public DateTime Now = new(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc);
        public FakeTimer Timer = new();
        public int Saves;
        public string? NextError;
        public DraftEditorViewModel<Doc> Editor;

        public Rig()
        {
            Editor = new DraftEditorViewModel<Doc>(
                new Doc { Name = "start" },
                d => JsonSerializer.Serialize(d),
                s => JsonSerializer.Deserialize<Doc>(s)!,
                _ =>
                {
                    Saves++;
                    return NextError;
                },
                () => Now,
                Timer);
        }

        public void SetName(string name, string? field = "Name")
        {
            Editor.Working.Name = name;
            Editor.Edited(field);
        }

        public void SetCount(int count, string? field = "Count")
        {
            Editor.Working.Count = count;
            Editor.Edited(field);
        }

        public int CountUndos()
        {
            var n = 0;
            while (Editor.CanUndo && n < 1000)
            {
                Editor.Undo();
                n++;
            }

            return n;
        }
    }

    [Fact]
    public void Edit_makes_dirty_and_flush_saves_once()
    {
        var r = new Rig();
        Assert.False(r.Editor.IsDirty);
        r.SetName("a");
        Assert.True(r.Editor.IsDirty);
        Assert.True(r.Editor.CanUndo);

        Assert.True(r.Editor.Flush());
        Assert.Equal(1, r.Saves);
        Assert.False(r.Editor.IsDirty);

        Assert.True(r.Editor.Flush());
        Assert.Equal(1, r.Saves);
    }

    [Fact]
    public void Undo_restores_a_new_object_and_redo_reapplies()
    {
        var r = new Rig();
        r.SetName("one");
        r.Now = r.Now.AddSeconds(2);
        r.SetName("two");
        var restored = 0;
        r.Editor.Restored += (_, _) => restored++;
        var before = r.Editor.Working;

        r.Editor.Undo();
        Assert.Equal("one", r.Editor.Working.Name);
        Assert.NotSame(before, r.Editor.Working);
        Assert.Equal(1, restored);
        Assert.True(r.Editor.CanRedo);

        r.Editor.Redo();
        Assert.Equal("two", r.Editor.Working.Name);
        Assert.Equal(2, restored);
        Assert.False(r.Editor.CanRedo);

        r.Editor.Undo();
        r.Now = r.Now.AddSeconds(2);
        r.SetName("three");
        Assert.False(r.Editor.CanRedo);
        Assert.Equal(3, restored);
    }

    [Fact]
    public void Edits_in_the_same_field_within_a_second_are_one_entry()
    {
        var r = new Rig();
        r.SetName("a");
        r.Now = r.Now.AddSeconds(0.5);
        r.SetName("ab");
        Assert.Equal(1, r.CountUndos());
        Assert.Equal("start", r.Editor.Working.Name);
    }

    [Fact]
    public void Edits_in_the_same_field_1_5_seconds_apart_are_two_entries()
    {
        var r = new Rig();
        r.SetName("a");
        r.Now = r.Now.AddSeconds(1.5);
        r.SetName("ab");
        Assert.Equal(2, r.CountUndos());
    }

    [Fact]
    public void A_different_field_within_a_second_is_a_new_entry()
    {
        var r = new Rig();
        r.SetName("a");
        r.Now = r.Now.AddSeconds(0.2);
        r.SetName("ab");
        r.Now = r.Now.AddSeconds(0.2);
        r.SetCount(5);
        Assert.Equal(2, r.CountUndos());
    }

    [Fact]
    public void A_null_field_never_coalesces()
    {
        var r = new Rig();
        r.SetName("a", null);
        r.SetName("ab", null);
        r.SetName("abc", null);
        Assert.Equal(3, r.CountUndos());
    }

    [Fact]
    public void Undo_is_limited_to_100_steps()
    {
        var r = new Rig();
        for (var i = 1; i <= 105; i++)
        {
            r.Now = r.Now.AddSeconds(2);
            r.SetCount(i);
        }

        var n = 0;
        while (r.Editor.CanUndo && n < 200)
        {
            r.Editor.Undo();
            n++;
        }

        Assert.Equal(100, n);
        var count = r.Editor.Working.Count;
        r.Editor.Undo();
        Assert.Equal(count, r.Editor.Working.Count);
    }

    [Fact]
    public void Autosave_saves_on_the_timer_and_stops_it()
    {
        var r = new Rig();
        r.SetName("a");
        Assert.True(r.Timer.Running);
        Assert.Equal(TimeSpan.FromMinutes(2), r.Timer.Interval);

        r.Timer.Fire();
        Assert.Equal(1, r.Saves);
        Assert.False(r.Editor.IsDirty);
        Assert.False(r.Timer.Running);

        r.Timer.Fire();
        Assert.Equal(1, r.Saves);
    }

    [Fact]
    public void A_failed_save_keeps_the_draft_dirty_and_the_next_tick_retries()
    {
        var r = new Rig();
        r.SetName("a");
        r.NextError = "Disk is full";

        r.Timer.Fire();
        Assert.Equal(1, r.Saves);
        Assert.True(r.Editor.IsDirty);
        Assert.Equal("Disk is full", r.Editor.SaveError);
        Assert.True(r.Timer.Running);

        r.NextError = null;
        r.Timer.Fire();
        Assert.Equal(2, r.Saves);
        Assert.False(r.Editor.IsDirty);
        Assert.Equal("", r.Editor.SaveError);
    }

    [Fact]
    public void An_edit_that_changes_nothing_leaves_the_draft_clean()
    {
        var r = new Rig();
        r.Editor.Edited("Name");
        Assert.False(r.Editor.IsDirty);
        Assert.False(r.Editor.CanUndo);
        Assert.False(r.Timer.Running);
    }
}
