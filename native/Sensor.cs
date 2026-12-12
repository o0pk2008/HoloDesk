using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace HoloDesk;
sealed class Sensor : IDisposable
{
    const string Origin = "https://lab.holodesk.invalid/";
    readonly Scene scene;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(36) };
    DesktopInput mouse = new();
    readonly Pinch grip = new();
    Window? lab;
    WebView2? view;
    HandOverlay? overlay;
    TaskCompletionSource? loaded;
    TaskCompletionSource? starting;
    public bool Starting => starting != null;
    bool active, test, sceneDrag;
    long last, lastTick;
    readonly AirGestures air = new();
    readonly Motion motion = new();
    readonly EscapeWave wave = new();
    readonly GrabScroll grabScroll = new();
    nint scrollWindow;
    nint waveWindow;
    readonly Reach reach = new();
    public void PreviewArea(int margin)
    {
        if (active || view?.CoreWebView2 is not { } web || loaded?.Task.IsCompletedSuccessfully != true) return;
        var b = new CameraArea(margin,.74).Bounds;
        web.PostWebMessageAsJson(JsonSerializer.Serialize(new { area = new[] { b.X,b.Y,b.Width,b.Height } }));
    }
    long lastHand;
    bool idle;
    void SetIdle(bool next)
    {
        if (idle==next) return;
        idle=next;
        timer.Interval=TimeSpan.FromMilliseconds(idle ? 260 : 36);
        if (active) view?.CoreWebView2?.PostWebMessageAsString(idle ? "idle" : "active");
        if (!test && active && idle) scene.Notice?.Invoke("手势低功耗模式 · 摄像头仍开启，举手恢复");
    }
    public void ApplyDistances()
    {
        reach.Clear(); grip.Stabilize=scene.Options.Stabilize;
        grip.SlowGain=scene.Options.SlowSpeed/100d;
        if (!scene.Options.Idle) SetIdle(false);
        ResetTracking();
        grip.Close = scene.Options.PinchDistance / 100d;
        grip.Open = scene.Options.ReleaseDistance / 100d;
        grip.RightDelay = scene.Options.RightDelay;
        var area = new CameraArea(scene.Options.EdgeMargin,.74).Bounds;
        view?.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { close = grip.Close, open = grip.Open, rightDelay = grip.RightDelay,
            area = new[] { area.X,area.Y,area.Width,area.Height } }));
    }
    public bool Running => active;
    public bool Suspended { get; private set; }
    long wakeStart = -1;
    bool waitRelease;
    public void TogglePause()
    {
        if (!active || Lesson != null) return;
        Suspended = !Suspended;
        scene.StopVoice(); SetIdle(false); lastHand=Environment.TickCount64;
        waitRelease = false; wakeStart = -1; Cancel();
        scene.UpdatePauseButton(!Suspended);
        if (Suspended && !test) (overlay ??= new HandOverlay()).ShowPause(false);
        if (!Suspended && !test) scene.Notice?.Invoke("已恢复手势控制");
    }
    public PracticeBoard? Lesson { get; set; }
    public static bool Available { get { try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); } catch { return false; } } }
    public Sensor(Scene desktop)
    {
        desktop.Activated += RestoreOverlay;
        desktop.PauseRequested += TogglePause;
        scene = desktop; scene.StopHands += Stop; timer.Tick += (_, _) =>
        {
            if (!active) return;
            long now = Environment.TickCount64;
            if (now - last > 430)
            {
                if (Suspended) { wakeStart = -1; waitRelease = false; }
                else Cancel();
            }
            if (now - last > 4000) { Stop(); scene.Notice?.Invoke("摄像头无响应，已停止手势控制"); return; }
            if (now - lastTick >= 30) { view?.CoreWebView2?.PostWebMessageAsString("tick"); lastTick = now; }
        };
    }
    public async Task Start(bool control = false)
    {
        if (Starting) return;
        if (active && control) { if (Suspended) TogglePause(); return; }
        if (control)
        {
            var pending = starting = new(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                await Open(true);
                await pending.Task.WaitAsync(TimeSpan.FromSeconds(25));
            }
            catch (OperationCanceledException) when (pending.Task.IsCanceled) { }
            catch (TimeoutException) { Stop(); throw new InvalidOperationException("摄像头启动超时，请检查相机权限或其他应用占用情况。"); }
            catch { Stop(); throw; }
            finally { starting = null; }
            return;
        }
        await Open(false);
    }
    async Task Open(bool control)
    {
        if (!control && lab?.Opacity == 0) Stop();
        if (active) { Pause(); view?.CoreWebView2?.PostWebMessageAsString("pause"); }
        if (lab != null)
        {
            if (!control) { lab.Show(); lab.WindowState = WindowState.Normal; lab.Activate(); }
            else if (loaded != null)
            {
                await loaded.Task.WaitAsync(TimeSpan.FromSeconds(18));
                view?.CoreWebView2.PostWebMessageAsString("start");
            }
            return;
        }
        if (!Available) throw new InvalidOperationException("缺少 Microsoft Edge WebView2 Runtime，请从微软官网安装后重试。");
        var ready = loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var webview = view = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(8, 14, 27) };
        var window = lab = new Window { Title = "HoloDesk · 手势实验室", Width = Math.Min(1170, SystemParameters.WorkArea.Width), Height = Math.Min(940, SystemParameters.WorkArea.Height), WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = webview, Background = Brushes.Black, ShowInTaskbar = !test, ShowActivated = !test, Opacity = test ? 0 : 1 };
        if (control)
        {
            window.ShowActivated = window.ShowInTaskbar = false;
            window.Opacity = 0;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = SystemParameters.VirtualScreenLeft - window.Width - 100;
        }
        window.Closed += (_, _) => { Pause(); ready.TrySetCanceled(); starting?.TrySetCanceled(); webview.Dispose(); lab = null; view = null; };
        window.Show();
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoloDesk", test ? "LabTest" : "Lab");
            var env = await CoreWebView2Environment.CreateAsync(null, folder, new CoreWebView2EnvironmentOptions(test ? "--use-fake-device-for-media-stream" : ""));
            if (window != lab) return;
            await webview.EnsureCoreWebView2Async(env);
            if (window != lab) return;
            var web = webview.CoreWebView2;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultContextMenusEnabled = false; web.Settings.IsStatusBarEnabled = false;
            web.NavigationStarting += (_, e) => e.Cancel = e.Uri != Origin;
            web.PermissionRequested += (_, e) =>
            {
                e.SavesInProfile = false;
                bool allow = window == lab && e.Uri == Origin && e.PermissionKind == CoreWebView2PermissionKind.Camera
                    && (Starting || (!control && window.IsVisible && e.IsUserInitiated));
                e.State = allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            };
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.ProcessFailed += (_, _) => { if (window == lab) Stop(); };
            var asm = typeof(Sensor).Assembly;
            var resources = asm.GetManifestResourceNames().Where(n => n.StartsWith("lab/")).ToDictionary(n => n.Replace('\\', '/')[4..], n => n);
            web.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            web.WebResourceRequested += (_, e) =>
            {
                var uri = e.Request.Uri;
                string path = uri.StartsWith(Origin, StringComparison.Ordinal) ? uri[Origin.Length..] : "!";
                if (path == "") path = "index.html";
                if (!resources.TryGetValue(path, out var name))
                {
                    e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", ""); return;
                }
                var content = Path.GetExtension(path) switch { ".js" => "text/javascript", ".html" => "text/html; charset=utf-8", ".css" => "text/css", ".png" => "image/png", ".wasm" => "application/wasm", _ => "application/octet-stream" };
                using var source = asm.GetManifestResourceStream(name)!;
                var data = new MemoryStream(); source.CopyTo(data); data.Position = 0;
                e.Response = env.CreateWebResourceResponse(data, 200, "OK", "Content-Type: " + content + "\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; media-src 'self' blob:; base-uri 'none'; frame-ancestors 'none'");
            };
            web.WebMessageReceived += (_, e) =>
            {
                if (e.Source != Origin || lab != window) return;
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                var msg = doc.RootElement;
                switch (msg.GetProperty("kind").GetString())
                {
                    case "ready": ApplyDistances(); ready.TrySetResult(); break;
                    case "cameraError":
                        var reason = msg.GetProperty("message").GetString() ?? "摄像头无法使用";
                        if (Starting) starting?.TrySetException(new InvalidOperationException(reason));
                        else if (control) { scene.Notice?.Invoke(reason); Dispatcher.CurrentDispatcher.InvokeAsync(Stop); }
                        break;
                    case "start":
                        if (!window.IsVisible) return;
                        active = true; lastHand = last = Environment.TickCount64; timer.Start(); window.Hide();
                        scene.UpdatePauseButton(Lesson == null);
                        starting?.TrySetResult();
                        if (!test && Lesson == null) scene.Notice?.Invoke("手势控制已开启 · Ctrl + Alt + G 停止"); break;
                    case "pause": Pause(); if (!test && !control) window.Show(); break;
                    case "frame":
                        if (active)
                        {
                            last = Environment.TickCount64;
                            if (test) { if (msg.GetProperty("aspect").GetDouble() > 0) testFrames++; break; }
                            var hands = msg.GetProperty("points").Deserialize<double[][]>();
                            if (hands == null || hands.Length > 2 || hands.Any(h => h.Length != 42 || h.Any(v => !double.IsFinite(v)))) { Cancel(); break; }
                            Frame(hands.Select(h => Enumerable.Range(0, 21).Select(i => new Point(h[2 * i], h[2 * i + 1])).ToArray()).ToArray(), msg.GetProperty("block").GetBoolean(), msg.GetProperty("action").GetString(), msg.GetProperty("aspect").GetDouble());
                        }
                        break;
                }
            };
            web.Navigate(Origin);
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(18));
            if (control && window == lab) web.PostWebMessageAsString("start");
        }
        catch (Exception) { if (window != lab) return; window.Close(); throw; }
    }
    void Frame(Point[][] hands, bool block, string? op, double aspect)
    {
        if (hands.Length>0 || Lesson!=null || Suspended)
        {
            lastHand=last;
            if (idle) { SetIdle(false); reach.Clear(); Cancel(); return; }
        }
        else if (active && scene.Options.Idle && last-lastHand>=45000) SetIdle(true);
        var poses = Array.ConvertAll(hands,p => AirGestures.Pose(p,aspect));
        if (Suspended)
        {
            bool fists = poses.Length == 2 && poses.All(p => p == PalmPose.Fist);
            if (fists)
            {
                if (wakeStart < 0) wakeStart = last;
                if (last-wakeStart >= 1200) waitRelease = true;
            }
            else if (waitRelease && hands.Length == 0) { TogglePause(); return; }
            else wakeStart = -1;
            if (!test) (overlay ??= new HandOverlay()).ShowPause(waitRelease);
            return;
        }
        if (hands.Length == 0) { Cancel(); return; }
        bool fist = Array.IndexOf(poses,PalmPose.Fist) >= 0;
        double width = SystemParameters.PrimaryScreenWidth, height = SystemParameters.PrimaryScreenHeight;
        var h = hands[0];
        if (!scene.Options.RelativeMouse && scene.Options.Calibrate && Lesson==null && hands.Length==1 && !fist && !block && !grip.Held && Pinch.Gap(h,aspect)>grip.Open)
            reach.Observe(h,aspect);
        var area = CurrentArea;
        var options=scene.Options;
        bool relative=options.RelativeMouse;
        Trackpad Pad(Point start) => new(start,Math.Clamp(aspect,.25,5),options.MouseSpeed/100d);
        var tip = area.Map(h[8]);
        var pointerTip=!relative && grip.SlowGain<1 ? area.Pointer(h[8]) : tip;
        var pointerPos=new Point(pointerTip.X*(width-1),pointerTip.Y*(height-1));
        var palm = new Point((h[5].X+h[9].X+h[17].X)/3, (h[5].Y+h[9].Y+h[17].Y)/3);
        var pos = new Point(tip.X * (width - 1), tip.Y * (height - 1));
        double Gap(Point[] p) => Pinch.Gap(p, aspect);
        if (Lesson is { } lesson)
        {
            if (hands.Length != 1) { Cancel(); lesson.MultipleHands(); return; }
            // Bent index fingers with the other fingers tucked can look like
            // a fist. Keep a captured practice pinch until the fingers reopen.
            bool practicePinch=lesson.Stage==3 && grip.Armed && (grip.Held || Gap(h)<grip.Open);
            if (fist && !practicePinch) { Cancel(); return; }
            if (lesson.Stage == 5)
            {
                // Show the full-screen pointer but keep all input inside the guide.
                var change = grip.CameraUpdate(relative?h[8]:pointerPos, Gap(h), last, palm, Math.Max(1,width/1250),area,
                    new Rect(0,0,width-1,height-1),relative?Pad(lesson.VirtualCursor):null);
                lesson.VirtualCursor=grip.Cursor;
                if (!test)
                {
                    overlay ??= new HandOverlay(); overlay.Area=area; overlay.Progress=0; overlay.Feedback=null;
                    overlay.Paint(hands, grip.Cursor, grip.Held, scene.Options.HandDisplay,approaching:grip.ShowThumb);
                }
                if (change == Pinch.Transition.Tap)
                {
                    var anchor = grip.Anchor;
                    Dispatcher.CurrentDispatcher.InvokeAsync(() =>
                    {
                        if (Running && Lesson == lesson && lesson.Stage == 5) lesson.CompletionTap?.Invoke(anchor);
                    });
                }
                return;
            }
            var local = lesson.MapCamera(pointerTip.X,pointerTip.Y);
            var ev = grip.CameraUpdate(relative?h[8]:local, Gap(h), last, palm,1,area,
                new Rect(lesson.Width/2,0,lesson.Width/2,lesson.Height),relative?Pad(lesson.VirtualCursor):null,dragLesson:lesson.Stage==3);
            lesson.VirtualCursor=grip.Cursor;
            lesson.Input(grip, ev, last, h);
            return;
        }
        void ShowGrab(bool held)
        {
            if (test) return;
            if (mouse.Current() is not Point pixel) { overlay?.Hide(); return; }
            var dpi=VisualTreeHelper.GetDpi(scene);
            var pointer=new Point(pixel.X/dpi.DpiScaleX,pixel.Y/dpi.DpiScaleY);
            (overlay??=new HandOverlay()).PaintGrab(h,palm,pointer,aspect,options.HandDisplay,
                poses[0]==PalmPose.Spread,held);
        }
        bool wavePose=options.WaveEscape && hands.Length==1 && !block && !grip.Held &&
            Gap(h)>=grip.Open && (poses[0]==PalmPose.Spread || (!options.Swipe && poses[0]==PalmPose.Flat));
        if (wavePose && waveWindow!=DesktopInput.Foreground)
        {
            wave.Reset(); waveWindow=DesktopInput.Foreground;
        }
        if (grip.Held || block || hands.Length!=1 || fist) wave.Reset();
        bool escape=wave.Track(wavePose,palm,last);
        if (wavePose && wave.Tracking && (wave.Completed || poses[0]!=PalmPose.Spread))
        {
            grabScroll.Reset();
            motion.Reset(); ResetGrip(); air.Reset();
            if (escape)
            {
                if (scene.IsVisible && scene.IsActive) scene.Back();
                else if (!test) mouse.Escape(waveWindow);
            }
            if (poses[0]==PalmPose.Spread) ShowGrab(false);
            else if (!test) overlay?.Hide();
            return;
        }
        if (options.GrabScroll && hands.Length==1 && !scene.IsVisible && !block && !grip.Held &&
            op is not ("files" or "windows" or "back") && !wave.Completed &&
            !(options.Swipe && !grabScroll.Active && poses[0]==PalmPose.Flat))
        {
            var foreground=DesktopInput.Foreground;
            if (scrollWindow!=foreground) { grabScroll.Reset(); scrollWindow=foreground; }
            if (grabScroll.Track(poses[0],palm,last,out var units))
            {
                motion.Reset(); ResetGrip(); air.Reset();
                if (units!=0 && (!test || mouse.Simulated)) mouse.ScrollHere(units);
                ShowGrab(grabScroll.Gripped);
                return;
            }
        }
        else grabScroll.Reset();
        if (hands.Length==1 && poses[0]==PalmPose.Spread && !block && !grip.Held &&
            op is not ("files" or "windows" or "back"))
        {
            motion.Reset(); ResetGrip(); air.Reset();
            ShowGrab(false);
            return;
        }
        string? feedback=null;
        var gesture=MotionType.None;
        if (hands.Length==1 && !block && !grip.Held && !fist && (!scene.IsVisible || scene.Previewing))
        {
            if (!scene.IsVisible && (options.Scroll || options.Swipe) && Motion.Joined(h,aspect)) gesture=MotionType.Fingers;
            else if (!wavePose && options.Swipe && poses[0] is PalmPose.Flat or PalmPose.Spread) gesture=MotionType.Palm;
        }
        var motionPoint = gesture==MotionType.Fingers ? new Point((h[8].X+h[12].X)/2,(h[8].Y+h[12].Y)/2) : h[9];
        var move=motion.Track(gesture,motionPoint,last,options.Scroll,options.Swipe);
        if (move.Consumed)
        {
            ResetGrip(); air.Reset();
            if (move.Wheel!=0 && !test)
            {
                var dpi=VisualTreeHelper.GetDpi(scene);
                if (relative) mouse.ScrollHere(move.Wheel*120);
                else mouse.Wheel(new Point(pos.X*dpi.DpiScaleX,pos.Y*dpi.DpiScaleY),move.Wheel);
            }
            if (move.Direction!=0)
            {
                if (scene.Previewing) scene.SwipeMedia(move.Direction);
                else if (!test) mouse.Cycle(gesture==MotionType.Fingers,move.Direction);
            }
            if (!test)
            {
                if (relative) { overlay?.Hide(); return; }
                overlay ??= new HandOverlay(); overlay.Area=area;
                overlay.Feedback=gesture==MotionType.Fingers ? "双指导航" : "收手后可再次横挥";
                overlay.Paint(hands,pos,false,options.HandDisplay,poses);
            }
            return;
        }
        if (!air.Zooming && !grip.Held && op is ("files" or "windows" or "back"))
        {
            Cancel(); scene.Signal(op,0,0); return;
        }
        if (hands.Length != 1 || block || fist)
        {
            ResetGrip();
            bool dual = !block && !fist && scene.CanScale && hands.Length == 2 &&
                hands.All(p => air.Zooming ? Gap(p) < grip.Open : Gap(p) <= grip.Close);
            double ratio = air.Zoom(dual ? Math.Abs(hands[0][8].X-hands[1][8].X) : 0);
            if (ratio != 1) scene.Scale(ratio);
        }
        else
        {
            air.Zoom(0);
            var dpi = VisualTreeHelper.GetDpi(overlay ?? (Visual)scene);
            Trackpad? pad=null;
            if (relative)
            {
                if (mouse.Current() is not Point pixel || pixel.X<0 || pixel.Y<0 ||
                    pixel.X>=width*dpi.DpiScaleX || pixel.Y>=height*dpi.DpiScaleY)
                {
                    Cancel(); return;
                }
                var current=new Point(Math.Min(width-1,pixel.X/dpi.DpiScaleX),Math.Min(height-1,pixel.Y/dpi.DpiScaleY));
                // A physical mouse move establishes a new origin too.
                if (grip.Armed && !grip.Held && (current-grip.Cursor).Length>2) ResetGrip();
                pad=Pad(current);
            }
            bool attaching=relative && !grip.Armed;
            var transition = grip.CameraUpdate(relative?h[8]:pointerPos, Gap(h), last, palm,Math.Max(1,width/1250),area,new Rect(0,0,width-1,height-1),pad);
            bool edge = !relative && grip.LimitEdges(pos,width-1,height-1,Gap(h)>=grip.Open && transition==Pinch.Transition.None);
            if (!relative && !edge && !grip.Locked && options.Snap && !test && !grip.Held && Gap(h)>=grip.Open && transition==Pinch.Transition.None)
                grip.Snap(scene.Assist(grip.Cursor,out feedback));
            var cursor = new Point(Math.Clamp(grip.Cursor.X, 0, width - 1), Math.Clamp(grip.Cursor.Y, 0, height - 1));
            Point Pixel(Point p) => new(p.X>=width-1 ? width*dpi.DpiScaleX-1 : p.X*dpi.DpiScaleX,
                                         p.Y>=height-1 ? height*dpi.DpiScaleY-1 : p.Y*dpi.DpiScaleY);
            Point Local(Point p) => new(p.X - scene.Left, p.Y - scene.Top);
            pos = cursor;
            if (!attaching && (!test || mouse.Simulated) && grip.Armed && !grip.Held && transition == Pinch.Transition.None)
            {
                var real=mouse.Follow(Pixel(cursor),last,relative);
                pos=new Point(Math.Min(width-1,real.X/dpi.DpiScaleX),Math.Min(height-1,real.Y/dpi.DpiScaleY));
                if (pos!=cursor) grip.Snap(pos);
            }
            if (scene.IsVisible) scene.Hint(Local(pos),feedback!=null);
            if (grip.Dragging) feedback="拖动中";
            else if (grip.Held && !scene.IsVisible) feedback=grip.HoldProgress(last)>=1 ? "右键 · 松开" : "左键 · 长捏为右键";
            switch (transition)
            {
                case Pinch.Transition.Tap:
                    if (scene.IsVisible) scene.HandTap(Local(grip.Anchor), last);
                    else if (!test || mouse.Simulated) mouse.Click(Pixel(grip.Anchor),last,false); break;
                case Pinch.Transition.RightClick:
                    if (scene.IsVisible) scene.Back();
                    else if (!test || mouse.Simulated) mouse.Click(Pixel(grip.Anchor),last,true);
                    break;
                case Pinch.Transition.BeginDrag:
                    sceneDrag = scene.IsVisible;
                    if (sceneDrag) scene.HandStart(Local(grip.Anchor)); else if (!test || mouse.Simulated) mouse.Begin(Pixel(grip.Anchor));
                    goto case Pinch.Transition.Move;
                case Pinch.Transition.Move:
                    if (sceneDrag != scene.IsVisible) { Cancel(); return; }
                    if (sceneDrag) scene.HandMove(Local(pos)); else mouse.Move(Pixel(pos)); break;
                case Pinch.Transition.Drop:
                    if (sceneDrag) scene.HandEnd(false); else mouse.End(false); break;
            }
        }
        if (!test && !Suspended)
        {
            overlay ??= new HandOverlay(); overlay.Area=area; overlay.Feedback=feedback; overlay.Progress=scene.IsVisible ? 0 : grip.HoldProgress(last);
            overlay.Paint(hands, pos, grip.Held || air.Zooming, scene.Options.HandDisplay, poses, !scene.IsVisible,grip.ShowThumb);
        }
    }
    CameraArea CurrentArea => new(scene.Options.EdgeMargin, Math.Clamp(reach.Range*100/scene.Options.MouseSpeed,.42,.96));
    void ResetGrip()
    {
        scene.ClearMagnet();
        if (grip.Reset() == Pinch.Transition.Cancel) { mouse.End(true); scene.HandEnd(true); }
    }
    void Cancel() { grabScroll.Reset(); wave.Reset(); motion.Reset(); ResetGrip(); mouse.End(true); scene.HandEnd(true); Lesson?.Lost(); air.Reset(); overlay?.Hide(); }
    internal void ResetTracking() => Cancel();
    internal void EndLesson(bool continueControl)
    {
        Cancel();
        Lesson = null;
        if (!continueControl || !active) Stop();
        else { scene.UpdatePauseButton(true); if (!test) scene.Notice?.Invoke("手势控制已开启 · Ctrl + Alt + G 停止"); }
    }
    void Pause() { active = Suspended = waitRelease = false; wakeStart = -1; scene.StopVoice(); SetIdle(false); scene.UpdatePauseButton(false); timer.Stop(); Cancel(); }
    public void Stop()
    {
        Pause();
        try { view?.CoreWebView2?.PostWebMessageAsString("stop"); }
        catch (InvalidOperationException) { /* The WebView process has already exited. */ }
        finally { lab?.Close(); }
    }
    internal void VerifyCapture(PracticeBoard board, double aspect)
    {
        if (Lesson != board || Running) throw new InvalidOperationException("Practice must be isolated");
        Cancel();
        long start = Environment.TickCount64;
        void Send(Point target, double gap, int ms, double bend = 0,bool folded=false)
        {
            var h = new Point[21];
            var raw = CurrentArea.Sample(new Point(target.X * 2 / board.Width - 1,target.Y / board.Height));
            if (scene.Options.RelativeMouse)
                raw=new Point(.4+(target.X-board.Target.X)/(board.Width*.9*scene.Options.MouseSpeed/100),.4);
            var x=raw.X; var y=raw.Y;
            h[8] = new Point(x, y+bend);
            h[4] = new Point(x-gap*.16/aspect, y+bend);
            h[0] = new Point(x, y+.28); h[9] = new Point(x, y+.12);
            h[5] = new Point(x-.06/aspect, y+.12); h[17] = new Point(x+.06/aspect,y+.12);
            h[6] = new Point(x,y+.095);
            if (folded)
            {
                for (int i=12;i<=20;i+=4) { h[i]=new(x,y+.18); h[i-2]=new(x,y+.07); }
                if (AirGestures.Pose(h,aspect)!=PalmPose.Fist) throw new Exception("Expected tucked-finger sample");
            }
            last = start + ms;
            Frame([h], false, null, aspect);
        }
        var p = board.Target;
        if (board.Stage!=3) board.VirtualCursor=p;
        Send(p, .8, 0);
        if (board.Stage == 0) Send(p, .8, 600);
        else
        {
            Send(p, .18, 100);
            Frame([],false,null,aspect);
            Send(p, .18, 200); Send(p, .8, 300);
            if (board.Passed || grip.Held) throw new Exception("Lost hand caused a click");
            Send(p, .18, 400);
            Send(p, .44, 610,.058);
            if (!grip.Held || grip.Dragging!=(board.Stage==3) || (grip.Cursor-grip.Anchor).Length>.01)
                throw new Exception("Finger bend shifted the practice target");
            if (board.Stage < 3)
            {
                Send(p,.7,720);
                if (board.Stage == 2)
                {
                    if (board.Passed) throw new Exception("Expected a second pinch");
                    Send(p,.18,900); Send(p,.75,1070);
                }
            }
            else if (board.Stage==4) { Send(p,.18,1700); Send(p,.8,1800); }
            else
            {
                // A learner can pause to read the instruction before moving.
                Send(p,.19,1800);
                var middle=p+(board.Goal-p)*.5;
                Send(middle,.22,1950,.115,true);
                if (!grip.Dragging) throw new Exception("Paused pinch could not start the tutorial drag");
                Send(board.Goal,.22,2130);
                Send(board.Goal,.8,2260);
            }
        }
        if (!board.Passed) throw new Exception($"Camera gesture failed on step {board.Stage+1} at {aspect}");
        Cancel();
    }
    void RestoreOverlay(object? sender, EventArgs e)
    {
        if (overlay is { IsVisible: true }) overlay.Hide(); // Next frame shows above the activated 3D view without taking focus.
    }
    public void Dispose() { scene.Activated -= RestoreOverlay; scene.PauseRequested -= TogglePause; scene.StopHands -= Stop; Stop(); overlay?.Close(); overlay = null; }
    int testFrames;
    public async Task Smoke()
    {
        Motion.Verify();
        PointerMotion.Verify();
        RelativeMotion.Verify();
        test = true;
        var flags = new System.Collections.Generic.List<uint>();
        var positions = new System.Collections.Generic.List<Point>();
        var scrolls = new System.Collections.Generic.List<int>();
        mouse=new DesktopInput((location,buttons)=>{ positions.Add(location); flags.AddRange(buttons); },scrolls.Add);
        if (Program.OnLaunch(null,[])!=null || Program.OnLaunch(scene.Options,["--settings"])!=null ||
            Program.OnLaunch(scene.Options,["--lab"])!=LaunchMode.Lab ||
            Program.OnLaunch(scene.Options with { Launch=LaunchMode.Tray },[])!=LaunchMode.Tray ||
            Program.OnLaunch(scene.Options,[])!=LaunchMode.Control) throw new Exception("Startup mode");
        await Start(true);
        if (!Running || Lesson!=null || lab?.IsVisible!=false) throw new Exception("Background startup");
        Stop();
        if (Running || lab!=null) throw new Exception("Stop after startup");
        testFrames=0;
        var guide = new Practice(this,true,autoCamera:true);
        guide.Show();
        for (int i = 0; i < 150 && testFrames < 4; i++) await Task.Delay(80);
        if (testFrames < 4)
        {
            var state = await view!.CoreWebView2.ExecuteScriptAsync("document.body.innerText.slice(0,180)");
            throw new Exception("Camera simulation did not start: " + state);
        }
        var target = guide.VerifyCompletionTarget();
        Lesson!.VirtualCursor=target;
        var h = new Point[21];
        h[8] = CurrentArea.Sample(new Point(target.X / (SystemParameters.PrimaryScreenWidth-1),target.Y / (SystemParameters.PrimaryScreenHeight-1)));
        h[9] = new Point(.5,.5); h[0] = new Point(.5,.7);
        void Send(double gap)
        {
            h[4] = h[8] + new Vector(gap,0);
            last += 80;
            Frame([h],false,null,1);
        }
        Send(.03); Send(.18);
        if (!guide.IsVisible) throw new Exception("Carried pinch closed completion");
        Send(.03); Send(.18);
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { });
        if (guide.IsVisible || Lesson != null || !Running || grip.Armed) throw new Exception("Completion handoff failed");
        TogglePause();
        Send(.18); Send(.03); Send(.18);
        Frame([h],false,"files",1);
        if (grip.Armed || scene.IsVisible || !Suspended) throw new Exception("Paused input leaked");
        var fist = new Point[21];
        fist[0] = new(.5,.7); fist[9] = new(.5,.5); fist[5]=new(.43,.5); fist[17]=new(.57,.5);
        for (int i=8; i<=20; i+=4) { fist[i]=new(.5,.58); fist[i-2]=new(.5,.45); }
        Frame([fist,fist],false,"back",1);
        for (int i=0;i<13;i++) { last+=100; Frame([fist,fist],false,null,1); }
        if (!Suspended || !waitRelease) throw new Exception("Resume hold missing");
        Frame([],false,null,1);
        if (Suspended || grip.Armed || !Running) throw new Exception("Resume failed");
        last+=45001;
        Frame([],false,null,1);
        if (!idle || timer.Interval.TotalMilliseconds<240) throw new Exception("Idle throttle");
        Frame([h],false,"files",1);
        if (idle || grip.Armed || scene.IsVisible) throw new Exception("Wake leaked input");
        if (positions.Count!=0) throw new Exception("Practice or pause sent mouse input");
        h[8]=new(.35,.45); Send(.18);
        if (positions.Count!=0 || grip.Cursor!=new Point(0,0)) throw new Exception("First frame warped pointer");
        h[8]=new(.55,.45); Send(.18);
        if (positions.Count!=1 || positions[0].X<=0) throw new Exception("Pointer did not follow");
        var savedPosition=positions[0];
        Frame([fist],false,null,1);
        h[8]=new(.18,.27); Send(.18);
        Frame([],false,null,1);
        h[8]=new(.73,.62); Send(.18);
        if (positions.Count!=1 || mouse.Current()!=savedPosition) throw new Exception("Re-entry moved cursor");
        Send(.03); Send(.18);
        if (!flags.SequenceEqual(new uint[]{2,4})) throw new Exception("First click was delayed");
        Send(.03); Send(.18);
        Send(.03); for(int i=0;i<10;i++) Send(.03); Send(.18);
        if (!flags.SequenceEqual(new uint[]{2,4,2,4,8,16})) throw new Exception("Button sequence mismatch");
        Send(.03); last+=220; h[9]=new(.83,.5); Send(.03);
        Frame([],false,null,1);
        if (!flags.SequenceEqual(new uint[]{2,4,2,4,8,16,2,4})) throw new Exception("Drag release failed");
        var initialPositions=positions.Count;
        var open=(Point[])fist.Clone();
        open[4]=new(.25,.43);
        for(int i=8;i<=20;i+=4) open[i]=new(.38+(i-8)*.02,.28);
        void Stroke(Point[] hand,double dy=0,double dx=0,int elapsed=60)
        {
            last+=elapsed;
            Frame([hand.Select(p=>p+new Vector(dx,dy)).ToArray()],false,null,1);
        }
        void Spread() { Stroke(open); Stroke(open); Stroke(open); }
        Stroke(fist); Stroke(fist,-.08);
        if (grabScroll.Active) throw new Exception("Clutch entered grab mode");
        Spread();
        if (!grabScroll.Active || grabScroll.Gripped || grip.Armed) throw new Exception("Open hand did not freeze pointer");
        Stroke(fist);
        if (!grabScroll.Gripped) throw new Exception("Grab never closed");
        Stroke(fist,.005); Stroke(fist,0,.05);
        if (scrolls.Count!=0) throw new Exception("Unintentional grab scroll");
        Stroke(fist,-.065); Stroke(fist,-.065); Stroke(fist,.025);
        if (scrolls.Count!=2 || scrolls[0]>=0 || scrolls[1]<=0) throw new Exception("Grab direction or drift");
        Stroke(open,-.03);
        if (grabScroll.Gripped) throw new Exception("Open palm did not release grab");
        Spread(); Stroke(fist); Stroke(fist,.06);
        Frame([],false,null,1); Stroke(fist); Stroke(fist,.1);
        if (grabScroll.Active) throw new Exception("Grab survived tracking loss");
        Spread(); Stroke(fist); Stroke(fist,-.06,elapsed:350);
        if (scrolls.Count!=3 || scrolls[2]<=0 || positions.Count!=initialPositions || flags.Count!=8)
            throw new Exception("Grab release, tracking loss or pointer lock");
        scene.Options=scene.Options with { GrabScroll=false };
        Spread(); Stroke(fist); Stroke(fist,-.07);
        if (scrolls.Count!=3 || positions.Count!=initialPositions) throw new Exception("Disabled grab scroll");
        Stop();
    }
}
