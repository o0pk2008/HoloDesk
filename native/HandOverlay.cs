using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;
namespace HoloDesk;

// No focus or hit testing. A real Windows button remains clickable below the trace.
sealed partial class HandOverlay : Window
{
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern nint GetStyle(nint h, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] static extern nint SetStyle(nint h, int index, nint value);
    static readonly Brush[] colors = [new SolidColorBrush(Color.FromRgb(91, 247, 224)), new SolidColorBrush(Color.FromRgb(188, 154, 255))];
    static readonly Brush shade = new SolidColorBrush(Color.FromArgb(185, 8, 18, 34));
    Point[][] handsToDraw = [];
    PalmPose[]? shapes;
    Point cursor; bool pinch, showThumb; int display;
    string? message;
    public CameraArea Area { get; set; } = new(22,.74);
    public double Progress { get; set; }
    public string? Feedback { get; set; }
    public void ShowPause(bool waking)
    {
        EndGrab();
        string text = waking ? "双手移出画面即可恢复" : "已暂停  ·  摄像头开启中  ·  双拳保持 1.2 秒恢复";
        if (message == text && IsVisible) return;
        message = text;
        handsToDraw = [];
        if (!IsVisible) Show();
        InvalidateVisual();
    }
    public HandOverlay()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; ResizeMode = ResizeMode.NoResize;
        ShowActivated = false; ShowInTaskbar = false; Topmost = true; Background = Brushes.Transparent; IsHitTestVisible = false;
        Left = Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = SystemParameters.PrimaryScreenHeight;
        var h = new WindowInteropHelper(this).EnsureHandle();
        SetStyle(h, -20, GetStyle(h, -20) | 0x080000a0);
    }
    bool systemPointer;
    public void Paint(Point[][] hands, Point tip, bool held, int mode, PalmPose[]? poses = null, bool systemMouse = false, bool approaching = false)
    {
        EndGrab();
        systemPointer = systemMouse && mode==2;
        if (systemPointer && !held && string.IsNullOrEmpty(Feedback)) { if (IsVisible) Hide(); return; }
        message = null;
        showThumb = held || approaching;
        shapes = poses;
        handsToDraw = hands; cursor = tip; pinch = held; display = mode;
        if (!IsVisible) Show();
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (message != null)
        {
            var label = new FormattedText(message,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface("Microsoft YaHei UI"),15,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var x = (Width-label.Width)/2;
            dc.DrawRoundedRectangle(shade,new Pen(colors[0],1),new Rect(x-19,14,label.Width+38,44),22,22);
            dc.DrawText(label,new Point(x,36-label.Height/2));
            return;
        }
        var small = display == 1;
        var area = small ? new Rect(Width - 254, SystemParameters.WorkArea.Bottom - 196, 234, 176) : new Rect(0, 0, Width, Height);
        if (small) dc.DrawRoundedRectangle(shade, new Pen(colors[0], 1), area, 16, 16);
        if (showGrab)
        {
            DrawGrab(dc,grabCenter,spreadOffsets,(double)GetValue(FoldProperty),small ? .60 : 1);
            return;
        }
        if (display == 2 && !systemPointer && handsToDraw.Length==1 && shapes?[0]!=PalmPose.Fist)
            Dot(dc,cursor,colors[0],6);
        for (int k=0; display!=2 && k<handsToDraw.Length; k++)
        {
            if (shapes?[k]==PalmPose.Fist) continue;
            var h=handsToDraw[k];
            var tip=Area.Map(h[8]);
            var index=small ? new Point(area.Left+h[8].X*area.Width,area.Top+h[8].Y*area.Height)
                : handsToDraw.Length==1 ? cursor : new Point(tip.X*Width,tip.Y*Height);
            Tips(dc,h,index,small ? area.Width : Width/Area.Range,small ? area.Height : Height/Area.Range,pinch,showThumb,small);
        }
        if (pinch && handsToDraw.Length==1) HoldRing(dc,cursor,Progress);
        if (display!=0 && !string.IsNullOrEmpty(Feedback))
        {
            var text = new FormattedText(Feedback,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface("Microsoft YaHei UI"),14,colors[0],VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var pos = new Point(Math.Clamp(cursor.X+24,14,Width-text.Width-18),Math.Clamp(cursor.Y+22,12,Height-50));
            dc.DrawRoundedRectangle(shade,null,new Rect(pos.X-11,pos.Y-6,text.Width+22,text.Height+12),13,13);
            dc.DrawText(text,pos);
        }
    }
    public static void HoldRing(DrawingContext dc,Point center,double progress)
    {
        if (progress<=0) return;
        var pen = new Pen(Brushes.Gold,3);
        if (progress>=1) { dc.DrawEllipse(null,pen,center,24,24); return; }
        var arc = new StreamGeometry();
        using (var g=arc.Open())
        {
            var a=Math.Tau*progress;
            g.BeginFigure(center+new Vector(0,-24),false,false);
            g.ArcTo(center+new Vector(Math.Sin(a)*24,-Math.Cos(a)*24),new Size(24,24),0,progress>.5,SweepDirection.Clockwise,true,true);
        }
        dc.DrawGeometry(null,pen,arc);
    }
    static void Dot(DrawingContext dc,Point p,Brush color,double radius)
    {
        // Transparent center keeps small controls readable under the pointer.
        dc.DrawEllipse(null,new Pen(shade,4),p,radius,radius);
        dc.DrawEllipse(null,new Pen(color,2),p,radius,radius);
        dc.DrawEllipse(color,null,p,1.6,1.6);
    }
    public static void Tips(DrawingContext dc,Point[] hand,Point index,double width,double height,bool held,bool showThumb,bool small=false)
    {
        if (showThumb)
        {
            var offset=hand[4]-hand[8];
            var thumb=index+new Vector(offset.X*width,offset.Y*height);
            Dot(dc,thumb,Brushes.Gold,small ? 4 : 5);
        }
        Dot(dc,index,held ? Brushes.Gold : colors[0],small ? 5 : 7);
    }
}
