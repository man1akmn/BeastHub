using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    internal static bool NeedsConfirmation(Features changes) =>
        (changes & ~(Features.Dpi | Features.SeparateAxes))!=0;

    internal IEnumerable<(string Label,string Before,string After)> ChangeRows(Features changes,MouseSettings a,MouseSettings b)
    {
        string Flag(bool value)=>value?T("Вкл.","On"):T("Выкл.","Off");
        string Stage(MouseSettings s,int i)=>i>=s.Stages.Length?"—":s.YStages==null?
            $"{s.Stages[i]} DPI":$"{s.Stages[i]} × {s.YStages[i]}";
        if(changes.HasFlag(Features.Dpi))
        {
            if(a.ActiveStage!=b.ActiveStage)
                yield return (T("Активная ступень","Active stage"),$"{a.ActiveStage+1}",$"{b.ActiveStage+1}");
            if((a.YStages==null)!=(b.YStages==null))
                yield return ("X / Y",Flag(a.YStages!=null),Flag(b.YStages!=null));
            for(int i=0;i<Math.Max(a.Stages.Length,b.Stages.Length);i++)
                if(Stage(a,i)!=Stage(b,i))yield return (T("Ступень ","Stage ")+(i+1),Stage(a,i),Stage(b,i));
        }
        if(changes.HasFlag(Features.DpiColors) && a.DpiColors is {} old && b.DpiColors is {} next)
            for(int i=0;i<6;i++) if(old[i]!=next[i])
                yield return (T("Цвет DPI ","DPI color ")+(i+1),$"#{old[i]:X6}",$"#{next[i]:X6}");
        if(changes.HasFlag(Features.Buttons))
        {
            var left=a.Buttons??MouseSettings.StandardButtons;
            var right=b.Buttons??MouseSettings.StandardButtons;
            var labels=new[]{T("Левая кнопка","Left button"),T("Правая кнопка","Right button"),T("Колесо","Wheel"),T("Назад","Back"),T("Вперёд","Forward")};
            for(int i=0;i<5;i++) if(left[i]!=right[i]) yield return(labels[i],left[i],right[i]);
        }
        var fields=new (Features Feature,string Label,Func<MouseSettings,string> Read)[]{
            (Features.Polling,T("Частота опроса","Polling rate"),s=>$"{s.PollingRate} {vm.Hz}"),
            (Features.Sleep,T("Сон","Sleep"),s=>s.SleepMinutes==0?Flag(false):s.SleepMinutes+T(" мин"," min")),
            (Features.Debounce,T("Задержка клика","Debounce"),s=>s.DebounceMs+T(" мс"," ms")),
            (Features.LiftOff,T("Высота отрыва","Lift-off"),s=>s.LiftOffMm+T(" мм"," mm")),
            (Features.MotionSync,"Motion Sync",s=>Flag(s.MotionSync)),
            (Features.Ripple,"Ripple Control",s=>Flag(s.Ripple)),
            (Features.AngleSnap,"Angle Snapping",s=>Flag(s.AngleSnap)),
            (Features.HighPerformance,T("Высокая производительность","High performance"),s=>Flag(s.HighPerformance))
        };
        foreach(var f in fields) if(changes.HasFlag(f.Feature))yield return (f.Label,f.Read(a),f.Read(b));
    }

    internal bool Review(Features mask,MouseSettings before,MouseSettings after)
    {
        var rows=Stack();
        foreach(var change in ChangeRows(mask,before,after))
        {
            var line=new Grid();
            foreach(double size in new[]{1.45,1,.25,1})line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(size,GridUnitType.Star)});
            void Cell(int column,string text,string ink)
            {
                var cell=Text(text,14,ink,column==3);
                Grid.SetColumn(cell,column);
                line.Children.Add(cell);
            }
            Cell(0,change.Label,"Ink"); Cell(1,change.Before,"Muted"); Cell(2,"→","Soft"); Cell(3,change.After,"Accent");
            rows.Children.Add(Box(line,13,"Side",9,6));
        }
        rows.Children.Add(Space(0,8));
        rows.Children.Add(Text(T("Перед записью на мышь создадим резервную копию. Профиль на ПК сохраняется отдельно.",
            "A backup will be created before writing to the mouse. Save the local profile separately."),13,"Muted"));
        confirming=true;
        try { return HubDialog.Show(this,T("Применить настройки","Apply settings"),rows,T("Применить","Apply"),T("Отмена","Cancel"),550); }
        finally { confirming=false; }
    }
}
