using System;
using System.Windows;

namespace HoloDesk;

// Integrate finger displacement, not distance to a moving absolute target.
// Stopping the finger stops the pointer even when the two positions differ.
sealed class PointerMotion
{
    public const double Reserve=.08;
    Point last, reference, position;
    Vector velocity;
    long stamp;
    bool ready;

    public void Reset() => ready=false;
    public void Start(Point tip, Point cursor, long now)
    {
        last=reference=tip;
        position=cursor;
        velocity=default;
        stamp=now;
        ready=true;
    }

    public Point Move(Point tip,long now,Rect screen,double slow,bool steady)
    {
        if (!ready || now<stamp)
        {
            Start(tip,tip,now);
            return tip;
        }
        // Normalize by display width and actual frame interval. Estimate velocity
        // as a vector so alternating small tremors do not build up acceleration.
        double dt=Math.Max(8,now-stamp);
        if (dt>240) velocity=default;
        double scale=screen.Width/1250;
        Vector instant=(tip-last)*(1000/(dt*scale));
        velocity+=(instant-velocity)*(1-Math.Exp(-dt/48));
        double speed=Math.Min(instant.Length,velocity.Length);
        // Slow both axes near a border, including movement along a toolbar.
        double edge=Math.Min(Math.Min(position.X-screen.Left,screen.Right-position.X)/screen.Width,
                             Math.Min(position.Y-screen.Top,screen.Bottom-position.Y)/screen.Height);
        double depth=Math.Clamp(1-edge/.14,0,1);
        depth=depth*depth*(3-2*depth);
        double u=Math.Clamp((speed-95-depth*75)/(565+depth*180),0,1);
        double blend=u*u*(3-2*u);
        stamp=now; last=tip;

        // Keep fractional corrections. A small noise radius follows the finger
        // only when it leaves the radius, without blocking sustained tiny moves.
        var delta=tip-reference;
        double noise=steady ? (1.5+.65*depth)*scale*(1-blend) : 0;
        if ((delta.X!=0 && (tip.X<=screen.Left-Reserve*screen.Width || tip.X>=screen.Right+Reserve*screen.Width)) ||
            (delta.Y!=0 && (tip.Y<=screen.Top-Reserve*screen.Height || tip.Y>=screen.Bottom+Reserve*screen.Height)))
            noise=0;
        if (delta.Length<=noise) return position;
        delta*=1-noise/delta.Length;
        reference+=delta;

        double Axis(double current,double shift,double raw,double min,double size)
        {
            if (shift==0) return current;
            // Leave room for fine corrections after a long approach. Do not
            // add a speed boost to a sweep that ends next to a border.
            double room=Reserve*size;
            double offset=current+shift-raw;
            double distance=Math.Min(raw-min,min+size-raw);
            double boost=Math.Clamp(distance/(size*.14),0,1);
            double gain=slow*(1-.28*depth)*(1-blend)+(1+.20*boost*boost)*blend;
            double change=shift*(gain-1);
            double travel=Math.Abs(shift);
            double sweep=Math.Clamp((travel*1000/(dt*scale)-80)/200,0,1);
            double adjusted=offset*(1-sweep*Math.Min(1,travel*2/room))+change;
            // Keep some travel in reserve even after a sustained slow sweep.
            // The limit opens toward the edge instead of collapsing there.
            double remaining=shift<0 ? raw-min : min+size-raw;
            double limit=room-.72*Math.Clamp(remaining,0,room*.66);
            double next=raw+(shift<0 ? Math.Min(adjusted,limit) : Math.Max(adjusted,-limit));
            // Releasing accumulated lag must never reverse a small correction.
            double progress=Math.Clamp((next-current)/shift,slow*.70,1.25);
            return Math.Clamp(current+shift*progress,min,min+size);
        }
        position=new(Axis(position.X,delta.X,tip.X,screen.Left,screen.Width),
                     Axis(position.Y,delta.Y,tip.Y,screen.Top,screen.Height));
        return position;
    }

    public static void Verify()
    {
        var screen=new Rect(0,0,1250,800);
        var area=new CameraArea(22,.74);
        var palm=new Point(.5,.5);
        foreach(double x in new[]{0d,625,1250})
        foreach(double y in new[]{0d,400,800})
        {
            if(x==625 && y==400) continue;
            var boundary=new Point(x,y);
            var inward=new Vector(Math.Sign(625-x),Math.Sign(400-y));
            var p=new Pinch();
            void AimEdge(Point point,long t)
            {
                p.CameraUpdate(point,1,t,palm,1,area,screen);
                p.LimitEdges(point,1250,800,true);
            }
            AimEdge(boundary,0);
            for(int j=1;j<=20;j++)
            {
                var before=p.Cursor;
                AimEdge(boundary+inward*j,j*33);
                if ((p.Cursor-before).Length>.5) throw new Exception("Edge release jumped");
            }
            if ((p.Cursor-boundary).Length is <2 or >6) throw new Exception("Edge micro movement");
            p.Reset();
            for(int j=0;j<=20;j++) AimEdge(boundary+inward*(22-j),1000+j*33);
            if ((p.Cursor-boundary-inward*22).Length>6) throw new Exception("Edge approach accelerated");
            if (x==625 || y==400)
            {
                p.Reset();
                var tangent=new Vector(inward.Y,-inward.X);
                for(int j=0;j<=20;j++) AimEdge(boundary+tangent*j,1700+j*33);
                if ((p.Cursor-boundary).Length is <2 or >4) throw new Exception("Along-edge sensitivity");
            }
            // A long slow sweep can still reach the last pixel inside camera margins.
            p.Reset();
            for(int j=0;j<=824;j++)
            {
                double f=j/700d;
                var raw=new Point(.5+(x/screen.Width-.5)*f,.5+(y/screen.Height-.5)*f);
                var mapped=area.Pointer(new Point(area.Bounds.Left+raw.X*area.Bounds.Width,
                                                  area.Bounds.Top+raw.Y*area.Bounds.Height));
                AimEdge(new Point(mapped.X*screen.Width,mapped.Y*screen.Height),2500+j*33);
            }
            if ((p.Cursor-boundary).Length>.49) throw new Exception($"Slow edge {boundary} unreachable from {p.Cursor}");
        }
        double Sweep(int ms,int frames,double gain=.25)
        {
            var p=new Pinch { SlowGain=gain };
            void Aim(double x,long t,double gap=1) =>
                p.CameraUpdate(new Point(x,400),gap,t,palm,1,area,screen);
            for (int i=0;i<=frames;i++) Aim(580+60d*i/frames,ms*i/frames);
            var end=p.Cursor;
            Aim(640,ms+36); Aim(640,ms+320);
            if (p.Cursor!=end) throw new Exception("Stationary cursor drift");
            Aim(655,ms+360,.84); Aim(707,ms+425,.23);
            if (p.Anchor!=end || !p.Held) throw new Exception("Precision click shifted");
            Aim(650,ms+500,.7); Aim(640,ms+700);
            if (p.Cursor!=end) throw new Exception("Precision click recoil");
            return end.X-580;
        }
        var slow=Sweep(1000,30);
        var fast=Sweep(60,2);
        if (slow is <13 or >19 || fast<60 || Math.Abs(Sweep(1000,60)-slow)>1 ||
            Math.Abs(Sweep(1000,15)-slow)>1 || Sweep(1000,30,.15)>=slow ||
            Sweep(1000,30,.45)<=slow)
            throw new Exception($"Pointer response slow={slow}, fast={fast}");
        var m=new PointerMotion();
        var center=new Point(625,400);
        m.Start(center,center,0);
        for(int i=1;i<=10;i++)
            if (m.Move(new Point(625+i%2,400),i*33,screen,.25,true)!=center)
                throw new Exception("Stationary jitter");
        if (m.Move(new Point(631,400),400,screen,.25,true).X<=626)
            throw new Exception("Subpixel corrections lost");
        long now=400;
        foreach(var corner in new[]{screen.TopLeft,screen.TopRight,screen.BottomRight,screen.BottomLeft})
            if (m.Move(corner,now+=70,screen,.25,true)!=corner)
                throw new Exception("Adaptive edge reach");
        m.Reset();
        if(m.Move(center,now+60,screen,.25,true)!=center) throw new Exception("Reacquisition moved cursor");
    }
}
