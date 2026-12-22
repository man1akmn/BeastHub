using static BeastHub.App.UI;
using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;

namespace BeastHub.App;

public partial class MainWindow
{
    void OpenSensitivity()
    {
        vm.Navigate(Section.Sensitivity);
        if(!vm.Demo && !vm.Busy) _=RefreshDevice();
    }

    FrameworkElement Overview()
    {
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height=new GridLength(3,GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height=new GridLength(1,GridUnitType.Star),MinHeight=128,MaxHeight=180 });
        var hero = new Grid { ClipToBounds=true };
        var surface=Box(hero,0,"Panel",16,18);
        surface.Background=new RadialGradientBrush(Color.FromRgb(43,48,54), Color.FromRgb(23,25,30))
            { Center=new Point(.55,.45), GradientOrigin=new Point(.55,.45), RadiusX=.58, RadiusY=.85 };
        layout.Children.Add(surface);
        var chart=new Canvas { Width=810,Height=440,IsHitTestVisible=false };
        var line=new SolidColorBrush(Color.FromArgb(31,157,167,175));
        foreach(int r in new[] { 146, 195, 220, 280 })
        {
            var ring=new Ellipse { Width=r*2,Height=r*2,Stroke=line, StrokeThickness=.95 };
            Canvas.SetLeft(ring,417-r); Canvas.SetTop(ring,224-r);
            chart.Children.Add(ring);
        }
        for (int i=0;i<120;i++)
        {
            var tick=new Line {X1=417,X2=417,Y1=3,Y2=i%5==0?13:7,Stroke=i%15==0?B("Accent"):B("Soft"),
                Opacity=i%15==0?.62:.25,RenderTransform=new RotateTransform(i*3,417,224) };
            chart.Children.Add(tick);
        }
        for(int i=0;i<2;i++)
        {
            var cross = new ShapePath { Data=Geometry.Parse("M0,5 H10 M5,0 V10"), Stroke=B("Muted"),Opacity=.65 };
            Canvas.SetLeft(cross, i==0?100:725); Canvas.SetTop(cross,219);
            chart.Children.Add(cross);
        }
        var dots=new GeometryDrawing(B("Muted"),null,new EllipseGeometry(new Point(2,2),.85,.85));
        var grid=new Rectangle { Fill=new DrawingBrush(dots){ Viewbox=new Rect(0,0,20,20),ViewboxUnits=BrushMappingMode.Absolute,
            Viewport=new Rect(0,0,20,20),ViewportUnits=BrushMappingMode.Absolute,TileMode=TileMode.Tile },
            Opacity=.23, Margin=new Thickness(10) };
        hero.Children.Add(grid);
        hero.Children.Add(new Viewbox { Child=chart, Stretch=Stretch.UniformToFill });
        bool max=vm.Connected || vm.Demo || identity?.IsMax==true || vm.Device.Connection is Link.Wired or Link.Wireless;
        FrameworkElement art=max?MouseArt.Hero():modelImage!=null?
            new Image { Source=modelImage,Stretch=Stretch.Uniform }:MouseArt.Generic();
        art.Margin=new Thickness(40,24,20,18);
        art.Opacity=vm.Connected||OtherMouse?1:.56;
        if(!max) art.Margin=new Thickness(65,70,65,58);
        hero.Children.Add(art);
        var title=Text(max?"BEAST X MAX":identity?.Model??T("Мышь","Mouse"),max?33:22,"Ink",true);
        title.MaxWidth=350;
        title.TextWrapping=TextWrapping.NoWrap;
        title.TextTrimming=TextTrimming.CharacterEllipsis;
        title.ToolTip=title.Text;
        title.FontWeight=FontWeights.Black;
        title.FontStyle=FontStyles.Italic;
        var id=Stack(Text(max?"W L M O U S E":identity?.Brand??"USB HID",11,"Muted",true,1),title);
        id.Margin=new Thickness(27,24,0,0);
        id.VerticalAlignment=VerticalAlignment.Top;
        id.HorizontalAlignment=HorizontalAlignment.Left;
        hero.Children.Add(id);
        var badge=Box(Row(Dot(StatusColor),Space(8),Text(DisplayStatus,13,StatusColor,true)),10,vm.Connected?"Selection":"Hover",20);
        badge.Padding=new Thickness(14,7,14,7);
        badge.Margin=new Thickness(0,24,24,0);
        badge.VerticalAlignment=VerticalAlignment.Top;
        badge.HorizontalAlignment=HorizontalAlignment.Right;
        hero.Children.Add(badge);
        var conn=Row(Icon(vm.Device.Connection==Link.Wireless?"wifi":"Buttons",18,vm.Connected?"Accent":"Muted"),Space(8), Text(OtherMouse?"USB HID   ·   "+identity!.Id:vm.Connection,13,"Soft"));
        var firmware=Text(T("Прошивка  ","Firmware  ")+(vm.Device.Firmware??vm.Unknown),13,"Muted");
        FrameworkElement data=firmware;
        if (vm.Connected && vm.Device.Settings is { } actual)
        {
            var readout=Btn(Row(firmware,Space(10),Icon("right",14,"Muted")),()=>
                HubDialog.Info(this,Summary(vm.Device.Readable,actual),T("Считано с мыши","Device readout")),"Clear",pad:5);
            readout.ToolTip=T("Все считанные параметры","All device settings");
            readout.Padding=new Thickness(5,2,0,2);
            data=readout;
        }
        if(OtherMouse) data=lights!=null?LightingButton(lights):Text(T("Только распознавание","Identification only"),13,"Muted");
        var bottom=Split(conn,data);
        bottom.Margin=new Thickness(27,0,27,21);
        bottom.VerticalAlignment=VerticalAlignment.Bottom;
        hero.Children.Add(bottom);
        if (!vm.Connected && !OtherMouse)
        {
            var wait=Box(Stack(Text(vm.Hint,15,"Ink",true,12),Primary(vm.Busy ? T("Чтение…","Reading…") : T("Проверить подключение","Check connection"),()=>_ = RefreshDevice())),20,"Side");
            wait.MaxWidth=370;
            wait.IsEnabled=!vm.Busy;
            wait.VerticalAlignment=VerticalAlignment.Center;
            wait.HorizontalAlignment=HorizontalAlignment.Center;
            hero.Children.Add(wait);
        }

        string? dpi = vm.Device.Readable.HasFlag(Features.Dpi) ? vm.Device.Settings?.Dpi.ToString() : null;
        string? rate = vm.Device.Readable.HasFlag(Features.Polling) ? vm.Device.Settings?.PollingRate.ToString() : null;
        var battery=vm.Device.Battery;
        var cards=Strip([
            Metric("battery",vm.Device.Charging == true ? T("Заряжается","Charging") : T("Заряд","Battery"),battery?.ToString(),"%",null,battery),
            Metric("Sensitivity",T("Чувствительность","Sensitivity"),dpi,"DPI",Section.Sensitivity),
            Metric("wave",T("Частота опроса","Polling rate"),rate,vm.Hz,Section.Performance)
        ],16);
        if(OtherMouse)
        {
            var info=Box(Stack(Text(T("Возможности устройства","Device support"),16,"Ink",true,8),
                Text(T("DPI, частота и кнопки недоступны для этой модели. Запись настроек отключена.",
                    "DPI, polling and button controls are unavailable for this model. Settings writes are disabled."),14,"Soft")));
            Grid.SetRow(info,1);
            layout.Children.Add(info);
            return layout;
        }
        Grid.SetRow(cards,1);
        layout.Children.Add(cards);
        return layout;
    }

    FrameworkElement Metric(string icon,string title,string? value,string unit,Section? target,int? battery=null)
    {
        var color = battery<=vm.State.BatteryThreshold ? "Warning" : "Accent";
        var top=Split(Row(Icon(icon,21,color),Space(10),Text(title,14,"Soft",true)),target.HasValue?Icon("arrow",17,"Muted"):Space());
        top.VerticalAlignment=VerticalAlignment.Top;
        var numbers=Row(Text(value??vm.Unknown,value==null?20:34,"Ink",true), Space(8), Text(value==null?"":unit,16,"Muted",true));
        numbers.VerticalAlignment=VerticalAlignment.Bottom;
        var g=new Grid { Margin=new Thickness(21,19,21,17) };
        g.Children.Add(top);
        g.Children.Add(numbers);
        if (battery is int b)
        {
            var gauge = Strip(Enumerable.Range(0,10).Select(i=>new Border { Height=5,CornerRadius=new CornerRadius(2), Background=B(i*10<b?color:"Line") }),3);
            gauge.VerticalAlignment=VerticalAlignment.Bottom;
            numbers.Margin=new Thickness(0,0,0,10);
            g.Children.Add(gauge);
        }
        if (!target.HasValue) return Box(g,0);
        var card=Btn(g,()=>
        {
            if(target!=Section.Sensitivity) { vm.Navigate(target.Value); return; }
            OpenSensitivity();
        },"Panel");
        System.Windows.Automation.AutomationProperties.SetName(card,T("Обзор · ","Overview · ")+title);
        card.VerticalAlignment=VerticalAlignment.Stretch;
        card.VerticalContentAlignment=VerticalAlignment.Stretch;
        card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        card.Padding=new Thickness(0);
        return card;
    }
}
