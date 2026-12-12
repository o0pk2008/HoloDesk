using System;
using System.Windows;
namespace HoloDesk;

static class PanelLayout
{
    // A fixed grid for the optional search and window panels.
    public static Rect Cell(Size area, int i, int count, bool windows, Size original)
    {
        var top = windows ? 20 : 124;
        var available = Math.Max(60,area.Height-top-120);
        var columns = Math.Clamp((int)Math.Ceiling(Math.Sqrt(count*area.Width/available*(windows ? .6 : .84))),1,count);
        int rows=(count+columns-1)/columns;
        double cellWidth=area.Width*.94/columns, cellHeight=available/rows;
        double w,h;
        if (windows)
        {
            var k=Math.Max(.01,Math.Min((cellWidth-22)/original.Width,(cellHeight-40)/original.Height));
            w=original.Width*k; h=original.Height*k;
        }
        else w=h=Math.Clamp(Math.Min(cellWidth*.56,cellHeight-25),12,68);
        var x=area.Width*.5+(i%columns-(columns-1)*.5)*cellWidth;
        var y=top+(i/columns+.5)*cellHeight-Math.Min(12,cellHeight*.15);
        return new Rect(x-w/2,y-h/2,w,h);
    }
}
