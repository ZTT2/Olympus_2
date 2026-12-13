using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.Views;

/// <summary>
/// Settings › Sidebar pages (SET.15) in the sidebar: the account's hidden pages are taken out and the pages of each section put in
/// its order; a section label or separator never moves, and a control after a page (the site switcher) moves with it. Applied
/// when the shell gets its view model, and again whenever the account saves its layout.
/// </summary>
public partial class HomeView
{
    /// <summary>Each sidebar panel's children as the markup made them, so every layout starts from the same list.</summary>
    private readonly Dictionary<Panel, List<Control>> _sidebarOriginal = new();

    private bool _sidebarLayoutHooked;

    /// <summary>A layout waits for the shell to be in the window (<see cref="ApplySidebarLayout"/>).</summary>
    private bool _sidebarPending;

    private bool _sidebarPendingStart;

    private void ApplyWhenAttached(object? sender, Avalonia.VisualTreeAttachmentEventArgs e)
    {
        AttachedToVisualTree -= ApplyWhenAttached;
        _sidebarPending = false;
        var start = _sidebarPendingStart;
        _sidebarPendingStart = false;
        ApplySidebarLayout(start);
    }

    private void HookSidebarLayout()
    {
        if (_sidebarLayoutHooked) return;
        _sidebarLayoutHooked = true;
        SidebarLayoutStore.Changed += OnSidebarLayoutChanged;
        DetachedFromVisualTree += (_, _) =>
        {
            SidebarLayoutStore.Changed -= OnSidebarLayoutChanged;
            _sidebarLayoutHooked = false;
        };
    }

    private void OnSidebarLayoutChanged(int userId)
    {
        if (GlobalConfig.currentUser?.UserId == userId) ApplySidebarLayout(startOfSession: false);
    }

    /// <summary>Puts the signed-in account's layout on the sidebar; at the start of a session also folds it when asked.</summary>
    internal void ApplySidebarLayout(bool startOfSession)
    {
        // Only while the shell is in the window: pages moved while it is not (at the next sign-in) lost their
        // $parent[Window] bindings, so a hidden page (the trainee's Equipment Manager) showed and an administrator page hid.
        if (TopLevel.GetTopLevel(this) is null)
        {
            _sidebarPendingStart |= startOfSession;
            if (_sidebarPending) return;
            _sidebarPending = true;
            AttachedToVisualTree += ApplyWhenAttached;
            return;
        }
        var layout = GlobalConfig.currentUser?.UserId is { } id ? SidebarLayoutStore.Default.Load(id) : new SidebarLayout();
        if (_sidebarOriginal.Count == 0)
            foreach (var item in this.GetLogicalDescendants().OfType<ShadUI.SidebarItem>())
                if (item.Parent is Panel panel && !_sidebarOriginal.ContainsKey(panel))
                    _sidebarOriginal[panel] = panel.Children.ToList();
        foreach (var (panel, original) in _sidebarOriginal)
        {
            var arranged = Arrange(original, layout);
            if (panel.Children.SequenceEqual(arranged)) continue;
            panel.Children.Clear();
            panel.Children.AddRange(arranged);
        }
        if (startOfSession && layout.StartCollapsed) Toggler.IsChecked = false;
    }

    private static bool IsAnchor(Control c) => c is Separator || (c is TextBlock t && t.Classes.Contains("SectionLabel"));

    /// <summary>
    /// One panel's children in <paramref name="layout"/>: between anchors (section labels, separators) the pages are sorted and the
    /// hidden ones left out, each with the controls that follow it.
    /// </summary>
    internal static List<Control> Arrange(IReadOnlyList<Control> original, SidebarLayout layout)
    {
        var result = new List<Control>();
        var run = new List<(string Route, List<Control> Parts)>();
        var lead = new List<Control>();

        void Flush()
        {
            result.AddRange(lead);
            lead.Clear();
            var byRoute = new Dictionary<string, List<Control>>();
            var routes = new List<string>();
            foreach (var (route, parts) in run)
            {
                var key = route;
                while (byRoute.ContainsKey(key)) key += "+";   // the same page twice in one run keeps both
                byRoute[key] = parts;
                routes.Add(key);
            }
            foreach (var route in layout.Sort(routes))
                if (!layout.Hidden.Contains(route.TrimEnd('+'))) result.AddRange(byRoute[route]);
            run.Clear();
        }

        foreach (var c in original)
        {
            if (IsAnchor(c))
            {
                Flush();
                result.Add(c);
            }
            else if (c is ShadUI.SidebarItem item) run.Add((item.Route ?? string.Empty, [c]));
            else if (run.Count > 0) run[^1].Parts.Add(c);
            else lead.Add(c);
        }
        Flush();
        return result;
    }
}
