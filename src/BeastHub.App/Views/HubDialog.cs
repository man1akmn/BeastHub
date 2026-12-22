using static BeastHub.App.UI;

namespace BeastHub.App;

internal static class HubDialog
{
    internal static Window Create(Window? owner,string title,double width)
    {
        var dialog=new Window {
            Owner=owner,Title=title,WindowStyle=WindowStyle.None,AllowsTransparency=true,
            Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            WindowStartupLocation=owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner,
            Width=Math.Min(width,SystemParameters.WorkArea.Width-12),SizeToContent=SizeToContent.Height,
            Style=(Style)Application.Current.FindResource(typeof(Window))
        };
        dialog.KeyDown+=(_,e)=>{if(!e.Handled && e.Key==Key.Escape)dialog.Close();};
        return dialog;
    }

    internal static void Frame(Window dialog,FrameworkElement body,string badge="BEAST HUB")
    {
        var close=Tool("close",dialog.Title,dialog.Close);
        var bar=Split(Row(Icon("Overview",16,"Accent"),Space(10),Text(badge,12,"Accent",true)),close);
        bar.Background=Brushes.Transparent;
        bar.MouseLeftButtonDown+=(_,e)=>{if(e.ButtonState==MouseButtonState.Pressed)dialog.DragMove();};
        var card=Box(Stack(bar,Space(0,8),body),24,"Panel",19);
        card.BorderBrush=B("Line");
        card.BorderThickness=new Thickness(1);
        card.Padding=new Thickness(24,12,24,24);
        dialog.Content=card;
    }

    internal static bool Show(Window? owner,string title,FrameworkElement content,string positive,string? cancel=null,double width=465)
    {
        var dialog=Create(owner,title,width);
        var accept=Primary(positive,()=>dialog.DialogResult=true);
        var actions=Row();
        actions.HorizontalAlignment=HorizontalAlignment.Right;
        if(cancel!=null)
        {
            var back=Btn(cancel,dialog.Close);
            actions.Children.Add(back);
            actions.Children.Add(Space(10));
            dialog.Loaded+=(_,_)=>back.Focus();
        }
        else accept.IsDefault=true;
        actions.Children.Add(accept);
        var scroll=new ScrollViewer { Content=content,MaxHeight=Math.Min(400,Math.Max(120,SystemParameters.WorkArea.Height-220)),
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        Frame(dialog,Stack(Text(title,23,"Ink",true,16),scroll,Space(0,22),actions));
        return dialog.ShowDialog()==true;
    }

    internal static void Info(Window? owner,string message,string title)=>
        Show(owner,title,Text(message,15,"Soft"),"OK");

    internal static int? Pick(Window owner,int initial,Func<string,string,string> t)
    {
        string title=t("Выбрать цвет","Choose color");
        var dialog=Create(owner,title,432);
        int color=initial;
        var sample=Box(Space(),0,"Base",10);
        sample.Height=58;
        var hex=new TextBox{MaxLength=7,Width=114,VerticalContentAlignment=VerticalAlignment.Center};
        var ok=Primary(t("Готово","Done"),()=>dialog.DialogResult=true);
        ok.IsDefault=true;
        void Set(int c)
        {
            color=c;
            sample.Background=new SolidColorBrush(Color.FromRgb((byte)(c>>16),(byte)(c>>8),(byte)c));
            hex.Text=$"#{c:X6}";
        }
        var palette=Strip(new[]{0xff4141,0xff8000,0xffdb21,0x71ee50,0x00dce1,0x3288ff,0xa05aff,0xff49ae,0xffffff}.Select(c=>
        {
            var tile=Btn("",()=>Set(c),pad:0);
            tile.Height=34;
            tile.ToolTip=$"#{c:X6}";
            tile.Background=new SolidColorBrush(Color.FromRgb((byte)(c>>16),(byte)(c>>8),(byte)c));
            return tile;
        }),6);
        hex.TextChanged+=(_,_)=>
        {
            var value=hex.Text.StartsWith('#')?hex.Text[1..]:hex.Text;
            ok.IsEnabled=value.Length==6 && value.All(Uri.IsHexDigit);
            if(!ok.IsEnabled)return;
            color=Convert.ToInt32(value,16);
            sample.Background=new SolidColorBrush(Color.FromRgb((byte)(color>>16),(byte)(color>>8),(byte)color));
        };
        Set(color);
        Frame(dialog,Stack(Text(title,22,"Ink",true,14),sample,Space(0,16),palette,Space(0,18),
            Split(Text(t("Код цвета","Hex color"),14,"Soft"),hex),Space(0,22),
            Strip([Btn(t("Отмена","Cancel"),dialog.Close),ok])));
        return dialog.ShowDialog()==true?color:null;
    }
}
