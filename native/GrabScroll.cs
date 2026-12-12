using System;
using System.Windows;

namespace HoloDesk;

// A deliberate spread arms one stroke. The palm, not the curling fingers,
// sets the origin once the fist closes. Never carry momentum across strokes.
sealed class GrabScroll
{
    enum Phase { Idle, Opening, Ready, Holding, Moving, Releasing }
    Phase phase;
    bool confirmed;
    public bool Gripped => phase is Phase.Holding or Phase.Moving;
    public bool Active => phase!=Phase.Idle;
    long started, lastSpread, previous;
    Point origin, prior;
    double anchor;

    public void Reset() => phase=Phase.Idle;

    public bool Track(PalmPose pose, Point palm, long now, out int wheel)
    {
        wheel=0;
        if (now-previous>240 || (palm-prior).Length>.16) Reset();
        previous=now; prior=palm;
        if (pose==PalmPose.Spread)
        {
            if (phase is not (Phase.Opening or Phase.Ready))
            {
                started=now;
                phase=Phase.Opening;
                confirmed=false;
            }
            else confirmed=true;
            if (now-started>=90) phase=Phase.Ready;
            lastSpread=now;
            return true;
        }
        if (phase==Phase.Releasing)
        {
            if (now-started<=160) return true;
            Reset(); return false;
        }
        if (phase==Phase.Opening && confirmed && now-started>=90) phase=Phase.Ready;
        if (phase==Phase.Opening && now-lastSpread<=90) return true;
        if (phase==Phase.Ready && now-lastSpread<=340)
        {
            // Swallow intermediate poses so curled fingers cannot click.
            if (pose==PalmPose.Fist)
            {
                phase=Phase.Holding;
                origin=palm;
                anchor=palm.Y;
            }
            return true;
        }
        if (phase is not (Phase.Holding or Phase.Moving))
        {
            Reset();
            return false;
        }
        if (pose!=PalmPose.Fist)
        {
            phase=Phase.Releasing; started=now;
            return true;
        }
        if (phase==Phase.Holding)
        {
            var delta=palm-origin;
            if (Math.Abs(delta.Y)<.016 || Math.Abs(delta.Y)<Math.Abs(delta.X)) return true;
            phase=Phase.Moving;
        }
        // Quarter-detents retain slow movement. Negative Windows wheel input
        // moves the document up, matching an upward pull in camera space.
        const double step=.008;
        int ticks=(int)((palm.Y-anchor)/step);
        if (ticks!=0)
        {
            anchor+=ticks*step;
            wheel=30*Math.Clamp(ticks,-12,12);
        }
        return true;
    }
}
