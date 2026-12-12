using System;
using System.Windows;

namespace HoloDesk;

enum PalmPose { Other, Fist, Flat, Spread }

sealed class AirGestures
{
    double span;

    public static PalmPose Pose(Point[] h, double aspect)
    {
        double D(int a, int b)
        {
            var v = h[a]-h[b];
            return new Vector(v.X*aspect,v.Y).Length;
        }
        var width = D(5,17);
        if (width < .015 || D(0,9) < .025) return PalmPose.Other;
        int extended = 0, folded = 0;
        for (int i = 8; i <= 20; i += 4)
        {
            if (D(i,0) > D(i-2,0)*1.12) extended++;
            if (D(i,0) < D(i-2,0)*1.02) folded++;
        }
        if (folded == 4) return PalmPose.Fist;
        if (extended != 4 || D(4,8) < .55*D(0,9)) return PalmPose.Other;
        // Compare the outer fingers with their knuckles, so a flat palm is a clutch.
        return D(8,20) > 1.22*width && D(8,12)+D(12,16)+D(16,20) > 1.28*width
            ? PalmPose.Spread : PalmPose.Flat;
    }

    public bool Zooming => span > 0;
    public double Zoom(double distance)
    {
        if (distance <= 0) { span = 0; return 1; }
        distance = Math.Max(.07,distance);
        if (span == 0) { span = distance; return 1; }
        var factor = distance/span;
        if (Math.Abs(factor-1) < .012) return 1;
        span = distance;
        return Math.Clamp(factor,.65,1.55);
    }
    public void Reset() { span = 0; }
}
