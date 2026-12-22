using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace BeastHub.App;

// Hand-drawn geometry in a 240 × 440 design space. The same paths are hit targets.
internal static class MouseArt
{
    static Brush Color(string hex) => (Brush)new BrushConverter().ConvertFromString("#" + hex)!;
    static LinearGradientBrush Metal(double angle, params string[] colors)
    {
        var stops = new GradientStopCollection();
        for (int i = 0; i < colors.Length; i++)
            stops.Add(new GradientStop(((SolidColorBrush)Color(colors[i])).Color, i / (colors.Length - 1d)));
        return new LinearGradientBrush(stops, angle);
    }

    public static Canvas Draw(int selected = -1, Action<int>? press = null)
    {
        var canvas = new Canvas { Width = 240, Height = 440 };
        void Part(string geometry, Brush? fill, string? edge = null, double weight = 1, int key = -1)
        {
            var data = Geometry.Parse(geometry.TrimStart('~')).Clone();
            if (geometry.StartsWith('~')) data.Transform = new MatrixTransform(-1,0,0,1,240,0);
            var path = new Path { Data = data, Fill = key >= 0 && key == selected ?
                Metal(40, "C8FF99","83D05B","426636") : fill, Stroke = edge is null ? null : Color(edge),
                StrokeThickness = weight, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = key >= 0 && press != null };
            if (path.IsHitTestVisible)
            {
                path.Cursor = Cursors.Hand;
                path.MouseLeftButtonUp += (_, _) => press!(key);
                path.MouseEnter += (_, _) => path.Opacity = .8;
                path.MouseLeave += (_, _) => path.Opacity = 1;
            }
            canvas.Children.Add(path);
        }
        const string outline = "M120,6 Q59,5 29,14 Q15,17 14,38 C4,101 26,145 17,215 C14,256 -2,287 7,356 Q13,414 82,427 Q120,434 158,427 Q227,414 233,356 C242,287 226,256 223,215 C214,145 236,101 226,38 Q225,17 211,14 Q181,5 120,6 Z";
        Part(outline, Metal(0,"16181D","07080B","17181B","050508","343639"),"08090C",5);
        var fine = Metal(90,"999DA2","50535C","131519","25282D","62676F","363940","131519");
        Part("M12,104 Q23,166 10,244 L7,236 Q15,160 9,115 Z",fine,"0D0E11");
        Part("M228,104 Q217,166 230,244 L233,236 Q225,160 231,115 Z",fine,"0D0E11");
        var plate = Metal(0,"22252B","535860","35383E","292C32","2A2D35","1D2026","545961","1B1E24");
        Part("M13,217 Q120,195 227,217 C225,250 247,298 230,368 Q219,412 154,424 Q120,429 86,424 Q21,412 10,368 C-7,298 15,250 13,217 Z",plate,"6C7179",1.3);
        Part("M17,222 Q120,201 223,222 Q212,227 208,249 Q120,230 32,249 Q28,227 17,222 Z",Metal(80,"6C717A","272A30","1C1F24"),"16191D");
        Part("M27,183 L213,183 225,214 Q120,195 15,214 Z",Metal(90,"101114","2C3037","111216"));
        var dark = Metal(90,"08090C","12141A","090A0C","1B1D22");
        var bevel = Metal(120,"7D838C","33373E","15171A","101114");
        static string Mirror(string s, int side) => side == 0 ? s : "~" + s;

        for (int i = 0; i < 2; i++)
        {
            void Slot(string p)
            {
                var d = Mirror(p,i);
                Part(d,dark,"868B91",1.4);
                var b = canvas.Children[^1] as Path;
                b!.RenderTransform = new TranslateTransform(0,1);
                Part(d,dark,"101216",1.4);
            }
            var face = i == 0 ? Metal(21,"848993","545861","41454D","35383F","202229") :
                Metal(15,"3E414A","31353C","25282F","20232A","363941");
            Part(Mirror("M117,9 L116,38 Q101,41 99,57 L98,109 Q100,129 116,135 L116,183 Q70,190 25,203 Q23,138 15,85 Q12,28 25,20 Q41,9 117,9 Z",i),
                face,"767B84",1.1,i);
            Part(Mirror("M20,89 Q15,36 27,23 Q50,11 114,11",i),null,i==0?"B5BDC6":"777D88",1.6);
            Part(Mirror("M31,201 L112,185",i),null,"17191D",3);
            Slot("M39,154 Q36,149 42,148 L83,137 Q88,136 90,141 L94,152 Q96,159 90,160 L48,171 Q42,173 41,168 Z");
            Slot("M26,239 Q24,230 31,229 L80,220 Q87,219 81,226 L34,271 Q24,280 23,269 Z");
            Slot("M109,225 Q114,220 114,230 L114,247 Q113,252 109,256 L31,327 Q21,336 21,324 L22,308 Q22,303 28,298 Z");
            Slot("M107,274 Q114,268 114,279 L114,296 Q114,301 109,306 L42,369 Q36,375 32,366 L27,352 Q26,348 31,343 Z");
            Slot("M107,324 Q114,318 114,327 L114,347 Q114,352 109,357 L72,392 Q68,397 61,393 L49,385 Q45,382 51,377 Z");
            Slot("M108,377 Q114,371 114,380 L114,405 Q114,411 108,410 L87,405 Q82,403 88,397 Z");
            Part(Mirror("M13,353 C11,275 22,282 20,226 M40,395 Q66,417 110,419",i),null,"888C96",1);
        }

        Part("M120,9 L120,203",null,"101215",3);
        Part("M99,60 Q99,39 120,39 Q141,39 141,60 L141,108 Q141,132 120,132 Q99,132 99,108 Z",Color("07070A"),"111317",4);
        Part("M104,59 Q104,46 120,46 Q136,46 136,59 V109 Q136,121 120,121 Q104,121 104,109 Z",
            Metal(0,"101114","51555C","272B31","111216"),"696F77",1,2);
        for (int j = 53; j <= 112; j += 5)
            Part($"M106,{j} Q120,{j-3} 134,{j}",null,"101114",2.5);
        Part("M119,145 V157",null,"A8F280",2);
        Part("M7,114 Q7,108 13,106 L18,155 L9,160 Z",bevel,"858B95",1,4);
        Part("M9,166 L18,162 17,208 7,215 Z",bevel,"858B95",1,3);
        Part("M8,359 Q23,425 120,429 Q217,425 232,359",null,"555960",1.2);
        return canvas;
    }

    public static Canvas Side(int selected,Action<int> press)
    {
        var view=new Canvas { Width=456,Height=165 };
        void Part(string shape, Brush fill,string edge,int key=-1)
        {
            var path=new Path { Data=Geometry.Parse(shape),Fill=key==selected ? Color("9CEB68") : fill,
                Stroke=Color(edge),StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round,IsHitTestVisible=key>=0 };
            if(key>=0)
            {
                path.Cursor=Cursors.Hand;
                path.MouseLeftButtonUp+=(_,_)=>press(key);
            }
            view.Children.Add(path);
        }
        Part("M63,84 C65,44 123,36 136,57 Z",Metal(80,"4D5058","101114"),"16171B");
        Part("M10,103 Q13,80 82,70 C189,46 225,14 303,14 Q375,13 436,106 Q451,129 427,140 L37,148 Q7,142 10,103 Z",
            Metal(85,"61656F","292B33","41454D","15171B"),"858A93");
        Part("M21,111 L120,84 Q206,69 269,61 Q364,50 432,113 L426,127 L38,137 Z",Metal(90,"1E2025","373B46","141518"),"101114");
        for(int i=0;i<6;i++)
        {
            var slot=new Path { Fill=Color("090A0B"),Stroke=Color("686B70"),StrokeThickness=1,
                Data=Geometry.Parse("M0,0 L20,0 35,41 17,41 Z"),IsHitTestVisible=false };
            Canvas.SetLeft(slot,205+i*30); Canvas.SetTop(slot,76+Math.Max(0,i-3)*3);
            view.Children.Add(slot);
        }
        Part("M13,99 L23,88 203,34 191,53 Z",Metal(90,"777B85","26292F"),"101114");
        var button=Metal(90,"696D75","30343B");
        Part("M97,83 L159,68 154,91 99,101 Z",button,"0B0B0D",4);
        Part("M165,67 L228,53 224,77 161,90 Z",button,"0B0B0D",3);
        Part("M29,137 L431,129 417,143 44,151 Z",Color("0B0C0D"),"151619");
        return view;
    }

    public static Viewbox Generic()
    {
        var canvas=new Canvas { Width=240,Height=440 };
        canvas.Children.Add(new Path { Data=Geometry.Parse("M120 8 C28 8 15 94 15 221 C15 363 38 430 120 430 C202 430 225 363 225 221 C225 94 212 8 120 8 Z"),
            Fill=Metal(20,"404751","6B737C","2D333B"),Stroke=Color("929CA5"),StrokeThickness=2 });
        canvas.Children.Add(new Path { Data=Geometry.Parse("M120 8 V170 M16 164 Q120 182 224 164"),
            Stroke=Color("1C2025"),StrokeThickness=5 });
        var wheel=new Rectangle { Width=29,Height=72,RadiusX=14,RadiusY=14, Fill=Color("24282F"),Stroke=Color("939CA6") };
        Canvas.SetLeft(wheel,105); Canvas.SetTop(wheel,62);
        canvas.Children.Add(wheel);
        return new Viewbox { Child=canvas };
    }

    public static Viewbox Hero()
    {
        var arena = new Canvas { Width = 640, Height = 410, IsHitTestVisible = false };
        var shape = Draw();
        shape.RenderTransformOrigin = new Point(.5,.5);
        var pose = new TransformGroup();
        pose.Children.Add(new ScaleTransform(.93,1));
        pose.Children.Add(new RotateTransform(54));
        shape.RenderTransform = pose;
        Canvas.SetLeft(shape,200);
        Canvas.SetTop(shape,-15);
        shape.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 32, ShadowDepth = 23, Direction = 291, Opacity = .8 };
        arena.Children.Add(shape);
        return new Viewbox { Child = arena, Stretch = Stretch.Uniform };
    }
}
