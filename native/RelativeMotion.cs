using System;
using System.Windows;

namespace HoloDesk;

// Cursor positions are logical screen units. Camera coordinates are used
// exclusively as differences, with equal gain on both physical axes.
readonly record struct Trackpad(Point Cursor, double Aspect, double Speed)
{
    public Vector Scale(Vector delta,Rect screen) =>
        new Vector(delta.X,delta.Y/Aspect)*(screen.Width*1.8*Speed);
    public static Point Clip(Point p,Rect screen) =>
        new(Math.Clamp(p.X,screen.Left,screen.Right),Math.Clamp(p.Y,screen.Top,screen.Bottom));
}

sealed class RelativeMotion
{
    Point previous, reference, position;
    Vector velocity;
    long stamp, settle;
    bool ready;

    public void Reset() => ready=false;
    public Point Move(Point tip,long now,Rect screen,Trackpad pad,double slow,bool steady)
    {
        long dt=now-stamp;
        var step=tip-previous;
        previous=tip; stamp=now;
        // Ignore reacquisition, a different hand, and the first finger extension
        // after a clutch. No queued motion is carried through a screen boundary.
        if (!ready || dt>200 || dt<0 || step.Length>.24)
        {
            ready=true;
            position=Trackpad.Clip(pad.Cursor,screen);
            reference=tip; velocity=default; settle=now+55;
            return position;
        }
        if (now<settle) { reference=tip; return position; }
        double ms=Math.Max(dt,8);
        var instant=new Vector(step.X,step.Y/pad.Aspect)*(1000/ms);
        velocity+=(instant-velocity)*(1-Math.Exp(-ms/55));
        double speed=Math.Min(instant.Length,velocity.Length);
        double u=Math.Clamp((speed-.09)/.74,0,1);
        double mix=u*u*(3-2*u);
        double gain=slow>=1 ? 1 : slow+(1.32-slow)*mix;
        var delta=tip-reference;
        double distance=new Vector(delta.X,delta.Y/pad.Aspect).Length;
        double radius=steady ? .0018*(1-mix) : 0;
        if (distance<=radius) return position;
        delta*=1-radius/distance;
        reference+=delta;
        position=Trackpad.Clip(position+pad.Scale(delta,screen)*gain,screen);
        return position;
    }

    public static void Verify()
    {
        var screen=new Rect(0,0,1920,1080);
        var area=new CameraArea(22,.74);
        Point palm=new(.5,.6);
        double Trace(double x,double hand,int dt)
        {
            var p=new Pinch();
            var start=new Point(x,540);
            void Step(double finger,int time,double gap=1) =>
                p.CameraUpdate(new Point(finger,.4),gap,time,palm,1,area,screen,
                    new Trackpad(p.Armed?p.Cursor:start,16d/9,1));
            Step(hand,0);
            if (p.Cursor!=start) throw new Exception("Relative acquisition");
            Step(hand,80);
            for(int i=1;i<=6;i++) Step(hand+i*.01,80+i*dt);
            var end=p.Cursor;
            int t=80+6*dt;
            Step(hand+.06,t+40);
            Step(hand+.08,t+80,.7); Step(hand+.12,t+120,.2);
            Step(hand+.08,t+200,.65); Step(hand+.06,t+380);
            if ((p.Cursor-end).Length>.001 || p.Anchor!=end) throw new Exception("Relative pinch shifted");
            Step(.01,t+700);
            if (p.Cursor!=end) throw new Exception("Relative reacquisition after stall");
            return end.X-x;
        }
        double slow=Trace(850,.42,125);
        if (slow<=0 || Trace(850,.42,12)<slow*2 ||
            Math.Abs(Trace(0,.03,125)-slow)>.001 || Math.Abs(Trace(1840,.90,125)-slow)>.001)
            throw new Exception("Relative speed depends on screen or camera position");
        var r=new RelativeMotion();
        var pad=new Trackpad(new Point(1919,1),1,1);
        Point Aim(double x,double y,int ms) => r.Move(new Point(x,y),ms,screen,pad,.25,true);
        Aim(.5,.5,0);
        if (Aim(.6,.4,80)!=screen.TopRight) throw new Exception("Relative edge reach");
        var back=Aim(.595,.405,155);
        if (back.X>=1920 || back.Y<=0 || (back-screen.TopRight).Length>8) throw new Exception("Relative edge reversal");
    }
}
