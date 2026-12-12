using System;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;

namespace HoloDesk;
partial class Welcome : Window
{
    readonly Scene scene;
    readonly Sensor sensor;
    readonly string path;
    readonly Action<Preferences> apply;
    int index;
    int revision;
    internal Welcome(Scene desktop, Sensor bridge, string file, Action<Preferences> save)
    {
        scene = desktop; sensor = bridge; path = file; apply = save;
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height; MaxWidth = SystemParameters.WorkArea.Width;
        Populate(scene.Options);
        RelativeMode.Checked += (_,_) => UpdateMode();
        RelativeMode.Unchecked += (_,_) => UpdateMode();
        UpdateMode();
        MarginSlider.ValueChanged += (_,_) => sensor.PreviewArea((int)MarginSlider.Value);
        Closed += (_,_) => sensor.PreviewArea(scene.Options.EdgeMargin);
        ShowStep(0);
        _ = Inspect();
    }
    void Populate(Preferences options)
    {
        Speed.Value = options.MouseSpeed; RightDelay.Value=options.RightDelay; WindowsFirst.IsChecked = options.WindowsFirst;
        RelativeMode.IsChecked=options.RelativeMouse; MarginSlider.Value=options.EdgeMargin; PrecisionSlider.Value=options.SlowSpeed;
        Calibration.IsChecked = options.Calibrate; Snap.IsChecked = options.Snap; Steady.IsChecked = options.Stabilize;
        GrabHands.IsChecked = options.GrabScroll; ScrollHands.IsChecked = options.Scroll; Wave.IsChecked = options.Swipe; EscapeHands.IsChecked = options.WaveEscape; SleepMode.IsChecked = options.Idle;
        PinchLimit.Value = options.PinchDistance; ReleaseLimit.Value = options.ReleaseDistance;
        StartupMode.SelectedIndex = (int)options.Launch; DisplayMode.SelectedIndex = options.HandDisplay;
    }
    void UpdateMode()
    {
        bool absolute=RelativeMode.IsChecked!=true;
        MarginSlider.IsEnabled=Calibration.IsEnabled=Snap.IsEnabled=absolute;
        ModeHint.Text=absolute ? "绝对定位按指尖位置控制。慢移值越低越细，100% 关闭变速。" :
            "握拳回位，再伸食指继续。留白、吸附和校准仅用于绝对定位。";
    }
    void SpeedChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => Value.Text = $"{Speed.Value:0}%";
    void MoveWindow(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    void Dismiss(object sender, RoutedEventArgs e) => Close();
    void Keys(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); }
    void Step(object sender, RoutedEventArgs e) => ShowStep(int.Parse((string)((Button)sender).Tag));
    void GoBack(object sender, RoutedEventArgs e) => ShowStep(index - 1);
    void Reset(object sender, RoutedEventArgs e) => Populate(new Preferences());
    void Advance(object sender, RoutedEventArgs e)
    {
        if (index < 3) { ShowStep(index + 1); return; }
        var options = new Preferences(WindowsFirst.IsChecked == true, (int)Speed.Value, (int)RightDelay.Value, (LaunchMode)StartupMode.SelectedIndex, DisplayMode.SelectedIndex, (int)PinchLimit.Value, (int)ReleaseLimit.Value,
            Calibration.IsChecked == true, Snap.IsChecked == true, Steady.IsChecked == true, ScrollHands.IsChecked == true, Wave.IsChecked == true, SleepMode.IsChecked == true,(int)MarginSlider.Value, EscapeHands.IsChecked == true, GrabHands.IsChecked == true, (int)PrecisionSlider.Value, RelativeMode.IsChecked == true);
        try { options.Save(path); } catch (Exception ex) { MessageBox.Show(this, "设置保存失败，请检查本地应用数据目录是否可写。\n" + ex.Message, "HoloDesk"); return; }
        apply(options); sensor.ApplyDistances(); Close();
    }
    void ShowStep(int step)
    {
        index = step;
        Heading.Text = new[] { "HoloDesk 手势鼠标", "这台电脑准备好了吗？", "按你的习惯操作", "手势与语音" }[index];
        Next.Content = index == 3 ? (File.Exists(path) ? "保存设置" : "保存并开始跟练") : "下一步  →";
        if (step == 1) _ = Inspect();
        Previous.Visibility = index == 0 ? Visibility.Hidden : Visibility.Visible;
        var buttons = new[] { Guide, Check, Prefs, HandsTab };
        var pages = new[] { Intro, SystemPage, Options, HandsPage };
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
            buttons[i].Background = i == index ? new SolidColorBrush(Color.FromArgb(43, 148, 211, 255)) : Brushes.Transparent;
            buttons[i].Foreground = i == index ? Brushes.White : Brushes.LightSteelBlue;
        }
    }
    async void Refresh(object sender, RoutedEventArgs e) => await Inspect();
    void Privacy(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-webcam") { UseShellExecute = true }); }
        catch { MessageBox.Show(this, "请打开 Windows 设置中的「隐私和安全性 → 摄像头」。"); }
    }
    static void Status(TextBlock line, string msg, bool ok = true)
    {
        line.Text = (ok ? "✓   " : "!    ") + msg; line.Foreground = ok ? new SolidColorBrush(Color.FromRgb(191, 235, 240)) : new SolidColorBrush(Color.FromRgb(255, 211, 144));
    }
    async Task Inspect()
    {
        var current = ++revision;
        var build = Environment.OSVersion.Version.Build;
        var win = build >= 22000 ? "11" : "10";
        var dwm = Diagnostics.Compositing;
        Status(OS, $"Windows {win} x64 · {build}    /    " + (dwm ? "窗口合成可用" : "窗口合成不可用，请检查显卡驱动"), dwm);
        Status(Runtime, $".NET 桌面运行库 {Environment.Version} 已就绪 · 无需另装");
        Status(Shortcut, scene.Hotkeys ? "四组全局快捷键均可用" : "快捷键未全部注册，可使用托盘菜单", scene.Hotkeys);
        Camera.Text = "正在查找摄像头…";
        Advice.Text = "";
        Status(Service, Sensor.Available ? "本机手势组件已就绪" : "缺少 WebView2 Runtime，请从微软官网安装", Sensor.Available);
        var count = await Diagnostics.CameraCount();
        if (current != revision) return;
        Status(Camera, count switch { null => "无法读取摄像头列表，请检查设备或权限", 0 => "未检测到摄像头，可换到带摄像头的电脑", _ => $"检测到 {count} 个已启用的视频采集设备" }, count > 0);
        Advice.Text = count > 0 ? "默认在启动时开启手势鼠标。按 Ctrl + Alt + G 可停止采集。" : "可直接将 HoloDesk.exe 拷贝到带摄像头的笔记本。鼠标、快捷键和模拟手仍可使用。";
    }
    public async Task Verify(string folder)
    {
        await Inspect();
        for (int i = 0; i < 4; i++)
        {
            ShowStep(i); if (i == 1) await Inspect(); UpdateLayout();
            var picture = new RenderTargetBitmap(792, 554, 96, 96, PixelFormats.Pbgra32);
            picture.Render((Visual)Content);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(picture));
            using var output = File.Create(Path.Combine(folder, $"guide-{i}.png")); encoder.Save(output);
        }
        if (StartupMode.SelectedIndex!=(int)LaunchMode.Control) throw new Exception("Default camera setting");
        var legacy=Path.Combine(folder,"legacy-settings.json");
        File.WriteAllText(legacy,"{\"OpenLab\":false,\"MouseSpeed\":95}");
        if (Preferences.Load(legacy) is not { Launch:LaunchMode.Control,MouseSpeed:95 })
            throw new Exception("Existing installations should start control");
        File.WriteAllText(legacy,"{\"OpenLab\":true}");
        if (Preferences.Load(legacy)?.Launch!=LaunchMode.Lab) throw new Exception("Legacy lab preference");
        StartupMode.SelectedIndex=(int)LaunchMode.Tray;
        Speed.Value = 125; RightDelay.Value=800; PinchLimit.Value=24; ReleaseLimit.Value=61; MarginSlider.Value=26; PrecisionSlider.Value=35; EscapeHands.IsChecked=false; GrabHands.IsChecked=false; RelativeMode.IsChecked=false;
        Advance(this, new RoutedEventArgs());
        if (Preferences.Load(path) != new Preferences(Launch:LaunchMode.Tray,MouseSpeed:125,RightDelay:800,PinchDistance:24,ReleaseDistance:61,EdgeMargin:26,WaveEscape:false,GrabScroll:false,SlowSpeed:35,RelativeMouse:false)) throw new Exception("Settings round trip");
    }
}
