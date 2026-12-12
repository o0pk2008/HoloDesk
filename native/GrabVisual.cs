using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace HoloDesk;

sealed partial class HandOverlay
{
    static readonly DependencyProperty FoldProperty=DependencyProperty.Register(
        "Fold",typeof(double),typeof(HandOverlay),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Brush ink=new SolidColorBrush(Color.FromArgb(236,8,24,40));
    static readonly Brush mint=new SolidColorBrush(Color.FromRgb(112,255,230));
    static readonly Brush amber=new SolidColorBrush(Color.FromRgb(255,208,94));
    static readonly Geometry fist=Geometry.Parse(
        "M-13,-3 L-13,-8 Q-13,-12 -10,-12 Q-7,-12 -7,-9 L-7,-12 Q-7,-16 -3,-16 Q0,-16 0,-12 " +
        "Q1,-15 4,-14 Q7,-14 7,-10 L7,-8 Q8,-11 11,-10 Q14,-10 14,-6 L14,2 " +
        "Q14,7 9,12 L9,15 L-7,15 L-7,12 Q-15,8 -16,1 Q-17,-2 -13,-3 Z");
    static readonly Geometry fingers=Geometry.Parse("M-7,-10 L-7,-4 M0,-12 L0,-5 M7,-9 L7,-2 M-7,11 L9,11");
    static readonly Geometry thumb=Geometry.Parse("M-15,0 Q-14,-4 -10,-4 L0,-4 Q4,-4 3,0 Q3,2 -2,2 L-6,2 Q-2,3 -2,7");
    readonly Vector[] spreadOffsets=new Vector[5];
    bool showGrab, closed;
    Point grabCenter, basePoint, basePalm;

    void EndGrab()
    {
        if (!showGrab) return;
        showGrab=closed=false;
        BeginAnimation(FoldProperty,null);
        SetValue(FoldProperty,0d);
    }

    // Preserve the last open finger layout during flexion. Folded tips are
    // often occluded, so they cannot be reliable animation starting points.
    static void MeasureSpread(Vector[] offsets,Point[] hand,Point palm,double aspect,bool first)
    {
        double radius=.01;
        for(int i=0;i<5;i++) radius=Math.Max(radius,Pinch.Distance(hand,4+i*4,9,aspect));
        for(int i=0;i<5;i++)
        {
            var v=hand[4+4*i]-palm;
            var target=new Vector(v.X*aspect,v.Y)*(88/radius);
            if (target.Length>92) target*=92/target.Length;
            offsets[i]=first ? target : offsets[i]+.48*(target-offsets[i]);
        }
    }

    public void PaintGrab(Point[] hand,Point palm,Point pointer,double aspect,int mode,bool spread,bool held)
    {
        if (mode==2) { EndGrab(); Hide(); return; }
        var first=!showGrab || !IsVisible || display!=mode;
        if (first && !spread) { Hide(); return; }
        if (first)
        {
            EndGrab();
            basePalm=palm;
            basePoint=mode==1 ? new Point(Width-137,SystemParameters.WorkArea.Bottom-108) :
                new Point(Math.Clamp(pointer.X,102,Width-102),Math.Clamp(pointer.Y,102,Height-102));
            grabCenter=basePoint;
        }
        message=null; display=mode; showGrab=true;
        if (spread) MeasureSpread(spreadOffsets,hand,palm,aspect,first);
        var shift=palm-basePalm;
        var target=mode==1
            ? basePoint+new Vector(Math.Clamp(shift.X*160,-50,50),Math.Clamp(shift.Y*130,-25,25))
            : new Point(Math.Clamp(basePoint.X+shift.X*Width,98,Width-98),
                        Math.Clamp(basePoint.Y+shift.Y*Height*1.5,98,Height-98));
        grabCenter+=(target-grabCenter)*.52;
        if (held!=closed)
        {
            closed=held;
            var animation=new DoubleAnimation((double)GetValue(FoldProperty),held?1:0,
                TimeSpan.FromMilliseconds(held?200:160)) {
                EasingFunction=new CubicEase { EasingMode=EasingMode.EaseInOut }
            };
            BeginAnimation(FoldProperty,animation);
        }
        if (!IsVisible) Show();
        InvalidateVisual();
    }

    internal static void PreviewGrab(string folder,bool frames)
    {
        var sample=new Point[21];
        sample[4]=new(.314,.56); sample[8]=new(.423,.333);
        sample[12]=new(.5,.29); sample[16]=new(.571,.332); sample[20]=new(.635,.412);
        sample[9]=new(.5,.56);
        var tips=new Vector[5];
        MeasureSpread(tips,sample,sample[9],1.33,true);
        var easing=new CubicEase { EasingMode=EasingMode.EaseInOut };
        for(int i=-1;i<(frames?90:0);i++)
        {
            int width=i<0?840:420;
            var visual=new DrawingVisual();
            using (var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(8,30,50),Color.FromRgb(30,31,68),25),null,new Rect(0,0,width,300));
                if (i<0)
                {
                    for(int j=0;j<3;j++)
                        DrawGrab(dc,new Point(140+j*280,176),tips,j*.5,1.4);
                }
                else
                {
                    double Ramp(int start,int length) => easing.Ease(Math.Clamp((i-start)/(double)length,0,1));
                    double fold=Ramp(18,6)-Ramp(68,5);
                    double shift=-80*Ramp(28,15)+100*Ramp(47,17)-20*Ramp(73,13);
                    DrawGrab(dc,new Point(210,170+shift),tips,fold,1.35);
                }
            }
            var bitmap=new RenderTargetBitmap(width,300,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file=File.Create(Path.Combine(folder,i<0?"grab.png":$"grab-{i:D2}.png"));
            png.Save(file);
        }
    }

    static void DrawGrab(DrawingContext dc,Point center,Vector[] offsets,double fold,double scale)
    {
        dc.PushTransform(new TranslateTransform(center.X,center.Y));
        dc.PushTransform(new ScaleTransform(scale,scale));
        if (fold<1)
        {
            dc.PushOpacity(Math.Clamp((1-fold)*3,0,1));
            for(int i=0;i<5;i++)
                Dot(dc,new Point() + offsets[i]*(1-fold),i==0?amber:mint,6-3*fold);
            dc.Pop();
        }
        if (fold>.5)
        {
            double a=(fold-.5)*2;
            dc.PushOpacity(a);
            dc.PushTransform(new ScaleTransform(.6+.4*a,.6+.4*a));
            dc.DrawEllipse(ink,new Pen(mint,1.6),new Point(),24,24);
            var outline=new Pen(mint,1.9){LineJoin=PenLineJoin.Round};
            dc.DrawGeometry(null,outline,fist);
            dc.DrawGeometry(null,outline,fingers);
            dc.DrawGeometry(null,new Pen(amber,2.3){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},thumb);
            foreach (var side in new[]{-1,1})
            {
                var peak=new Point(0,side*36);
                foreach(var pen in new[]{new Pen(ink,5),new Pen(mint,2)})
                {
                    dc.DrawLine(pen,new Point(-6,side*31),peak);
                    dc.DrawLine(pen,peak,new Point(6,side*31));
                }
            }
            dc.Pop(); dc.Pop();
        }
        dc.Pop(); dc.Pop();
    }
}
