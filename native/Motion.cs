using System;
using System.Windows;

namespace HoloDesk;

// The fingertip reaches all four edges inside the camera image. Leave more
// room below it for the rest of the hand. Speed only changes the curve.
readonly record struct CameraArea(int Margin, double Range)
{
    public Rect Bounds => new(Margin/100d, (Margin-2)/100d, (100-2*Margin)/100d, (88-2*Margin)/100d);
    static double Curve(double t,double gain)
    {
        if (t<=1e-8) return 0;
        if (t>=1-1e-8) return 1;
        double u=2*t-1;
        gain=Math.Clamp(gain,.5,1.35);
        // Preserve the center gain but taper the derivative to .55 at either edge.
        double q=u*u;
        return .5+.5*u*(gain+q*(1-gain+(1.225-gain)*(1-q)));
    }
    public Point Map(Point raw)
    {
        var b=Bounds;
        return new(Curve((raw.X-b.X)/b.Width,b.Width/Range),Curve((raw.Y-b.Y)/b.Height,b.Height/Range));
    }
    // Retain a small amount of travel beyond the guide for slow corrections.
    // The actual cursor stays inside its viewport.
    public Point Pointer(Point raw)
    {
        var b=Bounds;
        static double Extend(double t,double gain)
        {
            if (t<0) return Math.Max(-PointerMotion.Reserve,t);
            if (t>1) return Math.Min(1+PointerMotion.Reserve,t);
            return Curve(t,gain);
        }
        return new(Extend((raw.X-b.X)/b.Width,b.Width/Range),Extend((raw.Y-b.Y)/b.Height,b.Height/Range));
    }
    public Point Sample(Point target)
    {
        var b=Bounds;
        static double Inverse(double t,double gain)
        {
            double lo=0,hi=1;
            for(int i=0;i<24;i++) { double mid=(lo+hi)/2; if (Curve(mid,gain)<t) lo=mid; else hi=mid; }
            return (lo+hi)/2;
        }
        return new(b.Left+b.Width*Inverse(target.X,b.Width/Range),b.Top+b.Height*Inverse(target.Y,b.Height/Range));
    }
}

// Estimate the effective reach from a short median of palm sizes. No images or
// landmarks are persisted. Keep the coordinate space fixed throughout a drag.
sealed class Reach
{
    readonly double[] samples = new double[11];
    int count;
    double goal = .74;
    public double Range { get; private set; } = .74;
    public void Clear() { count = 0; Range = goal = .74; }
    public void Observe(Point[] hand, double aspect)
    {
        var size = Pinch.Palm(hand,aspect);
        if (size < .06 || size > .43) return;
        Range += Math.Clamp(goal-Range,-.002,.002);
        samples[count++] = size;
        if (count < samples.Length) return;
        Array.Sort(samples); count = 0;
        double target = Math.Clamp(.74 + (samples[5]-.18)*1.35,.54,.86);
        if (Math.Abs(target-goal) > .025) goal=target;
    }
    public Point Map(Point p) => new(.5+(p.X-.5)/Range,.5+(p.Y-.5)/Range);
}

// One horizontal stroke followed by a reversal. Require a neutral hand to rearm.
sealed class EscapeWave
{
    Point start, extreme;
    long since, previous, cooldown, neutral;
    bool active, latched;
    int direction;
    public bool Tracking => direction!=0 || latched;
    public bool Completed => latched;
    public void Reset() { active=latched=false; direction=0; neutral=0; }
    public bool Track(bool open,Point p,long now)
    {
        if (!open)
        {
            if (neutral==0) neutral=now;
            if (now-neutral>=150) Reset();
            return false;
        }
        neutral=0;
        if (latched || now<cooldown) return false;
        if (!active || now-previous>180 || now-since>850 || Math.Abs(p.Y-start.Y)>.105)
        {
            active=true; start=extreme=p; since=previous=now; direction=0;
            return false;
        }
        previous=now;
        if (direction==0)
        {
            if (Math.Abs(p.X-start.X)>=.105 && now-since>=65)
            {
                direction=Math.Sign(p.X-start.X); extreme=p;
            }
            return false;
        }
        if ((p.X-extreme.X)*direction>0) extreme=p;
        if ((extreme.X-p.X)*direction<.095 || now-since<160) return false;
        latched=true; cooldown=now+950;
        return true;
    }
}

enum MotionType { None, Fingers, Palm }
readonly record struct MotionEvent(int Wheel = 0, int Direction = 0, bool Consumed = false);
sealed class Motion
{
    MotionType type;
    Point start;
    long since, previous, cooldown;
    bool scrolling, latched;
    public static bool Joined(Point[] h, double aspect)
    {
        double D(int a, int b) => Pinch.Distance(h,a,b,aspect);
        var palm = Pinch.Palm(h,aspect);
        return palm > .05 && D(8,0)>1.14*D(6,0) && D(12,0)>1.14*D(10,0) &&
            D(16,0)<1.08*D(14,0) && D(20,0)<1.08*D(18,0) &&
            D(8,12)<.37*palm && D(4,8)>.48*palm;
    }
    public void Reset() { type = MotionType.None; scrolling = latched = false; }
    public MotionEvent Track(MotionType next, Point p, long now, bool allowScroll, bool allowSwipe)
    {
        if (next == MotionType.None) { Reset(); return default; }
        if (type != next || now-previous > 230)
        {
            Reset(); type=next; since=now; start=p;
        }
        previous=now;
        bool paired = type==MotionType.Fingers;
        if (latched || now<cooldown) return new(Consumed:true);
        var delta = p-start;
        double x=Math.Abs(delta.X), y=Math.Abs(delta.Y);
        if (!scrolling && allowSwipe && x>=.165 && x>2*y && now-since is >= 70 and <= 460)
        {
            latched=true; cooldown=now+650;
            return new(Direction:Math.Sign(delta.X),Consumed:true);
        }
        if (paired && allowScroll && now-since>=90 && (scrolling || y>1.5*x) && y>=.033)
        {
            scrolling=true;
            int steps = Math.Clamp((int)(delta.Y/.033),-3,3);
            start = new Point(p.X,Math.Abs(delta.Y)>.12 ? p.Y : start.Y+steps*.033);
            return new(Wheel:-steps,Consumed:true);
        }
        if (!scrolling && now-since>460) { start=p; since=now; }
        return new(Consumed:paired);
    }
    public static void Verify()
    {
        var hint=new Pinch();
        void CheckHint(double gap,long t,bool visible)
        {
            hint.CameraUpdate(new Point(500,300),gap,t,new Point(.5,.5),1,new CameraArea(22,.74),new Rect(0,0,1000,600));
            if (hint.ShowThumb!=visible) throw new Exception($"Thumb hint at {t}");
        }
        CheckHint(.8,0,false); CheckHint(.7,40,false); CheckHint(.68,80,false);
        CheckHint(.65,120,true); CheckHint(.67,160,true); CheckHint(.8,200,false);
        CheckHint(.61,250,true); CheckHint(.61,650,false);
        CheckHint(.59,700,false); CheckHint(.57,775,false); CheckHint(.54,850,true);
        CheckHint(.25,920,true); CheckHint(.39,1800,true); CheckHint(.56,1850,false);
        CheckHint(.3,1920,true); hint.Reset();
        if (hint.ShowThumb) throw new Exception("Thumb hint survived tracking loss");
        foreach (int sign in new[]{-1,1})
        {
            var wave=new EscapeWave();
            bool Swing(double dx,long t,bool open=true) => wave.Track(open,new Point(.5+sign*dx,.45),t);
            if (Swing(0,10) || Swing(.06,80) || Swing(.15,160) || Swing(.12,210) ||
                !Swing(.03,300) || Swing(.18,440) || Swing(0,600) || Swing(.18,1550) || Swing(0,1700))
                throw new Exception("Wave must send exactly one Escape");
            Swing(0,1800,false); Swing(0,2000,false);
            if (Swing(0,2100) || Swing(.16,2250) || !Swing(0,2400)) throw new Exception("Wave rearm");
            wave.Reset();
            if (Swing(0,4000) || Swing(.16,4150) || Swing(0,4500)) throw new Exception("Interrupted wave");
            var corner=new Pinch { SlowGain=1 };
            var near=new Point(sign<0 ? 6 : 994,596);
            var precise=new Pinch();
            precise.CameraUpdate(near,1,0,new Point(.5,.5),1,new CameraArea(22,.74),new Rect(0,0,1000,600));
            if (precise.LimitEdges(near,1000,600,true) || precise.Cursor!=near)
                throw new Exception("Precision target snapped to bottom corner");
            corner.Update(near,1,0);
            if (!corner.LimitEdges(near,1000,600,true) || corner.Cursor!=new Point(sign<0 ? 0 : 1000,600))
                throw new Exception("Bottom corner");
            if (corner.LimitEdges(new Point(500,540),1000,600,true)) throw new Exception("Corner stuck");
        }
        var click=new Pinch();
        var goal=new Point(860,28);
        Pinch.Transition Bend(double gap,int t,int pixels,double palmX=.5) =>
            click.CameraUpdate(goal+new Vector(-pixels,pixels),gap,t,new Point(palmX,.5),1,new CameraArea(22,.74),new Rect(0,0,1000,600));
        Bend(1,0,0); Bend(.9,40,25); Bend(.65,90,60); Bend(.4,140,90); Bend(.25,180,110);
        if (click.Anchor!=goal || Bend(.62,260,64)!=Pinch.Transition.Tap) throw new Exception("Click drift");
        Bend(.85,300,32);
        if (click.Cursor!=goal) throw new Exception("Click recoil");
        Bend(.9,330,85,.56);
        if (click.Cursor==goal) throw new Exception("Palm motion blocked");
        foreach (var margin in new[] {12,22,30})
        foreach (double range in new[] {.42,.74,.96})
        {
            var area=new CameraArea(margin,range);
            var rect=area.Bounds;
            if (area.Map(rect.TopLeft)!=new Point(0,0) || area.Map(rect.BottomRight)!=new Point(1,1)
                || area.Map(rect.TopRight)!=new Point(1,0) || area.Map(rect.BottomLeft)!=new Point(0,1))
                throw new Exception("Camera corners");
            var target = new Point(.36,.65);
            if ((area.Map(area.Sample(target))-target).Length>.00001) throw new Exception("Pointer response curve");
            var grab=new Pinch();
            var screen=new Rect(0,0,1920,1080);
            grab.CameraUpdate(new Point(960,540),1,10,rect.TopLeft,1,area,screen);
            grab.CameraUpdate(new Point(960,540),.1,100,rect.TopLeft,1,area,screen);
            grab.CameraUpdate(new Point(960,540),.1,450,rect.BottomRight,1,area,screen);
            if (grab.Cursor!=screen.BottomRight || !grab.Dragging) throw new Exception("Edge drag");
        }
        var edge=new Pinch { SlowGain=1 };
        edge.Update(new Point(500,300),1,0);
        bool Edge(double x,long t)
        {
            var tip=new Point(x,300);
            edge.Update(tip,1,t);
            return edge.LimitEdges(tip,1000,600,true);
        }
        if (!Edge(0,40) || !Edge(5,80) || edge.Cursor.X!=0 || Edge(20,120) || edge.Cursor.X==0)
            throw new Exception("Edge release");
        var m=new Motion();
        MotionEvent Send(MotionType kind,double x,double y,long time) => m.Track(kind,new Point(x,y),time,true,true);
        var pair=MotionType.Fingers;
        var palm=MotionType.Palm;
        var h = new Point[21];
        h[0]=new(.5,.7); h[9]=new(.5,.5); h[5]=new(.45,.5); h[17]=new(.58,.5);
        h[6]=h[10]=new(.5,.42); h[8]=new(.48,.30); h[12]=new(.52,.30); h[4]=new(.36,.52);
        h[14]=h[18]=new(.56,.43); h[16]=h[20]=new(.56,.58);
        if (!Joined(h,1.33)) throw new Exception("Joined fingers missing");
        h[12]=new(.61,.3);
        if (Joined(h,1.33)) throw new Exception("V interpreted as scroll");
        Send(pair,.4,.5,0);
        if (Send(pair,.41,.49,100).Wheel!=0 || Send(pair,.4,.42,160).Wheel<=0 ||
            Send(pair,.4,.54,240).Wheel>=0 || Send(pair,.7,.54,340).Direction!=0) throw new Exception("Scroll axis lock");
        m.Reset();
        Send(pair,.4,.4,400);
        if (Send(pair,.61,.41,580).Direction!=1 || Send(pair,.38,.41,720).Direction!=0) throw new Exception("Tab swipe");
        Send(palm,.65,.5,1450);
        if (Send(palm,.4,.51,1650).Direction!=-1) throw new Exception("Palm swipe");
        var reach=new Reach();
        h[9]=new(.5,.6); h[5]=new(.47,.6); h[17]=new(.53,.6);
        for(int i=0;i<90;i++) reach.Observe(h,1.33);
        if (reach.Range>=.70 || reach.Map(new Point(.5,.5)).X!=.5) throw new Exception("Reach calibration");
        var pinch=new Pinch();
        pinch.Update(new(100,100),1,0);
        pinch.Update(new(101,102),1,40);
        if (pinch.Cursor!=new Point(100,100)) throw new Exception("Jitter");
        pinch.Update(new(101,102),1,80); pinch.Update(new(101,102),1,120);
        if (pinch.Cursor.X<=100) throw new Exception("Fine movement ignored");
        pinch.Snap(new(130,100));
        pinch.Update(new(103,100),.15,160);
        if (pinch.Anchor.X!=130) throw new Exception("Snap not held");
        pinch.Update(new(130,100),1,220);
        pinch.Update(new(280,100),1,260);
        if (pinch.Cursor.X<245) throw new Exception("Snap stuck");
        pinch.Update(new(280,100),.15,310);
        pinch.Update(new(280,100),.15,1100);
        pinch.Update(new(312,100),.15,1150);
        if (pinch.Update(new(312,100),1,1200)!=Pinch.Transition.RightClick) throw new Exception("Right-click latch");
    }
}
