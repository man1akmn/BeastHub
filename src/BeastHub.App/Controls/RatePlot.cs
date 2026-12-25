using System.Globalization;
using static BeastHub.App.UI;

namespace BeastHub.App;

internal sealed class RatePlot(int seconds) : FrameworkElement
{
    int[] samples=[];
    public void Show(int[] next)
    {
        if(samples.Length==next.Length && samples.AsSpan().SequenceEqual(next))return;
        samples=next;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double left=52,width=ActualWidth-left-16,height=ActualHeight-42;
        if(width<20 || height<20)return;
        var grid=new Pen(B("Line"),1);
        var accent=new Pen(B("Accent"),2){LineJoin=PenLineJoin.Round};
        double top=14,bottom=top+height;
        int max=samples.DefaultIfEmpty(0).Max();
        double scale=max==0?8000:max switch {<=140=>160,<=280=>320,<=550=>600,<=1150=>1200,
            <=2250=>2400,<=4500=>4800,<=9000=>9600,_=>Math.Ceiling(max/4000d)*4000};
        var font=new Typeface("Segoe UI");
        void Label(string s,double x,double y,bool right=false)
        {
            var text=new FormattedText(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,font,11.5,B("Muted"),
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text,new Point(x-(right?text.Width:text.Width/2),y));
        }
        for(int i=0;i<=4;i++)
        {
            double y=bottom-i*height/4;
            dc.DrawLine(grid,new(left,y),new(left+width,y));
            Label((scale*i/4).ToString("0"),left-10,y-8,true);
        }
        for(int i=0;i<=5;i++)
        {
            double x=left+i*width/5;
            dc.DrawLine(grid,new(x,top),new(x,bottom));
            Label((seconds*i/5).ToString(),x,bottom+7);
        }
        if(samples.Length==0)return;
        var path=new StreamGeometry();
        Point At(int index)=>new(left+width*(index+1)/(seconds*10),bottom-height*samples[index]/scale);
        using(var line=path.Open())
        {
            line.BeginFigure(new(left,At(0).Y),true,false);
            for(int i=0;i<samples.Length;i++)line.LineTo(At(i),true,true);
            line.LineTo(new(At(samples.Length-1).X,bottom),false,false);
            line.LineTo(new(left,bottom),false,false);
        }
        var fill=new LinearGradientBrush(Color.FromArgb(68,156,235,104),Color.FromArgb(3,156,235,104),90);
        dc.DrawGeometry(fill,accent,path);
        dc.DrawEllipse(B("Accent"),new Pen(B("Panel"),1.5),At(samples.Length-1),4.5,4.5);
    }
}
