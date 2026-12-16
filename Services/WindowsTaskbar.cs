using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Avalonia.Controls;

namespace Olympus_2.Services;

/// <summary>
/// The Windows taskbar list (jump list) through the shell's COM interfaces (Q85). Each line starts Olympus with one of the fixed words
/// of <see cref="AppRequest"/>; a running Olympus takes it over the pipe. Ids and method order are those of <c>shobjidl_core.h</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsTaskbarList : ITaskbarList
{
    private const string RecentCaption = "Recent units";
    private static readonly Guid TitleKey = new("F29F85E0-4FF9-1068-AB91-08002B27B3D9");

    public bool IsSupported => true;

    public void Show(IReadOnlyList<TaskbarUnit> units)
    {
        // A development build that runs as "dotnet Olympus_2.dll" has no program of its own to start.
        if (Environment.ProcessPath is not { } program || System.IO.Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) return;
        object? made = null;
        try
        {
            made = new DestinationList();
            var list = (ICustomDestinationList)made;
            var arrayId = typeof(IObjectArray).GUID;
            Check(list.BeginList(out _, in arrayId, out var removed));
            var gone = Arguments((IObjectArray)removed);
            var recent = New();
            var count = 0;
            foreach (var unit in units)
            {
                var arguments = new AppRequest(AppRequestKind.OpenUnit, unit.Uid).ToLine();
                if (gone.Contains(arguments)) continue;   // the person took it off the list; Windows refuses it
                Check(recent.AddObject(Link(program, arguments, unit.Title)));
                count++;
            }
            // Windows refuses a category when the person turned recent items off in Windows: the rest of the list still shows.
            if (count > 0 && list.AppendCategory(RecentCaption, (IObjectArray)recent) < 0) LogService.Info("Windows does not show recent units on the taskbar");

            var tasks = New();
            Check(tasks.AddObject(Link(program, new AppRequest(AppRequestKind.NewFollowUp).ToLine(), "New follow-up")));
            Check(list.AddUserTasks((IObjectArray)tasks));
            Check(list.CommitList());
        }
        catch (Exception e) when (e is COMException or InvalidCastException or UnauthorizedAccessException or ArgumentException or NotImplementedException
            or System.IO.IOException or OutOfMemoryException)   // Windows error codes of a list folder that is gone, redirected or full come as these two
        {
            LogService.Warn("Could not set the taskbar list", e);
        }
        finally
        {
            if (made is not null) Marshal.FinalReleaseComObject(made);
        }
    }

    private static IObjectCollection New() => (IObjectCollection)new ObjectCollection();

    private static HashSet<string> Arguments(IObjectArray links)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        Check(links.GetCount(out var count));
        var id = typeof(IShellLink).GUID;
        for (uint i = 0; i < count; i++)
        {
            if (links.GetAt(i, in id, out var item) < 0 || item is not IShellLink link) continue;
            var text = new StringBuilder(1024);
            if (link.GetArguments(text, text.Capacity) >= 0) found.Add(text.ToString());
        }
        return found;
    }

    private static object Link(string program, string arguments, string title)
    {
        object made = new ShellLink();
        var link = (IShellLink)made;
        Check(link.SetPath(program));
        Check(link.SetArguments(arguments));
        Check(link.SetIconLocation(program, 0));
        var store = (IPropertyStore)made;
        var key = new PropertyKey { Format = TitleKey, Id = 2 };
        var value = new PropertyText { Type = 31, Text = Marshal.StringToCoTaskMemUni(title) };   // VT_LPWSTR
        try
        {
            Check(store.SetValue(in key, in value));
            Check(store.Commit());
        }
        finally
        {
            Marshal.FreeCoTaskMem(value.Text);
        }
        return made;
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PropertyKey
    {
        public Guid Format;
        public uint Id;
    }

    /// <summary>A PROPVARIANT that holds a text.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyText
    {
        public ushort Type;
        public ushort Reserved1, Reserved2, Reserved3;
        public IntPtr Text;
        public IntPtr Rest;
    }

    [ComImport, Guid("77f10cf0-3db5-4966-b520-b7c54fd35ed6")]
    private class DestinationList;

    [ComImport, Guid("2d3468c1-36a7-43b6-ac24-d3f02fd9607a")]
    private class ObjectCollection;

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, Guid("6332debf-87b5-4670-90c0-5e57b408a49e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICustomDestinationList
    {
        [PreserveSig] int SetAppID([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int BeginList(out uint slots, in Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object removed);
        [PreserveSig] int AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string name, IObjectArray items);
        [PreserveSig] int AppendKnownCategory(int category);
        [PreserveSig] int AddUserTasks(IObjectArray items);
        [PreserveSig] int CommitList();
    }

    [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, in Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object item);
    }

    /// <summary>Derives from IObjectArray: its two methods come first.</summary>
    [ComImport, Guid("5632b1a4-e38a-400a-928a-d4cd63230295"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, in Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object item);
        [PreserveSig] int AddObject([MarshalAs(UnmanagedType.IUnknown)] object item);
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        [PreserveSig] int GetPath(IntPtr path, int length, IntPtr data, uint flags);
        [PreserveSig] int GetIDList(out IntPtr list);
        [PreserveSig] int SetIDList(IntPtr list);
        [PreserveSig] int GetDescription(IntPtr text, int length);
        [PreserveSig] int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        [PreserveSig] int GetWorkingDirectory(IntPtr text, int length);
        [PreserveSig] int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string text);
        [PreserveSig] int GetArguments([MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int length);
        [PreserveSig] int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string text);
        [PreserveSig] int GetHotkey(out ushort key);
        [PreserveSig] int SetHotkey(ushort key);
        [PreserveSig] int GetShowCmd(out int command);
        [PreserveSig] int SetShowCmd(int command);
        [PreserveSig] int GetIconLocation(IntPtr text, int length, out int index);
        [PreserveSig] int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        [PreserveSig] int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        [PreserveSig] int Resolve(IntPtr window, uint flags);
        [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out PropertyText value);
        [PreserveSig] int SetValue(in PropertyKey key, in PropertyText value);
        [PreserveSig] int Commit();
    }
}

/// <summary>The taskbar list and the key of Windows, for the main window.</summary>
[SupportedOSPlatform("windows")]
public static class WindowsDesktopShortcuts
{
    public static DesktopShortcuts For(TopLevel window) => DesktopShortcuts.For(() => new WindowsTaskbarList(), () => new WindowsGlobalKey(window));
}

/// <summary>A key for every program through <c>RegisterHotKey</c> (Q85), on the main window. Windows frees it when the process ends.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsGlobalKey : IGlobalKey
{
    private const int Id = 0x4F4C;              // any number below 0xC000
    private const uint HotKeyMessage = 0x312;   // WM_HOTKEY
    private const uint NoRepeat = 0x4000;       // MOD_NOREPEAT
    private readonly TopLevel _window;
    private Action? _pressed;
    private IntPtr _handle;

    public WindowsGlobalKey(TopLevel window)
    {
        _window = window;
        Win32Properties.AddWndProcHookCallback(window, OnMessage);
    }

    public bool IsSupported => true;

    public bool Register(GlobalKeyChoice key, Action pressed)
    {
        Unregister();
        if (_window.TryGetPlatformHandle()?.Handle is not { } handle || handle == IntPtr.Zero) return false;
        if (!RegisterHotKey(handle, Id, key.Modifiers | NoRepeat, key.Key)) return false;
        _handle = handle;
        _pressed = pressed;
        return true;
    }

    public void Unregister()
    {
        if (_handle != IntPtr.Zero) UnregisterHotKey(_handle, Id);
        _handle = IntPtr.Zero;
        _pressed = null;
    }

    private IntPtr OnMessage(IntPtr window, uint message, IntPtr first, IntPtr second, ref bool handled)
    {
        if (message != HotKeyMessage || first != Id) return IntPtr.Zero;
        handled = true;
        _pressed?.Invoke();
        return IntPtr.Zero;
    }

#pragma warning disable SYSLIB1054 // Plain DllImport, as in TaskbarFlash: simple, blittable signatures.
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
#pragma warning restore SYSLIB1054
}
