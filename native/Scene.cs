using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace HoloDesk;
sealed partial class Scene : Window
{
    record Tile(Item File, Rect Origin, FrameworkElement Icon, TextBlock Caption, LiveWindow? Live)
    {
        public Rect Box; public double Depth; public Vector Offset;
        public string Kind { get; } = File.Handle == 0 ? Category(File.Path) : "";
        public int Rank;
    }
    static string Category(string? path)
    {
        if (path == null) return "其他";
        if (Directory.Exists(path)) return "文件夹";
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".lnk" or ".url" or ".exe" or ".appref-ms" => "应用与快捷方式",
            ".jpg" or ".jpeg" or ".png" or ".bmp" or ".gif" or ".webp" or ".heic" or ".svg" or ".tif" or ".tiff" => "图片",
            ".mp4" or ".wmv" or ".avi" or ".mkv" or ".mov" or ".webm" or ".mp3" or ".wav" or ".flac" or ".m4a" => "影音",
            ".pdf" or ".doc" or ".docx" or ".ppt" or ".pptx" or ".xls" or ".xlsx" or ".txt" or ".csv" or ".md" or ".rtf" or ".wps" or ".odt" => "文档",
            ".zip" or ".rar" or ".7z" or ".tar" or ".gz" => "压缩包",
            _ => "其他"
        };
    }
    const string All = "全部";
    string category = All;
    int matches;
    readonly StackPanel filters = new() { Orientation = Orientation.Horizontal };
    readonly Viewbox filterRow = new() { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(14,18,14,0) };
    static readonly Brush accent = new SolidColorBrush(Color.FromRgb(117,236,217));
    static readonly Brush surface = new SolidColorBrush(Color.FromArgb(220,12,25,45));
    public event Action? PauseRequested;
    bool canPause;
    public void UpdatePauseButton(bool enabled)
    {
        if (canPause == enabled) return;
        canPause = enabled;
        if (IsVisible && focus == null && preview == null) Tools();
    }
    readonly Canvas world = new() { Background = Brushes.Transparent };
    readonly List<Tile> tiles = new();
    readonly Border veil = new() { Background = new RadialGradientBrush(Color.FromRgb(38, 62, 94), Color.FromRgb(8, 14, 30)) };
    readonly TextBlock info = Label("", 15);
    readonly Border cursor = new() { Width = 22, Height = 22, CornerRadius = new(11), BorderBrush = Brushes.Aquamarine, BorderThickness = new(3), IsHitTestVisible = false, Visibility = Visibility.Hidden };
    readonly StackPanel bar = new() { Orientation = Orientation.Horizontal };
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Grid root = new();
    readonly TextBox search = new() { Width = 320, Padding = new Thickness(15, 8, 15, 8), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 20, 0, 0), FontSize = 18, Foreground = Brushes.White, CaretBrush = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(190, 15, 24, 39)), BorderThickness = new Thickness(0), Visibility = Visibility.Collapsed };
    readonly double dpi;
    readonly nint hwnd;
    readonly DispatcherTimer refresh = new() { Interval = TimeSpan.FromSeconds(18) };
    List<Item> cached = new();
    bool scanning, inWindows, returning, dragged, closing;
    double progress, last, zoom = 1;
    public bool FilePanel => IsVisible && !inWindows && !returning && preview == null && focus == null;
    public bool CanScale => IsVisible && preview != null && !returning;
    Point? held;
    Tile? focus;
    Tile? lifted;
    double lift;
    Action? pending;
    FrameworkElement? preview;
    MediaElement? movie;
    public Action<string>? Notice;
    public bool Hotkeys { get; }
    public Preferences Options { get; set; } = new();
    internal void VerifyGallery(string folder)
    {
        Opacity = 0;
        cached = new[] { "guide-0.png", "guide-1.png", "practice-0.png" }
            .Select((name,i) => new Item(name,new Rect(Left*dpi+12,Top*dpi+12+60*i,40,40),Path.Combine(folder,name),null)).ToList();
        Launch(false); progress=1; Draw(); UpdateLayout();
        Filter("图片"); ApplyQuery(Query("guide png。"));
        if (matches != 2) throw new Exception("Combined filter failed");
        Select(tiles[0],false);
        if (preview == null || album.Count != 2) throw new Exception("Preview missing");
        Browse(-1);
        if (mediaIndex != 1 || preview == null) throw new Exception("Previous photo failed");
        Browse(1);
        if (mediaIndex != 0 || preview == null) throw new Exception("Next photo failed");
        ClearPreview();
        if (matches != 2 || !search.IsVisible || category != "图片") throw new Exception("Previous filter lost");
        EndSearch(); Finish();
    }
    public async Task Smoke(Sensor sensor)
    {
        Opacity = 0;
        cached = await Task.Run(Shell.Icons);
        if (cached.Count == 0) throw new Exception("No Explorer geometry");
        await sensor.Smoke();
        Launch(false);
        for (int i = 0; i < 100 && !IsVisible; i++) await Task.Delay(20);
        if (tiles.Count == 0) throw new Exception("Missing tiles");
        progress = 1; Draw(); UpdateLayout();
        if (Category("NOTE.PDF")!="文档" || Category("holiday.jpg")!="图片" ||
            Category("app.lnk")!="应用与快捷方式" || Category("data.zip")!="压缩包") throw new Exception("File categories");
        var kindButton = (Button)filters.Children[1];
        var location = kindButton.TranslatePoint(new Point(kindButton.ActualWidth/2,kindButton.ActualHeight/2),root);
        var snap = Assist(location+new Vector(Left+5,Top+5),out var caption);
        if (caption == null || (snap-new Point(Left+location.X,Top+location.Y)).Length>1) throw new Exception("Control snap failed");
        HandTap(location,Environment.TickCount64);
        if (category != (string)kindButton.Tag || matches != tiles.Count(t=>t.Kind == category) ||
            tiles.Any(t=> (t.Kind == category) != (t.Rank >= 0))) throw new Exception("Category selection");
        search.Text = Guid.NewGuid().ToString();
        if (matches != 0 || At(location) != null || tiles.Any(t=>t.Icon.IsVisible)) throw new Exception("Empty search");
        search.Clear(); Back();
        if (matches != tiles.Count || category != All) throw new Exception("Category reset");
        UpdateLayout();
        var origin = tiles[0].Box;
        var point = new Point(origin.X + origin.Width / 2, origin.Y + origin.Height / 2);
        HandStart(point);
        HandMove(point + new Vector(48, 38));
        if (grabbed == null || grabbed.Offset.Length < 50) throw new Exception("Panel drag failed");
        HandEnd(true);
        if (tiles.Any(t => t.Offset.Length > 0)) throw new Exception("Lost tracking did not cancel");
        var grip = new Pinch();
        grip.Update(point, 1, 0); grip.Update(point, .1, 20);
        if (grip.Update(point + new Vector(60, 0), .1, 300) != Pinch.Transition.BeginDrag ||
           grip.Reset() != Pinch.Transition.Cancel || grip.Update(point, .1, 350) != Pinch.Transition.None || grip.Held)
            throw new Exception("Lost tracking latch");
        var src = new Window { Width = 480, Height = 270, ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        var id = new WindowInteropHelper(src).EnsureHandle();
        var live = new LiveWindow(this, new Item("Test", new Rect(0, 0, 480, 270), null, null, id), () => { }, () => { });
        if (!live.Ready) throw new Exception("DWM thumbnail registration failed");
        live.Close(); src.Close();
        Signal("back", 0, 0);
        for (int i = 0; i < 120 && IsVisible; i++) await Task.Delay(20);
        if (IsVisible || tiles.Count != 0) throw new Exception("Failed to return");
    }
    static TextBlock Label(string text, double size) => new() { Text = text, FontSize = size, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Effect = new DropShadowEffect { BlurRadius = 7, ShadowDepth = 1, Opacity = .9 }, IsHitTestVisible = false };
    public Scene(bool test = false)
    {
        var bounds = SystemParameters.WorkArea;
        Left = bounds.Left; Top = bounds.Top; Width = bounds.Width; Height = bounds.Height;
        AllowsTransparency = true; Background = Brushes.Transparent; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.Manual;
        Title = "HoloDesk · 快速访问"; Topmost = !test; ShowInTaskbar = false; ShowActivated = !test; Content = root;
        Deactivated += (_,_) => StopVoice();
        root.Children.Add(veil); root.Children.Add(world); root.Children.Add(search);
        filterRow.Child = new Border { Background = surface, CornerRadius = new CornerRadius(24), Padding = new Thickness(6), Child = filters };
        root.Children.Add(filterRow);
        search.Margin = new Thickness(0,79,0,0);
        search.TextChanged += (_, _) => { if (!inWindows && IsVisible) Filter(category); };
        var tools = new Border { Background = new SolidColorBrush(Color.FromArgb(183, 14, 24, 40)), CornerRadius = new CornerRadius(27), Padding = new Thickness(8, 5, 8, 5), Child = bar, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 24) };
        root.Children.Add(tools); info.VerticalAlignment = VerticalAlignment.Bottom; info.Margin = new Thickness(0, 0, 0, 89); root.Children.Add(info);
        cursor.HorizontalAlignment = HorizontalAlignment.Left; cursor.VerticalAlignment = VerticalAlignment.Top;
        root.Children.Add(cursor);
        hwnd = new WindowInteropHelper(this).EnsureHandle();
        dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        HwndSource.FromHwnd(hwnd).AddHook(Messages);
        if (!test)
        {
            bool a = Shell.RegisterHotKey(hwnd, 1, 0x4003, 0x20), b = Shell.RegisterHotKey(hwnd, 2, 0x4003, 0x57);
            bool pauseKey = Shell.RegisterHotKey(hwnd, 4, 0x4003, 0x50);
            Hotkeys = Shell.RegisterHotKey(hwnd, 3, 0x4003, 0x47) && a && b && pauseKey;
            refresh.Tick += (_, _) => { if (!IsVisible && Options.Snap) Refresh(); }; refresh.Start();
            Dispatcher.InvokeAsync(() => { if (Options.Snap) Refresh(); });
        }
        MouseMove += (_, e) =>
        {
            var pt = e.GetPosition(root);
            if (held is Point prior && e.LeftButton == MouseButtonState.Pressed && (dragged || Math.Abs(pt.X - prior.X) > 5))
            {
                dragged = true;
            }
            Hover(pt);
        };
        world.MouseLeftButtonDown += (_, e) => { held = e.GetPosition(root); dragged = false; };
        world.MouseLeftButtonUp += (_, e) => { held = null; if (!dragged) Pick(e.GetPosition(root), false); };
        MouseRightButtonUp += (_, _) => Back();
        MouseWheel += (_, e) => { if (preview != null) Scale(e.Delta > 0 ? 1.12 : .89); };
        KeyDown += (_, e) =>
        {
            if (preview != null && e.Key is Key.Left or Key.Right)
            {
                Browse(e.Key == Key.Left ? -1 : 1); e.Handled = true; return;
            }
            if (search.IsKeyboardFocused && e.Key == Key.Enter && matches == 1)
            {
                Select(tiles.First(t => t.Rank >= 0), false); e.Handled = true; return;
            }
            if (e.Key == Key.Escape) Back(); if (e.Key == Key.Tab) Switch(!inWindows);
            if (!inWindows && preview == null && e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { Search(); e.Handled = true; }
        };
    }
    void Search() { search.Visibility = Visibility.Visible; search.Focus(); search.SelectAll(); Tools(); info.Text = Summary(); }
    string Summary() => matches == 0 ? "没有匹配项，换个关键词或选择全部" :
        search.IsVisible && matches == 1 ? "1 个结果  ·  按 Enter 打开" :
        category != All || search.IsVisible ? $"{category}  ·  {matches} 项" : "";
    void BuildFilters()
    {
        filters.Children.Clear();
        if (inWindows) return;
        foreach (var kind in new[] { All, "文件夹", "文档", "图片", "影音", "应用与快捷方式", "压缩包", "其他" })
        {
            int count = tiles.Count(t => kind == All || t.Kind == kind);
            if (count == 0) continue;
            var button = new Button { Content = $"{kind}   {count}", Tag = kind, BorderThickness = new Thickness(0), Padding = new Thickness(14,10,14,10), Cursor = Cursors.Hand, Focusable = false, FontSize=15 };
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(19));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Button.PaddingProperty));
            border.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            button.Template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            button.Click += (_,_) => Filter(kind);
            filters.Children.Add(button);
        }
    }
    void Filter(string kind)
    {
        StopVoice();
        category = kind; firstTap = null; matches = 0;
        var words = search.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        foreach (var tile in tiles)
        {
            var name = tile.File.Name + " " + Path.GetFileName(tile.File.Path);
            bool include = (kind == All || tile.Kind == kind) && words.All(w => name.Contains(w,StringComparison.OrdinalIgnoreCase));
            tile.Rank = include ? matches++ : -1;
            tile.Icon.Visibility = tile.Caption.Visibility = include ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (Button b in filters.Children)
        {
            bool selected = (string)b.Tag == kind;
            b.Background = selected ? accent : Brushes.Transparent;
            b.Foreground = selected ? surface : Brushes.White;
        }
        info.Text = Summary(); Draw();
    }
    void EndSearch() { search.Visibility = Visibility.Collapsed; search.Clear(); Keyboard.ClearFocus(); Tools(); info.Text = Summary(); }
    async void Refresh()
    {
        if (scanning || closing) return; scanning = true;
        try { cached = await Task.Run(Shell.Icons); }
        catch (Exception) { cached.Clear(); }
        finally { scanning = false; }
    }
    nint Messages(nint h, int msg, nint wp, nint lp, ref bool handled)
    {
        if (msg == 0x0312) { if (wp == 3) StopHands?.Invoke(); else if (wp == 4) PauseRequested?.Invoke(); else Toggle(wp == 2); handled = true; }
        return 0;
    }
    void Control(string name, Action act, bool local = false)
    {
        var b = new Button { Content = name, Tag = local, Margin = new Thickness(3, 0, 3, 0), Padding = new Thickness(14, 8, 14, 8), FontSize = 14, Foreground = Brushes.White, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Cursor = Cursors.Hand, Focusable = false };
        b.Click += (_, _) => act(); bar.Children.Add(b);
    }
    void Tools()
    {
        filterRow.Visibility = inWindows || preview != null ? Visibility.Collapsed : Visibility.Visible;
        bar.Children.Clear();
        if (preview != null)
        {
            if (album.Count > 1)
            {
                Control("上一个", () => Browse(-1)); Control("下一个", () => Browse(1));
            }
            Control("缩小", () => Scale(.8)); Control("放大", () => Scale(1.25));
            if (movie != null) { Control("播放", movie.Play); Control("暂停", movie.Pause); }
            Control("返回", ClearPreview); return;
        }
        if (focus != null && inWindows)
        {
            var item = focus.File;
            Control("切换", () => Return(() => Shell.SetForegroundWindow(item.Handle)));
            Control("最小化", () => Return(() => Shell.ShowWindowAsync(item.Handle, 6)));
            Control("关闭…", () =>
            {
                bar.Children.Clear(); Control("取消", Tools); Control("确认关闭", () => Return(() => Shell.PostMessage(item.Handle, 0x10, 0, 0)), true);
                info.Text = "请在主机确认关闭 · " + item.Name;
            });
            Control("取消", () => { focus = null; info.Text = ""; Tools(); });
            return;
        }
        Control(inWindows ? "文件搜索" : "当前窗口", () => Switch(!inWindows));
        if (!inWindows)
        {
            Control(search.Visibility == Visibility.Visible ? "清除搜索" : "搜索", () => { StopVoice(); if (search.IsVisible) EndSearch(); else Search(); }, true);
            Control(speech == null ? "语音搜索" : "停止聆听", VoiceSearch, true);
        }
        if (canPause) Control("暂停手势", () => PauseRequested?.Invoke());
        Control("关闭面板", () => Return());
    }
    Tile? grabbed, firstTap;
    long tapped;
    Point firstDrag;
    Vector original;
    public event Action? StopHands;
    public void HandTap(Point p, long now)
    {
        if (returning || progress < .96) return;
        if (ButtonAt(p) != null) { firstTap = null; Pick(p,false); return; }
        if (search.IsVisible && new Rect(search.RenderSize).Contains(root.TranslatePoint(p,search))) { firstTap = null; search.Focus(); return; }
        if (!inWindows && preview == null && At(p) is Tile tile)
        {
            if (firstTap == tile && now - tapped <= 750) { firstTap = null; Select(tile, false); }
            else { firstTap = tile; tapped = now; info.Text = tile.File.Name + " · 再捏一次打开"; }
        }
        else { firstTap = null; Pick(p, false); }
    }
    public void HandStart(Point p)
    {
        if (returning || progress < .96 || preview != null) return;
        firstTap = null; firstDrag = p; grabbed = ButtonAt(p) == null ? At(p) : null; original = grabbed?.Offset ?? default;
    }
    public void HandMove(Point p)
    {
        if (returning || progress < .96 || preview != null) return;
        if (grabbed == null) return;
        grabbed.Offset = original + (p - firstDrag); Draw();
    }
    public void HandEnd(bool cancel)
    {
        if (cancel && grabbed != null) { grabbed.Offset = original; Draw(); }
        grabbed = null;
        if (cancel) firstTap = null;
    }
    public void Toggle(bool windows)
    {
        if (IsVisible) { if (windows != inWindows) Switch(windows); else Return(); return; }
        Launch(windows);
    }
    public void Signal(string kind, double x, double y)
    {
        var p = new Point(x * Width, y * Height);
        switch (kind)
        {
            case "files": if (!IsVisible) Launch(false); break;
            case "windows": if (!IsVisible || !inWindows) Switch(true); break;
            case "back": if (IsVisible) Back(); break;
            case "tap": Pick(p, true); break;
            case "point": Pointer(p); break;
            case "lost": Pointer(null); break;
            case "scale": Scale(x); break;
        }
    }
    public void Switch(bool windows) { if (IsVisible) Return(() => Launch(windows)); else Launch(windows); }
    bool loadingFiles;
    async void Launch(bool windows)
    {
        if (closing) return;
        if (!windows && !ShowActivated && cached.Count == 0) return;
        if (!windows && ShowActivated)
        {
            if (loadingFiles) return;
            loadingFiles=true;
            try { cached=await Task.Run(Shell.Icons); }
            catch (Exception) { Notice?.Invoke("无法读取桌面文件，请稍后重试"); return; }
            finally { loadingFiles=false; }
            if (IsVisible || closing) return;
        }
        var data = windows ? Shell.Windows() : cached;
        var area = new Rect(Left * dpi, Top * dpi, Width * dpi, Height * dpi);
        var list = data.Where(f => area.IntersectsWith(f.Bounds)).Take(windows ? 24 : 144).ToArray();
        if (!windows) list = list.OrderBy(f => Path.GetExtension(f.Path), StringComparer.OrdinalIgnoreCase).ToArray();
        if (list.Length == 0) { Notice?.Invoke(windows ? "主屏没有可用窗口" : "正在读取桌面，或桌面图标被隐藏。请稍后重试。"); return; }
        inWindows = windows; focus = lifted = null; info.Text = ""; returning = false; progress = lift = 0; held = null;
        Tools(); Show(); if (ShowActivated) Activate();
        foreach (var file in list)
        {
            var b = file.Bounds; var origin = new Rect(b.Left / dpi - Left, b.Top / dpi - Top, b.Width / dpi, b.Height / dpi);
            FrameworkElement icon = file.Icon != null ? new Image { Source = file.Icon, Stretch = Stretch.Uniform } : new Border { Background = new SolidColorBrush(Color.FromRgb(65, 111, 161)), CornerRadius = new CornerRadius(10), Child = Label(file.Name[..Math.Min(1, file.Name.Length)], 18) };
            var caption = Label(file.Name, 13);
            Tile? tile = null;
            var live = windows ? new LiveWindow(this, file, () => Select(tile!, false), Back) : null;
            if (live?.Ready == true) icon.Visibility = Visibility.Hidden;
            world.Children.Add(icon); world.Children.Add(caption);
            tile = new Tile(file, origin, icon, caption, live); tiles.Add(tile);
        }
        BuildFilters();
        if (!windows) Filter(All);
        last = clock.Elapsed.TotalSeconds; Draw(); CompositionTarget.Rendering += Frame;
    }
    void Frame(object? o, EventArgs e)
    {
        var now = clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - last, 0, .06); last = now;
        double target = focus == null || returning ? 0 : 1;
        if (progress >= 1 && !returning && lift == target) return;
        if (!inWindows) dt *= 5;
        lift = Math.Clamp(lift + (target == 0 ? -1 : 1) * dt * 3.7, 0, 1);
        if (lift == 0) lifted = null;
        progress = Math.Clamp(progress + dt * (returning ? -2.35 : 1.52), 0, 1);
        Draw(); if (returning && progress <= 0) Finish();
    }
    void Draw()
    {
        veil.Opacity = (inWindows ? .79 : .96) * Math.Min(1, progress * 2.7);
        bar.Parent.SetValue(OpacityProperty, Math.Clamp((progress - .68) * 3.125, 0, 1));
        filterRow.Opacity = Math.Clamp((progress - .68)*3.125,0,1);
        for (int i = 0; i < tiles.Count; i++)
        {
            var tile = tiles[i];
            if (!inWindows && tile.Rank < 0) continue;
            tile.Box = PanelLayout.Cell(new Size(Width, Height), inWindows ? i : tile.Rank, inWindows ? tiles.Count : matches, inWindows, tile.Origin.Size); tile.Depth=0;
            tile.Box.Offset(tile.Offset * progress);
            var r = tile.Box;
            if (lifted == tile && lift > 0)
            {
                var ease = lift * lift * (3 - 2 * lift);
                var scale = Math.Min(Width * .76 / r.Width, Height * .65 / r.Height);
                var w = r.Width * (1 + (scale - 1) * ease); var h = r.Height * (1 + (scale - 1) * ease);
                r = tile.Box = new Rect(r.X * (1 - ease) + (Width * .5 - w * .5) * ease, r.Y * (1 - ease) + (Height * .44 - h * .5) * ease, w, h);
                tile.Depth = .45;
            }
            var z = (int)(tile.Depth * 100 + 50); Panel.SetZIndex(tile.Icon, z); Panel.SetZIndex(tile.Caption, z + 1);
            tile.Icon.Width = r.Width; tile.Icon.Height = r.Height; Canvas.SetLeft(tile.Icon, r.X); Canvas.SetTop(tile.Icon, r.Y);
            tile.Icon.Opacity = progress;
            var cap = tile.Caption; cap.Width = inWindows ? Math.Min(260, r.Width) : Math.Clamp(r.Width * 1.75, 72, 144);
            Canvas.SetLeft(cap, r.Left + (r.Width - cap.Width) / 2); Canvas.SetTop(cap, r.Bottom + 5);
            cap.Opacity = Math.Clamp((progress - .65) * 3, 0, 1);
            tile.Live?.Place(r, new Point(Left, Top), dpi);
        }
    }
    Tile? At(Point p) => tiles.Where(t => t.Rank >= 0 && t.Box.Contains(p)).MaxBy(t => t.Depth);
    Button? ButtonAt(Point p)
    {
        foreach (var group in new[] { bar,filters })
        {
            if (!group.IsVisible) continue;
            foreach (Button b in group.Children)
                if (new Rect(b.RenderSize).Contains(root.TranslatePoint(p,b))) return b;
        }
        return null;
    }
    void Hover(Point p)
    {
        if (preview != null || focus != null || progress < .96 || speech != null || Environment.TickCount64 < noticeUntil) return;
        var button = ButtonAt(p);
        var tile = button == null ? At(p) : null;
        info.Text = button?.Content.ToString() ?? tile?.File.Name ?? (inWindows ? "" : Summary());
        if (tile != null && tile == firstTap && Environment.TickCount64-tapped <= 750) info.Text += " · 再捏一次打开";
        foreach (var entry in tiles)
        {
            entry.Caption.Foreground = tile == entry ? Brushes.Aquamarine : Brushes.White;
            if (inWindows && entry.Live?.Ready == true)
            {
                entry.Icon.Visibility = tile == entry ? Visibility.Visible : Visibility.Hidden;
                entry.Icon.RenderTransformOrigin = new Point(.5, .5);
                entry.Icon.RenderTransform = new ScaleTransform(1.025, 1.04);
                ((Border)entry.Icon).Background = Brushes.Aquamarine;
            }
        }
    }
    Tile? magnet;
    public void Hint(Point p, bool snapped = false)
    {
        Hover(p);
        var tile = snapped && FilePanel && ButtonAt(p)==null ? At(p) : null;
        if (magnet==tile) return;
        ClearMagnet();
        if (tile == null) return;
        magnet=tile;
        tile.Icon.RenderTransformOrigin=new Point(.5,.5);
        tile.Icon.RenderTransform=new ScaleTransform(1.12,1.12);
        tile.Icon.Effect=new DropShadowEffect { Color=Colors.Aquamarine, BlurRadius=18, ShadowDepth=0, Opacity=.85 };
    }
    public void ClearMagnet()
    {
        if (magnet==null) return;
        magnet.Icon.RenderTransform=Transform.Identity; magnet.Icon.Effect=null; magnet=null;
    }
    public void Pointer(Point? p)
    {
        cursor.Visibility = p.HasValue && IsVisible ? Visibility.Visible : Visibility.Hidden;
        if (p is Point pt) { cursor.Margin = new Thickness(pt.X - 11, pt.Y - 11, 0, 0); Hover(pt); }
    }
    public void Pick(Point pt, bool remote)
    {
        if (!IsVisible || progress < .96 || returning) return;
        if (ButtonAt(pt) is Button b)
        {
            if (remote && b.Tag is true) return;
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); return;
        }
        if (preview == null && At(pt) is Tile t) Select(t, remote);
    }
    readonly List<Tile> album = new();
    int mediaIndex;
    static bool Picture(string? extension) => extension is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".gif";
    static bool Media(string? extension) => extension is ".mp4" or ".wmv" or ".mp3" or ".wav";
    void Browse(int direction)
    {
        if (preview == null || album.Count < 2) return;
        var next = album[(mediaIndex + direction + album.Count) % album.Count];
        ClearPreview(); Select(next,false);
    }
    void Select(Tile t, bool remote)
    {
        if (progress < .96 || returning) return;
        StopVoice();
        if (inWindows)
        {
            if (focus != t) lift = 0;
            focus = lifted = t; t.Live?.BringForward(); info.Text = t.File.Name; Tools(); Activate(); return;
        }
        var path = t.File.Path;
        if (path == null) { info.Text = t.File.Name + " · 系统项目"; return; }
        try
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (Picture(ext))
            {
                var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.DecodePixelWidth = 2048; bitmap.UriSource = new Uri(path); bitmap.EndInit(); bitmap.Freeze();
                preview = new Image { Source = bitmap, Stretch = Stretch.Uniform };
            }
            else if (Media(ext))
            {
                movie = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Close, Source = new Uri(path), Stretch = Stretch.Uniform };
                movie.MediaFailed += (sender, _) => { if (sender == movie) info.Text = "系统解码器不支持此媒体"; };
                preview = movie; movie.Play();
            }
            else
            {
                if (remote) { info.Text = t.File.Name + " · 请在主机打开"; return; }
                Return(() => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })); return;
            }
            preview.Margin = new Thickness(60, 44, 60, 118); preview.RenderTransformOrigin = new Point(.5, .5);
            album.Clear();
            album.AddRange(tiles.Where(entry => entry.Rank >= 0 && entry.Kind == t.Kind &&
                (Picture(ext) ? Picture(Path.GetExtension(entry.File.Path)?.ToLowerInvariant()) : Media(Path.GetExtension(entry.File.Path)?.ToLowerInvariant())))
                .OrderBy(entry => entry.File.Name,StringComparer.CurrentCultureIgnoreCase));
            mediaIndex = album.IndexOf(t);
            root.Children.Insert(2, preview); world.Visibility = Visibility.Hidden;
            info.Text = album.Count > 1 ? $"{mediaIndex+1} / {album.Count}    {t.File.Name}" : t.File.Name;
            search.Visibility = Visibility.Collapsed;
            var transform = new ScaleTransform(); var slide = new TranslateTransform();
            var group = new TransformGroup(); group.Children.Add(transform); group.Children.Add(slide); preview.RenderTransform = group;
            var a = new System.Windows.Media.Animation.DoubleAnimation(.14, 1, TimeSpan.FromMilliseconds(320)) { FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop, DecelerationRatio = .75 };
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, a); transform.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            var move = a.Clone(); move.From = t.Box.X + t.Box.Width / 2 - Width / 2; move.To = 0; slide.BeginAnimation(TranslateTransform.XProperty, move);
            var rise = move.Clone(); rise.From = t.Box.Y + t.Box.Height / 2 - (Height - 74) / 2; slide.BeginAnimation(TranslateTransform.YProperty, rise);
            Tools();
        }
        catch (Exception) { info.Text = "无法打开此项目"; }
    }
    public void Scale(double factor)
    {
        if (!CanScale || !double.IsFinite(factor) || factor <= 0) return;
        if (preview == null) return;
        zoom = Math.Clamp(zoom * factor, .4, 5);
        preview.RenderTransform = new ScaleTransform(zoom, zoom);
    }
    void ClearPreview()
    {
        album.Clear();
        movie?.Close(); movie = null; if (preview != null) root.Children.Remove(preview);
        preview = null; zoom = 1; world.Visibility = Visibility.Visible; info.Text = ""; Tools(); if (search.Text.Length > 0) Search();
    }
    public void Back() { if (speech != null) StopVoice(); else if (preview != null) ClearPreview(); else if (search.IsVisible) EndSearch(); else if (focus != null) { focus = null; info.Text = ""; Tools(); } else if (!inWindows && category != All) Filter(All); else Return(); }
    void Return(Action? after = null)
    {
        StopVoice();
        if (returning || !IsVisible) return;
        if (preview != null) ClearPreview();
        if (search.IsVisible) EndSearch();
        pending = after; returning = true; info.Text = ""; Pointer(null);
    }
    void Finish()
    {
        ClearMagnet();
        CompositionTarget.Rendering -= Frame;
        foreach (var tile in tiles) tile.Live?.Close();
        grabbed = firstTap = null; tiles.Clear(); world.Children.Clear(); Hide(); returning = false;
        var next = pending; pending = null; try { next?.Invoke(); } catch (Exception) { Notice?.Invoke("Windows 未能执行此操作"); }
    }
    protected override void OnClosed(EventArgs e)
    {
        closing = true; StopVoice(); refresh.Stop(); CompositionTarget.Rendering -= Frame;
        Shell.UnregisterHotKey(hwnd, 4); Shell.UnregisterHotKey(hwnd, 3); Shell.UnregisterHotKey(hwnd, 1); Shell.UnregisterHotKey(hwnd, 2); movie?.Close(); base.OnClosed(e);
    }
}
