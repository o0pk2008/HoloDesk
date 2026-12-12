using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HoloDesk;
record Item(string Name, Rect Bounds, string? Path, ImageSource? Icon, nint Handle = 0);
static class Shell
{
    delegate bool EnumCallback(nint h, nint p);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint FindWindowEx(nint parent, nint after, string name, string? title);
    [DllImport("user32")] public static extern bool RegisterHotKey(nint h, int id, uint mods, uint key);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] static extern bool IsIconic(nint h);
    [DllImport("user32")] static extern nint GetWindow(nint h, int what);
    [DllImport("user32")] static extern nint GetShellWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint h, StringBuilder title, int max);
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] public static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32")] public static extern bool PostMessage(nint h, int msg, nint wp, nint lp);
    [DllImport("user32")] static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] static extern bool EnumWindows(EnumCallback next, nint arg);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint hwnd, int attr, out Box value, int size);
    [StructLayout(LayoutKind.Sequential)] public struct Box { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Info
    {
        public nint hIcon; public int icon; public uint attrs;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string display;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
    }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern nint SHGetFileInfo(string path, uint attrs, out Info info, uint size, uint flags);
    static ImageSource? Icon(string path)
    {
        if (SHGetFileInfo(path, 0, out var info, (uint)Marshal.SizeOf<Info>(), 0x100) == 0 || info.hIcon == 0) return null;
        try { var source = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); source.Freeze(); return source; }
        finally { DestroyIcon(info.hIcon); }
    }
    static nint DesktopList()
    {
        nint view = 0;
        EnumWindows((h, p) => { view = FindWindowEx(h, 0, "SHELLDLL_DefView", null); return view == 0; }, 0);
        return view == 0 ? 0 : FindWindowEx(view, 0, "SysListView32", null);
    }
    public static List<Item> Icons()
    {
        var result = new List<Item>();
        var list = DesktopList();
        if (list == 0 || !IsWindowVisible(list)) return result;
        var dir = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory };
        var paths = dir.Select(Environment.GetFolderPath).Where(Directory.Exists).SelectMany(d => Directory.EnumerateFileSystemEntries(d, "*", new EnumerationOptions { IgnoreInaccessible = true })).ToArray();
        var children = AutomationElement.FromHandle(list).FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
        foreach (AutomationElement c in children)
        {
            try
            {
                var label = c.Current.Name;
                var rect = c.Current.BoundingRectangle;
                if (rect.IsEmpty || rect.Width < 1 || rect.Height < 1) continue;
                var matches = paths.Where(p => string.Equals(Path.GetFileName(p), label, StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetFileNameWithoutExtension(p), label, StringComparison.OrdinalIgnoreCase)).ToArray();
                var path = matches.Length == 1 ? matches[0] : null;
                var size = Math.Min(rect.Width * .62, rect.Height * .68);
                var origin = new Rect(rect.X + (rect.Width - size) / 2, rect.Y + 2, size, size);
                foreach (AutomationElement child in c.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Image)))
                {
                    var b = child.Current.BoundingRectangle; if (!b.IsEmpty && b.Width > 0 && b.Height > 0) { origin = b; break; }
                }
                result.Add(new Item(label, origin, path, path == null ? null : Icon(path)));
            }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }
        }
        return result;
    }
    public static List<Item> Windows()
    {
        var result = new List<Item>();
        EnumWindows((h, p) =>
        {
            GetWindowThreadProcessId(h, out var pid);
            if (pid == Environment.ProcessId || !IsWindowVisible(h) || IsIconic(h) || h == GetShellWindow() || GetWindow(h, 4) != 0) return true;
            if (DwmGetWindowAttribute(h, 14, out var cloak, 4) == 0 && cloak.left != 0) return true;
            if (DwmGetWindowAttribute(h, 9, out var b, 16) != 0 || b.right - b.left < 100 || b.bottom - b.top < 60) return true;
            var title = new StringBuilder(512);
            if (GetWindowText(h, title, 512) > 0 && title.ToString() != "Program Manager")
                result.Add(new Item(title.ToString(), new Rect(b.left, b.top, b.right - b.left, b.bottom - b.top), null, null, h));
            return true;
        }, 0); return result;
    }
}
