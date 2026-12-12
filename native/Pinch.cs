using System;
using System.Linq;
using System.Windows;
using System.Runtime.InteropServices;
using System.Text;
namespace HoloDesk;

// Distances use logical pixels. Freeze the point just before the fingers meet.
sealed class Pinch
{
    public bool Held { get; private set; }
    public bool Dragging { get; private set; }
    public Point Cursor { get; private set; }
    public Point Anchor { get; private set; }
    public double Close { get; set; } = .30;
    public double Open { get; set; } = .55;
    public bool Armed { get; private set; }
    public static double Distance(Point[] hand, int i, int j, double aspect)
    {
        var v = hand[i] - hand[j];
        return new Vector(v.X * aspect, v.Y).Length;
    }
    public static double Palm(Point[] h, double aspect) => Math.Max(.01,Math.Max(Distance(h,0,9,aspect),Distance(h,5,17,aspect)));
    public static double Gap(Point[] h, double aspect) => Distance(h,4,8,aspect)/Palm(h,aspect);
    public bool Stabilize { get; set; } = true;
    public double SlowGain { get; set; } = .25;
    readonly PointerMotion pointer = new();
    readonly RelativeMotion relative = new();
    Point filtered;
    int edgeX,edgeY;
    bool closing;
    bool thumbHint;
    double hintGap;
    long hintTime;
    public bool ShowThumb => Held || thumbHint;
    // Visual feedback only. Never change the click thresholds or pointer lock.
    void ObserveThumb(double gap,long now)
    {
        if (!Armed || Held || now-hintTime>360)
        {
            thumbHint=false;
            hintGap=gap; hintTime=now;
            return;
        }
        if (thumbHint)
        {
            if (gap>hintGap+.065)
            {
                thumbHint=false;
                hintGap=gap; hintTime=now;
            }
            else if (gap<hintGap-.015) { hintGap=gap; hintTime=now; }
            return;
        }
        if (gap>=hintGap) { hintGap=gap; hintTime=now; }
        else if (gap<=Open+.12 && hintGap-gap>=.055)
        {
            thumbHint=true;
            hintGap=gap; hintTime=now;
        }
    }
    long closingAt, peakAt, recoverUntil;
    double peakGap;
    Point peakPalm, releasePalm;
    public bool Locked { get; private set; }
    public bool LimitEdges(Point tip,double maxX,double maxY,bool open)
    {
        if (Held || Locked || !open) return false;
        // Adaptive motion already clamps the displayed point. Latching the
        // raw fingertip again would discard fine adjustments and jump on exit.
        if (SlowGain<1)
            return Cursor.X<=0 || Cursor.X>=maxX || Cursor.Y<=0 || Cursor.Y>=maxY;
        // The wrist is most likely to leave the image near the bottom corners.
        // Capture only the final sliver, and release each axis independently.
        if (tip.Y>=maxY*.992 && (tip.X<=maxX*.007 || tip.X>=maxX*.993))
        {
            edgeX=tip.X<maxX/2 ? -1 : 1;
            edgeY=1;
        }
        static int Limit(int side,double value,double max)
        {
            if (value<=0 || side==-1 && value<=max*.012) return -1;
            if (value>=max || side==1 && value>=max*.988) return 1;
            return 0;
        }
        edgeX=Limit(edgeX,tip.X,maxX); edgeY=Limit(edgeY,tip.Y,maxY);
        if (edgeX==0 && edgeY==0) return false;
        filtered=Cursor=new Point(edgeX==0 ? Cursor.X : edgeX<0 ? 0 : maxX,
            edgeY==0 ? Cursor.Y : edgeY<0 ? 0 : maxY);
        return true;
    }
    public void Snap(Point target) { if (!Held) Cursor = target; }
    Point origin;
    Vector palmOffset;
    public Transition CameraUpdate(Point tip,double gap,long now,Point palm,double scale,CameraArea area,Rect screen,Trackpad? pad=null,bool dragLesson=false)
    {
        ObserveThumb(gap,now);
        Locked=false;
        if (Armed && !Held && gap>Close)
        {
            // Finger flexion starts while the gap still exceeds the open threshold.
            // Freeze the last displayed point only while the palm stays put.
            double travel=(palm-peakPalm).Length;
            if (closing && (travel>.022 || gap>=peakGap-.025 || now-closingAt>380))
            {
                closing=false;
                peakGap=0;
            }
            if (!closing)
            {
                if (gap>=peakGap || travel>.014 || now-peakAt>180)
                {
                    peakPalm=palm; peakGap=gap; peakAt=now;
                }
                else if (peakGap-gap>=.065)
                {
                    closing=true; closingAt=now;
                }
            }
            bool resting=recoverUntil!=0 && (palm-releasePalm).Length<.014;
            if (closing || (now<recoverUntil && resting))
            {
                relative.Reset();
                Locked=true;
                return Transition.None;
            }
            if (pad==null && resting && gap>=Open) pointer.Start(tip,Cursor,now);
            recoverUntil=0;
        }
        // Move the locked target by the raw palm delta, then use the same
        // response curve as pointing. Never clamp the palm itself.
        var wasHeld=Held;
        Point drag=Cursor;
        if (wasHeld && pad is { } dragPad)
        {
            drag=Trackpad.Clip((Dragging ? Cursor : Anchor)+dragPad.Scale(palm-dragPalm,screen),screen);
        }
        else if (wasHeld)
        {
            var mapped=area.Map(palm+palmOffset);
            drag=new(screen.X+mapped.X*screen.Width,screen.Y+mapped.Y*screen.Height);
        }
        if (pad is { } track)
        {
            if (!wasHeld && gap>=Open) tip=relative.Move(tip,now,screen,track,SlowGain,Stabilize);
            else { relative.Reset(); tip=track.Cursor; }
        }
        var change=Update(tip,gap,now,drag,scale,screen,pad!=null,dragLesson);
        if (!wasHeld && !Held && peakGap==0 && Armed)
        {
            peakGap=gap; peakPalm=palm; peakAt=now;
        }
        if (Held) { closing=false; peakGap=0; recoverUntil=0; }
        if (wasHeld && !Held && !Dragging)
        {
            releasePalm=palm;
            recoverUntil=now+135;
            peakGap=gap; peakPalm=palm; peakAt=now;
        }
        if (pad!=null && ((!wasHeld && Held) || Dragging)) dragPalm=palm;
        if (pad==null && !wasHeld && Held)
            palmOffset=area.Sample(new Point((Anchor.X-screen.X)/screen.Width,(Anchor.Y-screen.Y)/screen.Height))-palm;
        if (Dragging)
            Cursor=new Point(drag.X<=screen.Left || drag.X>=screen.Right ? drag.X : Cursor.X,
                drag.Y<=screen.Top || drag.Y>=screen.Bottom ? drag.Y : Cursor.Y);
        return change;
    }
    bool moved, rightReady;
    Point dragPalm;
    long began, lastOpen;
    Vector micro;
    int steadyFrames;
    public int RightDelay { get; set; } = 700;
    public double HoldProgress(long now) => Held && !Dragging && !moved ? Math.Clamp((now-began)/(double)RightDelay,0,1) : 0;
    public enum Transition { None, Tap, RightClick, BeginDrag, Move, Drop, Cancel }
    public Transition Reset()
    {
        var dragging = Dragging;
        Held = Dragging = Armed = false;
        closing=Locked=thumbHint=false; peakGap=0; recoverUntil=0;
        pointer.Reset();
        relative.Reset();
        steadyFrames=edgeX=edgeY=0; micro=default;
        return dragging ? Transition.Cancel : Transition.None;
    }
    public Transition Update(Point tip, double gap, long now, Point? palm = null, double scale = 1, Rect? screen = null,bool integrated=false,bool dragLesson=false)
    {
        if (!Armed)
        {
            filtered = Cursor = screen is { } viewport
                ? new Point(Math.Clamp(tip.X,viewport.Left,viewport.Right),Math.Clamp(tip.Y,viewport.Top,viewport.Bottom))
                : tip;
            Armed = gap >= Open; lastOpen=now;
            pointer.Start(tip,Cursor,now);
            return Transition.None;
        }
        if (!Held)
        {
            if (gap <= Close)
            {
                Held = true; moved = rightReady = false; Anchor = Cursor; origin = palm ?? tip; began = now; steadyFrames=0;
                // Step four is a sandbox. Waiting to read its prompt must not
                // latch a right click or prevent a short stroke from starting.
                if (dragLesson) { Dragging=true; return Transition.BeginDrag; }
            }
            else if (gap >= Open || now-lastOpen>140)
            {
                if (gap >= Open) lastOpen=now;
                if (integrated) { filtered=Cursor=tip; return Transition.None; }
                if (screen is { } bounds && SlowGain<1)
                {
                    filtered=Cursor=pointer.Move(tip,now,bounds,SlowGain,Stabilize);
                    return Transition.None;
                }
                var delta = tip - filtered;
                var distance = delta.Length / scale;
                // Reject a single noisy sample but allow sustained one-pixel corrections.
                steadyFrames = Vector.Multiply(delta,micro)>0 ? steadyFrames+1 : 1;
                micro=delta;
                if (!Stabilize) filtered = tip;
                else if (distance > 2.5 || steadyFrames>=3) filtered += delta * Math.Clamp(.13+distance*.009,.16,.86);
                Cursor = filtered;
            }
            return Transition.None;
        }
        if (gap >= Open)
        {
            Held = false; filtered = Cursor; lastOpen=now;
            if (Dragging)
            {
                if (dragLesson) filtered=Cursor=Anchor+((palm??tip)-origin);
                Dragging = false;
                return Transition.Drop;
            }
            if (moved || now-began < 25) return Transition.None;
            return now-began >= RightDelay ? Transition.RightClick : Transition.Tap;
        }
        var motion = (palm ?? tip) - origin;
        if (rightReady) return Transition.None;
        moved |= motion.Length > 35 * scale;
        if (!Dragging && now - began >= 165 && motion.Length >= 21 * scale)
        {
            Dragging = true; Cursor = Anchor + motion;
            return Transition.BeginDrag;
        }
        if (Dragging)
        {
            var delta = Anchor + motion - Cursor;
            if (integrated || dragLesson) Cursor=Anchor+motion;
            else if (!Stabilize || delta.Length > 2*scale) Cursor += delta * (Stabilize ? .72 : 1);
            return Transition.Move;
        }
        if (!moved && now-began>=RightDelay) rightReady=true;
        return Transition.None;
    }
}
sealed class DesktopInput
{
    [StructLayout(LayoutKind.Sequential)] struct XY { public int x, y; }
    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint type, padding; public int dx, dy; public uint data, flags, time; public nuint extra;
    }
    [DllImport("user32")] static extern uint SendInput(uint n, Input[] inputs, int size);
    [DllImport("user32")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32")] static extern bool GetCursorPos(out XY p);
    Point simulatedCursor;
    public Point? Current()
    {
        if (Simulated) return simulatedCursor;
        return GetCursorPos(out var p) ? new Point(p.x,p.y) : null;
    }
    [DllImport("user32")] static extern nint WindowFromPoint(XY p);
    [DllImport("user32")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] public static extern uint GetDoubleClickTime();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(nint hwnd, StringBuilder name, int capacity);
    static bool Mouse(params uint[] flags)
    {
        var inputs = Array.ConvertAll(flags, f => new Input { flags = f });
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) == inputs.Length;
    }
    static bool IconView(XY p)
    {
        var name = new StringBuilder(80);
        GetClassName(WindowFromPoint(p), name, name.Capacity);
        return name.ToString() == "SysListView32";
    }
    static XY Pixel(Point p) => new() { x = (int)Math.Round(p.X), y = (int)Math.Round(p.Y) };
    static bool Go(Point p) { var pt = Pixel(p); return SetCursorPos(pt.x, pt.y); }
    public static bool DesktopAt(Point p) => IconView(Pixel(p));
    static bool Busy() => new[] { 1, 2, 16, 17, 18, 91, 92 }.Any(key => (GetAsyncKeyState(key)&0x8000)!=0);
    public void Wheel(Point target, int lines)
    {
        if (Simulated || down || Busy() || !Go(target)) return;
        ScrollHere(lines*120);
    }
    public void ScrollHere(int units)
    {
        if (Simulated) { simulateScroll?.Invoke(units); return; }
        if (down || Busy() || units==0) return;
        SendInput(1,[new Input { flags = 0x800, data = unchecked((uint)units) }],Marshal.SizeOf<Input>());
    }
    [DllImport("user32")] static extern nint GetForegroundWindow();
    public void Escape(nint target)
    {
        if (Simulated || down || target==0 || Busy() || GetForegroundWindow()!=target) return;
        Input up=new() { type=1, dx=27, dy=2 };
        if (SendInput(2,[new Input { type=1, dx=27 },up],Marshal.SizeOf<Input>())==1)
            SendInput(1,[up],Marshal.SizeOf<Input>());
    }
    public static nint Foreground => GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    public void Cycle(bool tabs, int direction)
    {
        if (down || Busy()) return;
        var foreground = GetForegroundWindow();
        GetWindowThreadProcessId(foreground,out int pid);
        if (pid == Environment.ProcessId || pid == 0) return;
        if (tabs)
        {
            try
            {
                using var proc = System.Diagnostics.Process.GetProcessById(pid);
                if (proc.ProcessName.ToLowerInvariant() is not ("chrome" or "msedge" or "firefox" or "brave" or "opera" or "vivaldi")) return;
            }
            catch (Exception) { return; }
        }
        // KEYBDINPUT overlays the mouse structure in the x64 INPUT union.
        static Input Key(int key,bool up=false) => new() { type=1, dx=key, dy=up ? 2 : 0 };
        int modifier = tabs ? 17 : 18;
        Input[] keys = direction>0 ? [Key(modifier),Key(9),Key(9,true),Key(modifier,true)] :
            [Key(modifier),Key(16),Key(9),Key(9,true),Key(16,true),Key(modifier,true)];
        if (GetForegroundWindow()!=foreground) return;
        var sent=SendInput((uint)keys.Length,keys,Marshal.SizeOf<Input>());
        if (sent>0 && sent<keys.Length)
            SendInput(3,[Key(9,true),Key(16,true),Key(modifier,true)],Marshal.SizeOf<Input>());
    }
    bool down, desktopDrag;
    readonly Action<Point,uint[]>? simulate;
    public bool Simulated => simulate != null;
    readonly Action<int>? simulateScroll;
    public DesktopInput(Action<Point,uint[]>? simulate = null, Action<int>? simulateScroll = null)
    {
        this.simulate=simulate;
        this.simulateScroll=simulateScroll;
    }
    bool Occupied => simulate==null && ((GetAsyncKeyState(1)|GetAsyncKeyState(2)) & 0x8000)!=0;
    bool Send(Point p, params uint[] flags)
    {
        if (simulate!=null) { simulatedCursor=new Point(Math.Round(p.X),Math.Round(p.Y)); simulate(simulatedCursor,flags); return true; }
        if (!Go(p)) return false;
        if (flags.Length==0 || Mouse(flags)) return true;
        if (flags.Length==2) Mouse(flags[1]);
        return false;
    }
    Point anchor, previous;
    long lastTap = -10000;
    public Point Follow(Point p, long now,bool relative=false)
    {
        if (now-lastTap <= GetDoubleClickTime() && (p-previous).Length <= (relative ? 3 : 12)) p=previous;
        else lastTap=-10000;
        if (relative && Current() is Point live && Math.Round(p.X)==live.X && Math.Round(p.Y)==live.Y) return p;
        if (!down && !Occupied) Send(p);
        return p;
    }
    public bool Click(Point p, long now, bool right)
    {
        if (down || Occupied) return false;
        bool second = !right && now-lastTap <= GetDoubleClickTime() && (p-previous).Length <= 12;
        if (second) p=previous;
        bool sent=right ? Send(p,8,16) : Send(p,2,4);
        lastTap=sent && !right && !second ? now : -10000;
        previous=p;
        return sent;
    }
    public void Begin(Point p)
    {
        lastTap = -10000;
        if (down || Occupied) return;
        anchor = p; desktopDrag = simulate==null && IconView(Pixel(p));
        down = Send(p,2);
    }
    public void Move(Point p) { if (down) Send(p); }
    public void End(bool cancel)
    {
        if (cancel) lastTap = -10000;
        if (!down) return;
        if (cancel && desktopDrag) Go(anchor);
        if (simulate!=null) simulate(anchor,[4]); else Mouse(4);
        down = false;
    }
}
