using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Reflection;

namespace Olympus_2.ViewModels;

/// <summary>
/// Undo and Redo of what is entered in the testing dialog (item 28): each change of a tracked value (a reading, a target, a test's
/// notes or Not performed mark, the session's details, an input page's content) is a step. Typing in one field within
/// <see cref="MergeWindow"/> of the last change is one step, so Ctrl+Z takes back a word, not one letter. Undo puts the value
/// back through the same property, so everything that follows a change (results, the summary, autosave) follows an undo too.
/// Kept apart from the dialog so other editors (the survey) can use it.
/// </summary>
public sealed class TestEditHistory
{
    /// <summary>Changes of one value closer together than this are one step.</summary>
    public static readonly TimeSpan MergeWindow = TimeSpan.FromSeconds(1.5);

    /// <summary>The most steps kept; the oldest go first.</summary>
    public const int MaxSteps = 500;

    private sealed class Step(object target, string name, object? before, object? after, Action<object?> apply, DateTime at)
    {
        public object Target { get; } = target;
        public string Name { get; } = name;
        public object? Before { get; } = before;
        public object? After { get; set; } = after;
        public Action<object?> Apply { get; } = apply;
        public DateTime At { get; set; } = at;
    }

    private readonly List<Step> _undo = new();
    private readonly List<Step> _redo = new();
    private readonly Dictionary<(object, string), object?> _pending = new();

    /// <summary>The clock; tests replace it.</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    /// <summary>True while an undo or redo puts a value back (its change is not a new step).</summary>
    public bool IsApplying { get; private set; }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Raised when <see cref="CanUndo"/> or <see cref="CanRedo"/> may have changed.</summary>
    public event Action? Changed;

    /// <summary>Records a change of <paramref name="name"/> on <paramref name="target"/>; <paramref name="apply"/> sets it again.</summary>
    public void Record(object target, string name, object? before, object? after, Action<object?> apply)
    {
        if (IsApplying || Equals(before, after)) return;
        var now = Clock();
        var last = _undo.Count > 0 ? _undo[^1] : null;
        if (last is not null && ReferenceEquals(last.Target, target) && last.Name == name && now - last.At < MergeWindow && _redo.Count == 0)
        {
            last.After = after;
            last.At = now;
            if (Equals(last.Before, last.After)) _undo.RemoveAt(_undo.Count - 1);   // typed back to where it started
        }
        else
        {
            _undo.Add(new Step(target, name, before, after, apply, now));
            if (_undo.Count > MaxSteps) _undo.RemoveAt(0);
        }
        _redo.Clear();
        Changed?.Invoke();
    }

    /// <summary>Takes back the last step; false when there is none.</summary>
    public bool Undo() => Move(_undo, _redo, s => s.Before);

    /// <summary>Does the last undone step again; false when there is none.</summary>
    public bool Redo() => Move(_redo, _undo, s => s.After);

    private bool Move(List<Step> from, List<Step> to, Func<Step, object?> value)
    {
        if (from.Count == 0) return false;
        var step = from[^1];
        from.RemoveAt(from.Count - 1);
        IsApplying = true;
        try { step.Apply(value(step)); }
        finally { IsApplying = false; }
        step.At = DateTime.MinValue;   // never merged with the next change
        to.Add(step);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Forgets every step (after a save the history starts again).</summary>
    public void Clear()
    {
        if (_undo.Count == 0 && _redo.Count == 0) return;
        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke();
    }

    /// <summary>
    /// Tracks the named properties of <paramref name="source"/> (an ObservableObject): each change becomes a step that sets the
    /// property back. Properties without a public setter are skipped.
    /// </summary>
    public void Track(object source, params string[] names)
    {
        if (source is not INotifyPropertyChanging changing || source is not INotifyPropertyChanged changed) return;
        var properties = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
        foreach (var name in names)
            if (source.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is { CanRead: true, CanWrite: true } p)
                properties[name] = p;
        if (properties.Count == 0) return;

        changing.PropertyChanging += (_, e) =>
        {
            if (e.PropertyName is { } n && properties.TryGetValue(n, out var p)) _pending[(source, n)] = p.GetValue(source);
        };
        changed.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not { } n || !properties.TryGetValue(n, out var p) || !_pending.Remove((source, n), out var before)) return;
            Record(source, n, before, p.GetValue(source), v => p.SetValue(source, v));
        };
    }

    /// <summary>Calls <paramref name="attach"/> for each item already in <paramref name="items"/> and each one added later.</summary>
    public static void ForEach<T>(IEnumerable<T> items, Action<T> attach)
    {
        foreach (var item in items) attach(item);
        if (items is INotifyCollectionChanged collection)
            collection.CollectionChanged += (_, e) =>
            {
                if (e.NewItems is null) return;
                foreach (var item in e.NewItems) if (item is T t) attach(t);
            };
    }
}
