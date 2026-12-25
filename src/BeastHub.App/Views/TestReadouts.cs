using static BeastHub.App.UI;
using ShapePath=System.Windows.Shapes.Path;

namespace BeastHub.App;

public partial class MainWindow
{
    TextBlock[] Metrics(StackPanel panel,params string[] names)
    {
        bool compact=ActualHeight<730;
        var values=names.Select((_,i)=>Text("—",compact?20:23,i==0?"Accent":"Ink",true)).ToArray();
        panel.Children.Add(Strip(names.Select((name,i)=>Box(Stack(Text(name,13,"Muted",false,compact?3:6),values[i]),compact?10:14))));
        panel.Children.Add(Space(0,12));
        return values;
    }

    Action<TestFrame> PollingView(StackPanel panel)
    {
        var fields=Metrics(panel,T("Сейчас, Гц","Current, Hz"),T("Средняя, Гц","Average, Hz"),T("Мин., Гц","Min, Hz"),
            T("Макс., Гц","Max, Hz"),T("Интервал, мс","Interval, ms"));
        var plot=new RatePlot(Tests.Duration){Height=ActualHeight<730?120:184};
        var count=Text(T("Нет событий","No events"),13,"Muted");
        panel.Children.Add(Box(Stack(Split(Text(T("Стабильность","Stability"),16,"Ink",true),count),
            Space(0,9),plot,Space(0,6),Text(T("Гц по интервалам 100 мс  ·  Время в секундах","Hz per 100 ms window  ·  Time in seconds"),12,"Muted")),16));
        return frame=>
        {
            var p=frame.Data.Polling!;
            if(p.SamplesHz.Length>0)
            {
                fields[0].Text=p.CurrentHz.ToString();
                fields[1].Text=p.AverageHz.ToString("0.#");
                fields[2].Text=p.MinimumHz.ToString();
                fields[3].Text=p.MaximumHz.ToString();
            }
            fields[4].Text=p.IntervalMs?.ToString("0.000")??"—";
            count.Text=T("События   ","Events   ")+p.Events.ToString("0");
            plot.Show(p.SamplesHz);
        };
    }

    Action<TestFrame> DpiView(StackPanel panel)
    {
        var fields=Metrics(panel,T("Измерено, DPI","Measured DPI"),T("Задано, DPI","Nominal DPI"),
            T("Отклонение","Deviation"),T("Отсчёты","Counts"));
        var track=new Grid{Height=50};
        for(int i=0;i<=40;i++)
        {
            track.ColumnDefinitions.Add(new ColumnDefinition());
            var tick=Box(Space(0,i%5==0?24:11),0,i%5==0?"Soft":"Line",1);
            tick.Width=2;tick.VerticalAlignment=VerticalAlignment.Top;
            Grid.SetColumn(tick,i);
            track.Children.Add(tick);
        }
        var marker=Box(Space(0,44),0,"Accent",2);
        marker.Width=4;
        marker.Visibility=Visibility.Hidden;
        track.Children.Add(marker);
        var label=Text("—",14,"Accent",true);
        panel.Children.Add(Box(Stack(Split(Text(T("Перемещение сенсора","Sensor displacement"),16,"Ink",true),label),
            Space(0,19),track,Text(T("Шкала показывает расчётный путь по заданному DPI. Физическое расстояние измеряйте линейкой.",
            "The scale estimates travel from nominal DPI. Measure physical distance with a ruler."),13,"Muted")),18));
        return frame=>
        {
            var d=frame.Data.Dpi!;
            fields[0].Text=d.Measured.ToString("0.0");
            fields[1].Text=d.Nominal.ToString();
            fields[2].Text=d.Counts==0?"—":d.DeviationPercent.ToString("+0.00;-0.00;0.00")+"%";
            fields[3].Text=d.Counts.ToString("0.#");
            double ratio=d.Measured/d.Nominal;
            marker.Visibility=Visibility.Visible;
            Grid.SetColumn(marker,(int)Math.Round(Math.Min(1,ratio)*40));
            label.Text=(d.DistanceCm*ratio).ToString("0.00")+" / "+d.DistanceCm+T(" см"," cm");
        };
    }

    Action<TestFrame> ClickView(StackPanel panel,bool doubleClick)
    {
        var fields=doubleClick?Metrics(panel,T("Нажатия","Presses"),T("Отпускания","Releases"),T("Быстрые повторы","Fast repeats"),
            T("Интервал, мс","Last gap, ms")):Metrics(panel,T("События колеса","Wheel events"),T("Вверх / вниз","Up / down"),
            T("Влево / вправо","Left / right"),T("Направление","Direction"));
        bool compact=ActualHeight<730;
        var canvas=new Canvas{Width=152,Height=212};
        ShapePath PathShape(string path,string fill)
        {
            var shape=new ShapePath{Data=Geometry.Parse(path),Fill=B(fill),Stroke=B("Line"),StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round};
            canvas.Children.Add(shape);
            return shape;
        }
        PathShape("M20 78 C20 27 38 6 80 6 C124 6 143 28 143 78 L146 138 C147 179 122 206 81 206 C40 206 15 179 16 138 Z","Side");
        var parts=new[]{
            PathShape("M23 86 L24 66 Q26 11 77 10 L77 85 Q49 91 23 86 Z","Hover"),
            PathShape("M84 10 Q136 11 139 66 L140 86 Q112 91 84 85 Z","Hover"),
            PathShape("M72 38 Q81 29 90 38 L90 64 Q81 73 72 64 Z","Base"),
            PathShape("M7 111 L16 109 L15 140 Q6 144 6 134 Z","Hover"),
            PathShape("M9 78 Q9 73 18 74 L16 104 L7 106 Z","Hover")};
        var body=Stack();
        TextBlock[] keys=new TextBlock[5],values=new TextBlock[5];
        for(int i=0;i<5;i++)
        {
            keys[i]=Text(macros.ButtonName(i),14,"Soft",true);
            values[i]=Text("0  /  0",14,"Muted");
            body.Children.Add(Box(Split(keys[i],values[i]),compact?4:8,"Side",7,compact?3:5));
        }
        var note=Text(doubleClick?T("Нажатия  /  отпускания  /  повторы","Presses  /  releases  /  repeats"):
            T("Нажатия  /  отпускания","Presses  /  releases"),13,"Muted",false,8);
        var mouse=new Viewbox{Child=canvas,Height=compact?152:193,Width=compact?165:195};
        var grid=new DockPanel();
        DockPanel.SetDock(mouse,Dock.Left);
        grid.Children.Add(mouse);
        grid.Children.Add(Stack(note,body));
        var last=Text(T("Ожидание нажатия","Waiting for a click"),13,"Soft");
        panel.Children.Add(Box(Stack(grid,Space(0,6),last),compact?10:15));
        if(doubleClick && !Tests.Running)panel.Children.Add(Text(T("Быстрый повтор сам по себе не доказывает неисправность переключателя.",
            "A fast repeat alone does not establish a faulty switch."),13,"Muted"));
        return frame=>
        {
            var b=frame.Data.Buttons!;
            if(doubleClick)
            {
                fields[0].Text=b.Downs.Sum().ToString();
                fields[1].Text=b.Ups.Sum().ToString();
                fields[2].Text=b.Fast.Sum().ToString();
                fields[2].Foreground=B(b.Fast.Sum()>0?"Warning":"Ink");
                fields[3].Text=frame.Recent.FirstOrDefault(e=>e.GapMs!=null).GapMs?.ToString("0.0")??"—";
            }
            else
            {
                fields[0].Text=b.WheelEvents.ToString();
                fields[1].Text=b.Up+" / "+b.Down;
                fields[2].Text=b.Left+" / "+b.Right;
                fields[3].Text=frame.LastWheel switch {1=>"↑",-1=>"↓",2=>"→",-2=>"←",_=>"—"};
            }
            for(int i=0;i<5;i++)
            {
                bool on=((frame.Pressed|frame.FlashMask)&(1<<i))!=0;
                parts[i].Fill=B(on?"Accent":i==2?"Base":"Hover");
                keys[i].Foreground=B(on?"Accent":"Soft");
                values[i].Text=b.Downs[i]+"  /  "+b.Ups[i]+(doubleClick?"  /  "+b.Fast[i]:"");
                values[i].Foreground=B(doubleClick && b.Fast[i]>0?"Warning":"Soft");
            }
            if(frame.Recent.Length>0)last.Text=string.Join("    ",frame.Recent.Take(4).Select(e=>
                macros.ButtonName(e.Index)+(e.Down?" ↓":" ↑")+(doubleClick && e.Suspicious?" !":"")));
        };
    }
}
