using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
namespace HoloLayer;

public partial class MainWindow : Window
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    private Process? service;
    private IntPtr handle;
    private bool registered;
    private bool closed;
    private readonly bool test = Environment.GetCommandLineArgs().Contains("--smoke");
    public MainWindow()
    {
        InitializeComponent();
        var bounds = SystemParameters.WorkArea;
        Left = bounds.Left; Top = bounds.Top; Width = bounds.Width; Height = bounds.Height;
        if (test) { Opacity = 0; ShowActivated = false; Topmost = false; Width = 800; Height = 600; }
        Loaded += Start;
    }
    private async void Start(object sender, RoutedEventArgs args)
    {
        try
        {
            handle = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(handle).AddHook(HandleMessage);
            registered = !test && RegisterHotKey(handle, 1, 0x4003, 0x20);
            var remote = Environment.GetCommandLineArgs().Contains("--remote");
            var origin = "http://127.0.0.1:8787";
            var token = "";
            if (!remote)
            {
                var path = Path.Combine(AppContext.BaseDirectory, "HoloDesk.exe");
                var info = new ProcessStartInfo(path, "-listen 127.0.0.1:0")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true
                };
                info.Environment.Remove("HOLODESK_KEY_FILE");
                service = Process.Start(info) ?? throw new IOException("启动失败");
                var line = await service.StandardOutput.ReadLineAsync();
                var pair = await service.StandardOutput.ReadLineAsync();
                if (line == null || pair == null) throw new IOException("无法读取桌面服务地址");
                origin = "http://" + line.Split(' ')[1];
                token = pair.Split(' ')[^1];
            }
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoloDesk", "View");
            var environment = await CoreWebView2Environment.CreateAsync(null, dir);
            if (closed) return;
            await View.EnsureCoreWebView2Async(environment);
            if (closed) return;
            var web = View.CoreWebView2;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.IsStatusBarEnabled = false;
            web.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith(origin + "/", StringComparison.Ordinal);
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.WebMessageReceived += (_, e) =>
            {
                if (!e.Source.StartsWith(origin + "/", StringComparison.Ordinal)) return;
                switch (e.TryGetWebMessageAsString())
                {
                    case "dismiss": Dismiss(); break;
                    case "quit": Close(); break;
                    case "ready" when test: Application.Current.Shutdown(0); break;
                }
            };
            web.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess && !closed)
                {
                    if (!test) MessageBox.Show("无法连接 HoloDesk，请检查本机端口映射。", "HoloDesk");
                    Application.Current.Shutdown(3);
                }
            };
            web.Navigate(origin + "/?layer=" + (registered ? "hotkey" : "single") + "#" + token);
            if (test) { await Task.Delay(15000); if (!closed) Application.Current.Shutdown(2); }
        }
        catch (Exception ex)
        {
            if (closed) return;
            if (!test) MessageBox.Show(ex.Message, "HoloDesk");
            Application.Current.Shutdown(1);
        }
    }
    private void Dismiss()
    {
        View.CoreWebView2?.PostWebMessageAsString("pause");
        if (registered) Hide(); else Close();
    }
    private IntPtr HandleMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        if (msg == 0x312 && wp.ToInt32() == 1)
        {
            if (IsVisible) Dismiss(); else { Show(); Activate(); }
            handled = true;
        }
        return IntPtr.Zero;
    }
    protected override void OnClosed(EventArgs args)
    {
        closed = true;
        if (registered) UnregisterHotKey(handle, 1);
        View.Dispose();
        if (service is { HasExited: false }) service.Kill();
        service?.Dispose();
        base.OnClosed(args);
    }
}
