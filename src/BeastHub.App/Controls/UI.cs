using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using ShapePath = System.Windows.Shapes.Path;
namespace BeastHub.App;

internal static class UI
{
    internal static Brush B(string name) => (Brush)Application.Current.FindResource(name);

    internal static TextBlock Text(string text, double size = 14, string color = "Ink",
        bool bold = false, double bottom = 0) => new()
    {
        Text = text, FontSize = size, Foreground = B(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Margin = new Thickness(0,0,0,bottom), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };
    internal static StackPanel Stack(params UIElement[] items)
    {
        var s = new StackPanel();
        foreach (var e in items) s.Children.Add(e);
        return s;
    }
    internal static StackPanel Row(params UIElement[] items)
    {
        var s = Stack(items);
        s.Orientation = Orientation.Horizontal;
        s.VerticalAlignment = VerticalAlignment.Center;
        return s;
    }
    internal static FrameworkElement Space(double x = 0, double y = 0) => new Border { Width=x,Height=y };
    internal static DockPanel Split(UIElement left, UIElement right)
    {
        DockPanel.SetDock(right,Dock.Right);
        var p = new DockPanel();
        p.Children.Add(right);
        p.Children.Add(left);
        return p;
    }
    internal static Border Box(UIElement content, double padding = 22,string fill="Panel", double radius=14,
        double bottom=0) => new()
    {
        Background=B(fill), CornerRadius=new CornerRadius(radius), Padding=new Thickness(padding),
        Child=content, Margin=new Thickness(0,0,0,bottom)
    };
    internal static UniformGrid Strip(IEnumerable<FrameworkElement> items, double gap = 8)
    {
        var grid = new UniformGrid { Rows=1, Margin=new Thickness(-gap/2,0,-gap/2,0) };
        foreach(var item in items)
        {
            item.Margin = new Thickness(gap/2,0,gap/2,0);
            grid.Children.Add(item);
        }
        return grid;
    }
    internal static Button Btn(object content, Action action, string fill="Hover", string ink="Ink", double pad=15)
    {
        var b = new Button { Content=content, Background=B(fill), Foreground=B(ink), Padding=new Thickness(pad,9,pad,9),
            VerticalAlignment=VerticalAlignment.Center };
        b.Click += (_,_) => action();
        return b;
    }
    internal static Button Primary(string text, Action action) => Btn(text,action,"Accent","Base");
    internal static Button Tool(string icon,string title,Action action,string color="Soft")
    {
        var b = Btn(Icon(icon,17,color),action,"Clear",pad:10);
        b.ToolTip=title;
        AutomationProperties.SetName(b,title);
        return b;
    }
    internal static CheckBox Toggle(string label,bool value,Action<bool> changed)
    {
        var c = new CheckBox { IsChecked=value, VerticalAlignment=VerticalAlignment.Center };
        AutomationProperties.SetName(c,label);
        c.Click += (_,_)=>changed(c.IsChecked == true);
        return c;
    }
    internal static FrameworkElement Icon(string id, double size=20,string color="Soft")
    {
        string data = id switch
        {
            "Overview" => "M3 3 H10 V10 H3 Z M14 3 H21 V10 H14 Z M3 14 H10 V21 H3 Z M14 14 H21 V21 H14 Z",
            "Sensitivity" => "M12 3 A9 9 0 1 1 11.99 3 M12 1 V6 M12 18 V23 M1 12 H6 M18 12 H23 M12 10 A2 2 0 1 1 11.99 10",
            "Performance" => "M2 13 H6 L10 4 14 20 18 11 H22",
            "Buttons" => "M5 10 Q5 2 12 2 Q19 2 19 10 V14 Q19 22 12 22 Q5 22 5 14 Z M5 10 H19 M12 2 V10",
            "Macros" => "M3 5 H12 M3 12 H8 M3 19 H12 M13 9 L21 14 13 19 Z",
            "undo" => "M9 5 L3 11 9 17 M4 11 H15 Q21 11 21 18",
            "redo" => "M15 5 L21 11 15 17 M20 11 H9 Q3 11 3 18",
            "Tests" => "M2 5 Q2 3 4 3 H20 Q22 3 22 5 V17 Q22 19 20 19 H4 Q2 19 2 17 Z M5 12 H8 L10 7 14 15 16 10 H19 M9 22 H15",
            "Migration" => "M3 7 H21 M16 2 L21 7 16 12 M21 17 H3 M8 12 L3 17 8 22",
            "import" => "M12 2 V15 M6 9 L12 15 18 9 M3 14 V21 H21 V14",
            "grip" => "M8 5 H9 M8 12 H9 M8 19 H9 M15 5 H16 M15 12 H16 M15 19 H16",
            "clock" => "M12 2 A10 10 0 1 1 11.99 2 M12 6 V12 L16 14",
            "play" => "M6 4 L20 12 6 20 Z",
            "stop" => "M5 5 H19 V19 H5 Z",
            "keyboard" => "M2 5 H22 V19 H2 Z M6 9 H7 M11 9 H12 M16 9 H17 M8 15 H16",
            "Profiles" => "M2 6 A2 2 0 0 1 4 4 H10 L13 7 H20 Q22 7 22 9 V18 Q22 20 20 20 H4 Q2 20 2 18 Z M2 10 H22",
            "Settings" => "M9 5 L10 2 H14 L15 5 18 6 20 6 22 10 20 12 22 15 20 19 17 18 15 19 14 22 H10 L9 19 6 18 4 19 2 15 4 12 2 9 4 5 7 6 Z M12 8.5 A3.5 3.5 0 1 1 11.99 8.5",
            "refresh" => "M20 5 V11 H14 M20 11 A8 8 0 1 0 19 16",
            "battery" => "M2 8 Q2 6 4 6 H18 Q20 6 20 8 V16 Q20 18 18 18 H4 Q2 18 2 16 Z M23 10 V14 M6 10 V14 M10 10 V14 M14 10 V14",
            "wave" => "M2 12 H5 M8 8 V16 M12 3 V21 M16 6 V18 M20 10 V14",
            "wifi" => "M2 8 Q12 -1 22 8 M5 12 Q12 5 19 12 M8 16 Q12 12 16 16 M12 19 V20",
            "close" => "M6 6 L18 18 M6 18 L18 6",
            "down" => "M6 9 L12 15 18 9",
            "up" => "M6 15 L12 9 18 15",
            "right" => "M9 6 L15 12 9 18",
            "plus" => "M4 12 H20 M12 4 V20",
            "remove" => "M4 12 H20",
            "arrow" => "M6 18 L18 6 M7 6 H18 V17",
            "copy" => "M8 8 H21 V21 H8 Z M4 16 H3 V3 H16 V4",
            "edit" => "M3 21 L5 15 17 3 21 7 9 19 Z M14 6 L18 10",
            "game" => "M7 6 H17 Q20 6 21 11 L22 17 Q22 21 19 19 L15 15 H9 L5 19 Q2 21 2 17 L3 11 Q4 6 7 6 Z M6 10.5 H10 M8 8.5 V12.5 M15 11 V11.5 M18 9 V9.5",
            "export" => "M12 16 V2 M6 8 L12 2 18 8 M3 14 V21 H21 V14",
            "trash" => "M3 6 H21 M9 6 V3 H15 V6 M6 6 L7 21 H17 L18 6 M10 10 V17 M14 10 V17",
            _ => "M4 12 L10 18 20 6"
        };
        var g = new Grid { Width=24, Height=24 };
        g.Children.Add(new ShapePath { Data=Geometry.Parse(data), Stroke=B(color), StrokeThickness=1.8,
            StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round, StrokeLineJoin=PenLineJoin.Round });
        return new Viewbox { Width=size, Height=size, Child=g, VerticalAlignment=VerticalAlignment.Center };
    }
}
