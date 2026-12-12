using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace HoloDesk;

// DWM composites the source directly to a regular HWND. No window pixels are read back.
sealed class LiveWindow : Window
{
    [StructLayout(LayoutKind.Sequential)]
    struct Props
    {
        public uint flags;
        public Shell.Box target, source;
        public byte opacity;
        public int visible, client;
    }
    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(nint dest, nint source, out nint thumbnail);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(nint thumbnail, ref Props props);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(nint thumb);
    [DllImport("user32")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
    readonly nint handle;
    nint thumb;
    public bool Ready => thumb != 0;
    public void BringForward() => SetWindowPos(handle, 0, 0, 0, 0, 0, 0x13);
    public LiveWindow(Window parent, Item item, Action select, Action exit)
    {
        Owner = parent; ShowActivated = false; ShowInTaskbar = false; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.Manual;
        Background = new SolidColorBrush(Color.FromRgb(25, 32, 48));
        Width = 1; Height = 1; Left = parent.Left; Top = parent.Top;
        MouseLeftButtonUp += (_, _) => select(); MouseRightButtonUp += (_, _) => exit();
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) exit(); };
        handle = new WindowInteropHelper(this).EnsureHandle();
        if (DwmRegisterThumbnail(handle, item.Handle, out thumb) != 0) thumb = 0;
    }
    public void Place(Rect bounds, Point offset, double dpi)
    {
        if (!Ready) return;
        if (!IsVisible) Show();
        int w = Math.Max(1, (int)Math.Round(bounds.Width * dpi)), h = Math.Max(1, (int)Math.Round(bounds.Height * dpi));
        SetWindowPos(handle, 0, (int)Math.Round((bounds.Left + offset.X) * dpi), (int)Math.Round((bounds.Top + offset.Y) * dpi), w, h, 0x14);
        var p = new Props { flags = 1 | 4 | 8, visible = 1, opacity = 255, target = new Shell.Box { right = w, bottom = h } };
        DwmUpdateThumbnailProperties(thumb, ref p);
    }
    protected override void OnClosed(EventArgs e) { if (thumb != 0) DwmUnregisterThumbnail(thumb); thumb = 0; base.OnClosed(e); }
}
