using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;

namespace HoloDesk;

// Only the completion button transfers an active camera session to the desktop.
sealed class Practice : Window
{
    readonly PracticeBoard board = new();
    readonly Sensor sensor;
    bool continueControl;
    readonly Button camera = new() { Content = "用摄像头跟练" };
    readonly Button previous = new() { Content = "上一步" };
    readonly Button finish = new() { Content = "跳过练习" };
    readonly TextBlock title = new() { Width = 1280, TextAlignment = TextAlignment.Center, FontSize = 42, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
    readonly TextBlock hint = new() { Width = 1280, TextAlignment = TextAlignment.Center, FontSize = 19, Foreground = Brushes.LightSteelBlue };
    readonly TextBlock progress = new() { FontSize = 15, Foreground = Brushes.Aquamarine };
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    static readonly string[] headings = ["让指针跟着食指走", "短捏一次，左键单击", "连续捏两次，打开文件", "捏住图标，移动后松开", "原地长捏，打开右键菜单", "练习完成"];
    static readonly string[] lessons = [
    "伸出食指，让指针在圆环内停留半秒。也可以把鼠标移到圆环内。",
 "用青点对准按钮，拇指靠近时会出现金点。捏到食指圆环变金后松开。",
 "对准示例文件，连续捏合、松开两次，间隔按 Windows 双击速度判定。也可以双击。",
 "在右侧练习区捏住文件，保持捏合，整只手向右平移。看到绿框后松开。",
 "对准文件，捏住不动，等金环填满再松开。也可以直接用鼠标右键点击。",
 "点击「完成跟练」退出，或先开启摄像头，再用手势操作。"];
    public Practice(Sensor input, bool test = false,bool autoCamera=false)
    {
        sensor = input;
        Title = "HoloDesk · 操作跟练"; WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize; Left = Top = 0;
        Width = test ? 1280 : SystemParameters.PrimaryScreenWidth;
        Height = test ? 800 : SystemParameters.PrimaryScreenHeight;
        if (test) { Opacity = 0; ShowActivated = false; ShowInTaskbar = false; }
        var panel = new Canvas { Width = 1280, Height = 800 };
        var sky = new Grid { Background = new LinearGradientBrush(Color.FromRgb(8, 13, 32), Color.FromRgb(4, 12, 24), 90) };
        Content = sky;
        void Light(double x, double y, Color c)
        {
            var glow = new RadialGradientBrush(c, Color.FromArgb(0,c.R,c.G,c.B)) { Center = new Point(x,y), GradientOrigin = new Point(x,y), RadiusX = .51, RadiusY = .68 };
            sky.Children.Add(new Border { Background = glow });
        }
        Light(.23,.55,Color.FromArgb(140,8,79,104));
        Light(.78,.48,Color.FromArgb(138,57,49,124));
        sky.Children.Add(new Viewbox { Child = panel });
        void Put(UIElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); panel.Children.Add(e); }
        var stars = new Random(42);
        for(int i=0;i<155;i++){
            double r = 1 + stars.NextDouble()*2;
            Put(new System.Windows.Shapes.Ellipse { Width=r, Height=r, Fill=Brushes.LightCyan, Opacity=.08+stars.NextDouble()*.27, IsHitTestVisible=false },stars.NextDouble()*1280,stars.NextDouble()*800);
        }
        Put(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/HoloDesk.png")), Width = 40, Height = 40 }, 56, 37);
        Put(new TextBlock { Text = "HoloDesk", FontSize = 22, FontWeight=FontWeights.SemiBold, Foreground = Brushes.White }, 106, 41);
        Put(progress, 1112, 47); Put(title, 0, 103); Put(hint, 0, 177);
        Put(board, 80, 230);
        foreach (var b in new[] { camera, previous, finish })
        {
            b.Width = b == camera ? 188 : 136; b.Height = 52; b.FontSize = 17; b.Cursor = Cursors.Hand;
            b.Background = b == camera ? PracticeBoard.Mint : new SolidColorBrush(Color.FromArgb(23,180,209,255));
            b.Foreground = b == camera ? PracticeBoard.Dark : Brushes.White;
            var frame = new FrameworkElementFactory(typeof(Border));
            frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(26));
            frame.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Button.BackgroundProperty));
            var label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);
            label.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);
            frame.AppendChild(label);
            b.Template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
            b.MouseEnter += (_,_) => b.Opacity=.78;
            b.MouseLeave += (_,_) => b.Opacity=b.IsEnabled ? 1 : .42;
        }
        Put(camera, 546, 685); Put(previous, 388, 685); Put(finish, 756, 685);
        Put(new TextBlock { Text="跟练不使用麦克风，不保存或上传画面     ·     摄像头跟练完成后继续控制桌面     ·     Esc 退出并停止", Width=1280, TextAlignment=TextAlignment.Center, FontSize=15, Foreground=Brushes.LightSteelBlue },0,758);
        previous.Click += (_, _) => Step(board.Stage - 1);
        finish.Click += (_, _) => { continueControl = board.Stage == 5 && sensor.Running; Close(); };
        board.CompletionTap = p =>
        {
            if ((!test && !IsActive) || !IsVisible || board.Stage != 5) return;
            foreach (var b in new[] { finish, previous, camera })
            {
                if (!b.IsEnabled || !b.IsVisible) continue;
                var local = TranslatePoint(p, b);
                if (!new Rect(b.RenderSize).Contains(local)) continue;
                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, b));
                return;
            }
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        async Task StartCamera(bool automatic)
        {
            if (sensor.Running) { sensor.Stop(); return; }
            camera.IsEnabled = false;
            if (board.Stage<5) hint.Text=lessons[board.Stage];
            try { await sensor.Start(true); }
            catch (Exception e)
            {
                if (!IsVisible) return;
                if (automatic) hint.Text="摄像头未启动，可用鼠标练习或点击「用摄像头跟练」重试。";
                else MessageBox.Show(this,e.Message);
            }
            finally { camera.IsEnabled = true; }
        }
        camera.Click += async (_, _) => await StartCamera(false);
        timer.Tick += (_, _) =>
        {
            camera.Content = sensor.Running ? "停止摄像头" : sensor.Starting ? "正在开启…" : board.Stage == 5 ? "开启摄像头" : "用摄像头跟练";
            if (board.Stage == 5 && board.CameraOn != sensor.Running) UpdateCompletion();
            board.CameraOn = sensor.Running;
            if (board.AdvanceReady) Step(board.Stage + 1);
            board.InvalidateVisual();
        };
        Loaded += async (_, _) =>
        {
            sensor.Stop(); sensor.Lesson = board; timer.Start();
            if (autoCamera) await StartCamera(true);
        };
        Closed += (_, _) => { timer.Stop(); sensor.EndLesson(continueControl); };
        Step(0);
    }
    void UpdateCompletion()
    {
        hint.Text = sensor.Running ? "手势已开启。对准「完成跟练」轻捏一次，关闭引导后即可控制桌面。" : lessons[5];
        camera.Content = sensor.Running ? "停止摄像头" : "开启摄像头";
        board.CameraOn = sensor.Running;
    }
    void Step(int n)
    {
        sensor.ResetTracking();
        board.Reset(n); title.Text = headings[n]; hint.Text = lessons[n];
        previous.IsEnabled = n > 0; previous.Opacity = n > 0 ? 1 : .42;
        finish.Content = n == 5 ? "完成跟练" : "跳过练习";
        progress.Text = n == 5 ? "完成  ✓" : $"操作跟练    0{n + 1} / 05";
        Canvas.SetLeft(camera,n==5 ? 312 : 546);
        Canvas.SetLeft(previous,n==5 ? 832 : 388);
        Canvas.SetLeft(finish,n==5 ? 522 : 756);
        finish.Width = n==5 ? 236 : 136;
        finish.Background = n==5 ? PracticeBoard.Mint : previous.Background;
        finish.Foreground = n==5 ? PracticeBoard.Dark : Brushes.White;
        camera.Background = n==5 ? previous.Background : PracticeBoard.Mint;
        camera.Foreground = n==5 ? Brushes.White : PracticeBoard.Dark;
        if (n==5) UpdateCompletion();
    }
    internal Point VerifyCompletionTarget()
    {
        Step(5); UpdateLayout();
        return finish.TranslatePoint(new Point(finish.ActualWidth / 2,finish.ActualHeight / 2),this);
    }
    public void Verify(string folder)
    {
        Show(); UpdateLayout();
        var t = Environment.TickCount64;
        for (int i = 0; i <= 7; i++)
        {
            Step(i==7 ? 3 : i>=5 ? 1 : i);
            if (i==7) board.PreviewDropCue();
            else if (i >= 5) board.PreviewPinch(i==6);
            UpdateLayout();
            {
                var bmp = new RenderTargetBitmap(1280, 800, 96, 96, PixelFormats.Pbgra32); bmp.Render((Visual)Content);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                using var stream = File.Create(Path.Combine(folder, "practice-" + i + ".png")); enc.Save(stream);
            }
            if (i < 5)
            {
                board.Verify(t);
                foreach (var aspect in new[] { 4d/3, 16d/9 })
                {
                    board.Reset(i);
                    sensor.VerifyCapture(board, aspect);
                }
            }
        }
        Close();
    }
}

sealed class PracticeBoard : FrameworkElement
{
    public static readonly Brush Dark = Solid(13, 23, 39), Line = Solid(52, 76, 103), Mint = Solid(105, 237, 215), Blue = Solid(37, 62, 93);
    static readonly Brush Violet = Solid(148, 146, 255), Base = Solid(21, 35, 56), Pale = Solid(177, 199, 224);
    static Brush Solid(byte r, byte g, byte b) { var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush; }
    public int Stage { get; private set; }
    double? previewPhase;
    public void PreviewDropCue()
    {
        previewPhase=.72;
        var grip=new Pinch();
        var joints=new Point[21];
        joints[4]=new Point(-.018,.012);
        void Frame(Point p,double gap,int t) =>
            Input(grip,grip.Update(p,gap,t,dragLesson:true),t,joints);
        Frame(Target,1,0);
        Frame(Target,.2,100);
        Frame(Goal,.2,1200);
        if (!dragging || !CanDrop(point) || Passed) throw new Exception("Drop cue missing");
        InvalidateVisual();
    }
    public void PreviewPinch(bool approaching)
    {
        previewPhase = approaching ? .25 : .15;
        var h = new Point[21];
        h[4] = approaching ? new Point(-.054,.046) : new Point(-.123,.086);
        var grip = new Pinch();
        Pinch.Transition Frame(double gap,int t) => grip.CameraUpdate(Target,gap,t,new Point(.5,.5),1,
            new CameraArea(22,.74),new Rect(0,0,Width,Height));
        var change=Frame(1,0);
        if (approaching) change=Frame(.53,100);
        Input(grip,change,Environment.TickCount64,h);
    }
    public bool CameraOn { get; set; }
    public Point VirtualCursor { get; set; }
    public Action<Point>? CompletionTap { get; set; }
    Point[]? landmarks;
    bool held, armed, multiple, showThumb;
    public Point MapCamera(double x, double y) => new(Width * (.5 + x * .5), Height * y);
    long began, hit, hover = -1, first = -1000;
    Point start, point;
    Vector offset;
    bool dragging, hand;
    string feedback = "";
    public bool AdvanceReady => hit != 0 && Environment.TickCount64 - hit > 760;
    internal Point Target => Stage == 3 ? new Point(730, 193) : new Point(840, 193);
    internal Point Goal => new(950, 193);
    bool CanDrop(Point p) => (Target+(p-start)-Goal).Length<=65 || (p-Goal).Length<=56;
    internal bool Passed => hit != 0;
    public PracticeBoard()
    {
        Width = 1120; Height = 430;
        MouseMove += (_, e) => { hand = false; Aim(e.GetPosition(this), Environment.TickCount64); };
        MouseLeave += (_, _) => hover = -1;
        MouseRightButtonUp += (_,e) => RightClick(e.GetPosition(this), Environment.TickCount64);
        MouseLeftButtonDown += (_, e) => { var p = e.GetPosition(this); CaptureMouse(); Begin(p); };
        MouseLeftButtonUp += (_, e) => { var p = e.GetPosition(this); ReleaseMouseCapture(); if (Stage != 3) Tap(p, Environment.TickCount64); else End(p, Environment.TickCount64); };
    }
    public void Reset(int n)
    {
        VirtualCursor=n==5 ? new Point(SystemParameters.PrimaryScreenWidth/2,SystemParameters.PrimaryScreenHeight/2)
            : MapCamera(.36,.5);
        Stage = n; previewPhase = null; began = Environment.TickCount64; hit = 0; hover = -1; first = -1000; dragging = hand = held = multiple = false; landmarks = null; offset = default; feedback = ""; InvalidateVisual();
    }
    bool Inside(Point p) => Stage==3
        ? Math.Abs(p.X-Target.X)<=48 && Math.Abs(p.Y-Target.Y)<=48
        : (p - Target).Length < 49;
    void Aim(Point p, long now)
    {
        point = p;
        if (hit != 0) return;
        if (Stage == 0)
        {
            if (!Inside(p)) hover = -1;
            else if (hover < 0) hover = now;
            else if (now - hover >= 500) hit = now;
        }
        if (dragging) offset = p - start;
    }
    void Begin(Point p) { if (hit == 0 && Stage == 3) { dragging = Inside(p); start = p; feedback = dragging ? "移动到右侧，松开放下" : "请从左边的目标开始"; } }
    void End(Point p, long now, bool wasReady=false)
    {
        if (!dragging) return; dragging = false; offset = p - start;
        if (wasReady || CanDrop(p)) { hit = now; offset = Goal - Target; }
        else { offset = default; feedback = "松开时未到绿框，请回到左边文件重试"; }
    }
    void Tap(Point p, long now)
    {
        if (!Inside(p) || hit != 0) return;
        if (Stage == 1 || Stage == 2 && now - first <= DesktopInput.GetDoubleClickTime()) hit = now;
        else if (Stage == 2) { first = now; feedback = "再捏一次"; }
        else if (Stage == 4) feedback="时间太短，等金环填满再松开";
    }
    double rightProgress;
    void RightClick(Point p, long now)
    {
        if (hit!=0 || !Inside(p)) return;
        if (Stage==4) hit=now;
        else feedback="这是右键，请短捏后松开";
    }
    public void MultipleHands() => multiple = true;
    public void Lost() { hover = -1; hand = held = multiple = false; feedback = ""; dragging = false; if (hit == 0) offset = default; first = -1000; }
    public void Input(Pinch grip, Pinch.Transition change, long now, Point[]? joints = null)
    {
        multiple = false; landmarks = joints; armed = grip.Armed;
        if (held && !grip.Held && change == Pinch.Transition.None) feedback = "轻捏后及时松开，再试一次";
        held = grip.Held; showThumb=grip.ShowThumb; rightProgress=grip.HoldProgress(now);
        bool wasReady=dragging && CanDrop(point);
        hand = true; var p = grip.Cursor;
        Aim(p, now);
        switch (change)
        {
            case Pinch.Transition.RightClick: RightClick(grip.Anchor,now); break;
            case Pinch.Transition.Tap: Tap(grip.Anchor, now); break;
            case Pinch.Transition.BeginDrag: Begin(grip.Anchor); Aim(p, now); break;
            case Pinch.Transition.Drop: End(p, now,wasReady); break;
        }
    }
    public void Verify(long now)
    {
        var grip = new Pinch();
        void Frame(Point p, double gap, int elapsed) => Input(grip, grip.Update(p, gap, now + elapsed,dragLesson:Stage==3), now + elapsed);
        Frame(Stage < 3 ? MapCamera(.5,.5) : Target, 1, 0);
        if (Stage == 0) Frame(Target, 1, 550);
        if (Stage == 1 || Stage == 2)
        {
            Frame(Target, .2, 90); Frame(Target, .65, 220);
            if (Stage == 2) { if (hit != 0) throw new Exception("single opened"); Frame(Target, .2, 340); Frame(Target, .7, 480); }
        }
        if (Stage == 4) { Frame(Target,.2,100); Frame(Target,.2,900); Frame(Target,.7,1010); }
        if (Stage == 3)
        {
            Frame(Target,.2,100); Frame(Target,.8,180);
            if (Passed) throw new Exception("Stationary pinch accepted");
            Frame(Target,.2,250); Frame(Goal,.2,320);
            if (!dragging || !CanDrop(point) || Passed) throw new Exception("Fast drag feedback");
            Frame(Goal+new Vector(80,0),.7,400);
        }
        if (hit == 0) throw new Exception("lesson failed " + Stage);
    }
    static void Text(DrawingContext dc, string value, Point center, Brush brush, double size = 14)
    {
        var f = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), size, brush, 1);
        dc.DrawText(f, new Point(center.X - f.Width / 2, center.Y - f.Height / 2));
    }
    static void Glow(DrawingContext dc, Point p, double radius, Color color)
    {
        var glow = new RadialGradientBrush(color,Color.FromArgb(0,color.R,color.G,color.B));
        dc.DrawEllipse(glow,null,p,radius,radius);
    }
    static void DemoHand(DrawingContext dc, Point tip, double pinch, bool pointing)
    {
        dc.PushTransform(new TranslateTransform(tip.X,tip.Y));
        dc.PushTransform(new ScaleTransform(1.15,1.15));
        // Work in palm coordinates, keeping the pad of the index finger on the target.
        double bend=pinch*26, tx=pointing ? -40 : -60+43*pinch, ty=pointing ? 78 : 53-48*pinch;
        double lift=pinch*33;
        var edge=new Pen(new SolidColorBrush(Color.FromArgb(185,140,245,255)),1.45);
        var glass=new LinearGradientBrush(Color.FromArgb(220,38,142,164),Color.FromArgb(225,19,53,90),75);
        var outline=new StreamGeometry();
        using(var g=outline.Open()){
            g.BeginFigure(new Point(6,196-lift),true,true);
            void Curve(double a,double b,double c,double d,double x,double y)=>g.BezierTo(new Point(a,b),new Point(c,d),new Point(x,y),true,true);
            Curve(6,166-lift,-24,152-lift,-36,119-lift);
            Curve(-43,100-lift,tx-14-pinch*19,ty+16,tx-9,ty-3);
            Curve(tx-6,ty-14,tx+7,ty-13,tx+10,ty+1);
            Curve(tx+16-pinch*31,ty+26,-22,101-lift,-9,96-lift);
            Curve(2,92-lift,bend*.85-7,35-lift*.47,-10,3);
            Curve(-12,-12,6,-15,11,-2);
            Curve(19+bend,20,15+bend*.5,52-lift,23,75-lift);
            Curve(46,63-lift,88,83-lift,96,107-lift);
            Curve(102,149-lift,74,154-lift,76,196-lift);
            Curve(59,201-lift,22,201-lift,6,196-lift);
        }
        dc.DrawGeometry(glass,edge,outline);
        var ray=new Pen(new SolidColorBrush(Color.FromArgb(215,161,255,250)),2.2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        void Chain(params Point[] joints){
            for(int j=1;j<joints.Length;j++) dc.DrawLine(ray,joints[j-1],joints[j]);
            foreach(var p in joints) dc.DrawEllipse(Dark,new Pen(Mint,1.65),p,3.3,3.3);
        }
        Point wrist=new(40,179-lift);
        Chain(wrist,new(10,140-lift),new(-23,109-lift),new((tx-34)/2-pinch*9,ty*.56+49-lift*.55),new(tx,ty));
        Chain(wrist,new(10,92-lift),new(6+bend*.52,49-lift*.51),new(3+bend*.43,22-lift*.26),new(0,0));
        // The last three fingers fold toward the palm, with their tips in front of the knuckles.
        for(int i=2;i>=0;i--){
            double x=36+i*24, y=57+i*8-lift;
            var finger=new StreamGeometry();
            using(var g=finger.Open()){
                g.BeginFigure(new Point(x-12,y+12),true,true);
                g.BezierTo(new(x-12,y-6),new(x+11,y-6),new(x+13,y+11),true,true);
                g.BezierTo(new(x+16,y+29),new(x+10,y+40),new(x+4,y+47),true,true);
                g.BezierTo(new(x-3,y+55),new(x-17,y+49),new(x-14,y+37),true,true);
                g.BezierTo(new(x-12,y+31),new(x-12,y+24),new(x-12,y+12),true,true);
            }
            dc.DrawLine(ray,wrist,new Point(x,y+37));
            dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(46,133,160),Color.FromRgb(18,69,96),115),edge,finger);
            Chain(new(x-6,y+29),new(x,y+10),new(x+4,y+27),new(x-4,y+41));
        }
        var contact=new Point(-8*pinch,0);
        Glow(dc,contact,34+pinch*12,Color.FromArgb((byte)(88+120*pinch),78,255,227));
        dc.DrawEllipse(Brushes.White,null,new Point(0,0),4,4);
        dc.DrawEllipse(Brushes.White,null,new Point(tx,ty),3.5,3.5);
        dc.DrawEllipse(null,new Pen(Mint,1.8),contact,14+8*pinch,14+8*pinch);
        dc.Pop(); dc.Pop();
    }

    void Object(DrawingContext dc, Point p, bool goal = false)
    {
        var outline = new Pen(goal ? Mint : Violet, 2); if (goal) outline.DashStyle = DashStyles.Dash;
        if (Stage == 0)
        {
            dc.DrawEllipse(Blue, new Pen(Mint, 2), p, 48, 48); dc.DrawEllipse(Mint, null, p, 9, 9); return;
        }
        if (Stage == 1)
        {
            dc.DrawRoundedRectangle(Violet, null, new Rect(p.X - 52, p.Y - 22, 104, 44), 12, 12);
            Text(dc, "点我", p, Dark, 16); return;
        }
        dc.DrawRoundedRectangle(goal ? null : Blue, outline, new Rect(p.X - 40, p.Y - 40, 80, 80), 18, 18);
        if (!goal)
        {
            dc.DrawRoundedRectangle(Brushes.White, null, new Rect(p.X - 18, p.Y - 24, 36, 48), 5, 5);
            for (int i = 0; i < 3; i++) dc.DrawLine(new Pen(Violet, 3), p + new Vector(-10, i * 8 - 9), p + new Vector(i == 2 ? 3 : 10, i * 8 - 9));
        }
        else Text(dc, "放这里", p, Mint, 13);
    }
    protected override void OnRender(DrawingContext dc)
    {
        var now = Environment.TickCount64;
        if (Stage == 0 && hover >= 0 && now - hover >= 500 && hit == 0) hit = now;
        var t = previewPhase ?? ((now - began) % 3000) / 3000d;
        double Smooth(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0,0,Width,Height));
        for (int i=0;i<5;i++) dc.DrawRoundedRectangle(i<=Stage ? Mint : Line,null,new Rect(446+i*48,-176,36,4),2,2);
        if (Stage == 5)
        {
            Glow(dc,new Point(560,155),160,Color.FromArgb(80,63,240,215));
            dc.DrawEllipse(null,new Pen(Mint,2),new Point(560,155),60,60);
            Text(dc, "✓", new Point(560,155), Mint, 52);
            Text(dc, "短捏左键    ·    长捏右键    ·    捏住移动拖拽    ·    双指并拢滚动", new Point(560, 274), Brushes.White, 22);
            Text(dc, CameraOn ? "按 Ctrl + Alt + G 可随时停止手势控制" : "也可以用 Ctrl + Alt + 空格 或 Ctrl + Alt + W", new Point(560, 319), Pale,17); return;
        }
        Text(dc, "动作演示", new Point(280, 32), Mint,18); Text(dc, "跟着做", new Point(840, 32), Pale,18);
        var center = new Point(840,193);
        Glow(dc,center,195,Color.FromArgb(52,121,118,255));
        for (int i=0;i<2;i++) {
            double r = 116 + i*25 + Math.Sin(t*Math.PI*2)*4;
            dc.PushOpacity(.14-i*.06);
            dc.DrawEllipse(null,new Pen(Violet,1.3),center,r,r);
            dc.Pop();
        }
        double amount = Stage switch { 0 => 0, 1 => Smooth((t - .22) * 14) - Smooth((t - .42) * 14), 2 => Smooth((t - .18) * 18) - Smooth((t - .29) * 18) + Smooth((t - .37) * 18) - Smooth((t - .48) * 18), _ => Smooth((t - .17) * 12) - Smooth((t - .75) * 12) };
        var travel = Smooth((t - .29) * 2.5);
        var x = Stage == 3 ? 178 + travel * 178 : Stage == 0 ? 180 + Smooth(t * 2) * 78 : 258;
        dc.PushOpacity(.64);
        Object(dc, new Point(Stage == 0 ? 258 : x, 122));
        dc.Pop();
        DemoHand(dc, new Point(x, 122), amount, Stage == 0);
        if (Stage==4 && t>.23 && t<.82) HandOverlay.HoldRing(dc,new Point(x,122),Math.Min(1,(t-.23)/.36));
        var instruction=Stage switch {
            4 => t<.2 ? "对准文件" : t<.59 ? "捏住，保持不动" : t<.76 ? "金环已满" : "松开，右键点击",
            0 => t<.48 ? "伸出食指" : "对准圆心，停留半秒",
            1 => t<.22 ? "对准按钮" : t<.43 ? "轻捏" : "松开",
            2 => t<.18 ? "对准文件" : t<.37 ? "第一次轻捏" : t<.54 ? "第二次轻捏" : "松开",
            _ => t<.17 ? "对准目标" : t<.29 ? "捏住" : t<.75 ? "保持捏合，向右移动" : "松开放下" };
        Text(dc,instruction,new Point(280,389),Mint,19);
        bool ready=dragging && CanDrop(point);
        if (Stage == 3)
        {
            var frame=new Rect(Goal.X-56,Goal.Y-56,112,112);
            var outline=new Pen(ready || hit!=0 ? Mint : Pale,ready ? 3 : 1.6);
            if (!ready && hit==0) outline.DashStyle=DashStyles.Dash;
            if (ready) Glow(dc,Goal,96,Color.FromArgb(110,44,245,166));
            dc.DrawRoundedRectangle(null,outline,frame,20,20);
            if (!ready && hit==0) Text(dc,"放这里",Goal,Pale,16);
            if (!ready && (dragging || (hand && armed && Inside(point))))
            {
                var icon=Target+offset;
                dc.DrawRoundedRectangle(null,new Pen(dragging ? Brushes.Gold : Violet,2),new Rect(icon.X-46,icon.Y-46,92,92),20,20);
            }
            Text(dc,"桌面操作时，捏住后就开始移动，避免触发右键",new Point(840,338),Pale,14);
        }
        Object(dc, Target + offset);
        if (hand && landmarks != null)
        {
            dc.PushClip(new RectangleGeometry(new Rect(540,0,600,430)));
            HandOverlay.Tips(dc,landmarks,point,Width/2/.74,Height/.74,held,showThumb);
            if (held && Stage==4) HandOverlay.HoldRing(dc,point,rightProgress);
            dc.Pop();
        }
        if (Stage==4 && hit!=0)
        {
            dc.DrawRoundedRectangle(Blue,new Pen(Line,1),new Rect(878,198,138,86),12,12);
            Text(dc,"打开",new Point(947,222),Brushes.White,16);
            Text(dc,"属性",new Point(947,257),Pale,16);
        }
        if (Stage == 2 && now - first > DesktopInput.GetDoubleClickTime() && feedback == "再捏一次") feedback = "连续捏两次试试";
        string status = hit != 0 ? "✓  做到了" : multiple ? "请只用一只手练习" :
            CameraOn && !hand ? "请将一只手完整放入画面" :
            hand && Stage > 0 && !armed ? "先张开拇指和食指" :
            ready ? "已到位，现在松开拇指和食指" :
            dragging ? "已抓住，保持捏合，整只手向右移" :
            hand && Stage==3 && held ? "没抓到文件，请松开后重新对准" :
            hand && Stage==3 && Inside(point) ? "已对准，捏住文件向右移" :
            hand && Stage==3 ? feedback!="" ? feedback : "将青点移到左边的文件上" :
            hand && Stage > 0 && !Inside(point) ? "用青色食指点对准目标" :
            hand && held && Stage==4 ? rightProgress>=1 ? "金环已满，松开发右键" : "保持不动，等金环填满" :
            hand && held && Stage > 0 ? Stage == 3 ? "已捏住，向右移动" : "已捏住，请松开" :
            feedback != "" ? feedback : Stage == 0 && hover >= 0 ? "保持不动…" :
            hand && Stage == 4 ? "原地长捏，等金环填满" : hand && Stage > 0 ? "拇指与食指轻捏" : "等待你的操作";
        Text(dc, status, new Point(840, 389), hit != 0 || held ? Mint : Pale, 19);
    }
}
