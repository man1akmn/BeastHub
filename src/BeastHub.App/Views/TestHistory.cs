using static BeastHub.App.UI;

namespace BeastHub.App;

public partial class MainWindow
{
    void TestHistoryPage(StackPanel panel)
    {
        var t=Tests;
        var rows=t.History;
        void Delete(Guid? id)
        {
            if(!Ask(id==null?T("Удалить всю историю тестов на этом ПК?","Delete all test history on this PC?"):
                T("Удалить этот результат?","Delete this result?")))return;
            vm.Guard(()=>{t.Delete(id);TestRender();});
        }
        void Export(string ext)
        {
            if(HubFiles.Select(this,T,ext,"BeastHub-tests"+ext) is not string path)return;
            vm.Guard(()=>{t.Export(path);vm.Message(T("История экспортирована","History exported"));});
        }
        var actions=Row(Btn("JSON",()=>Export(".json")),Space(6),Btn("CSV",()=>Export(".csv")),
            Space(8),Btn(T("Очистить","Clear"),()=>Delete(null),"Hover","Error"));
        actions.IsEnabled=rows.Length!=0 || t.HistoryFailed;
        panel.Children.Add(Split(Text(T("История тестов","Test history")+"   ·   "+rows.Length,18,"Ink",true),actions));
        panel.Children.Add(Space(0,14));
        if(rows.Length==0)
        {
            panel.Children.Add(Box(Text(t.HistoryFailed?T("История недоступна. Проверьте файл и права доступа.",
                "History unavailable. Check file access."):T("Завершите тест, чтобы сохранить результат на этом ПК и сравнить его со следующим.",
                "Finish a test to store it on this PC and compare it with another run."),14,"Soft")));
            return;
        }
        var anchor=rows.FirstOrDefault(x=>x.Id==t.CompareId);
        if(anchor!=null)
            panel.Children.Add(Box(Split(Text(T("Выберите второй тест того же типа.  ","Select another test of the same type.  ")+
                TestName(anchor.Kind)+" · "+anchor.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss"),14,"Accent"),
                Btn(T("Отмена","Cancel"),()=>{t.CompareId=null;TestRender();})),12,"Selection",10,10));
        t.HistoryPage=Math.Min(t.HistoryPage,(rows.Length-1)/8);
        foreach(var result in rows.Skip(t.HistoryPage*8).Take(8))
        {
            string brief=result.Polling is {} p?p.AverageHz.ToString("0.#")+" "+vm.Hz:
                result.Dpi is {} d?d.Measured.ToString("0.#")+" DPI   "+d.DeviationPercent.ToString("+0.00;-0.00;0.00")+"%":
                result.Kind==MouseTestKind.DoubleClick?T("Повторы — ","Repeats — ")+result.Buttons!.Fast.Sum():
                result.Buttons!.Downs.Sum()+T(" наж.  ·  "," presses  ·  ")+result.Buttons.WheelEvents+T(" прокр."," scrolls");
            var compare=Btn(anchor==null?T("Сравнить","Compare"):anchor==result?T("Выбран","Selected"):T("Сопоставить","Compare now"),()=>
            {
                if(anchor==null){t.CompareId=result.Id;TestRender();}
                else ShowTestResult(anchor,result);
            },"Hover","Soft",9);
            compare.IsEnabled=anchor==null?rows.Any(x=>x.Id!=result.Id && x.Kind==result.Kind):
                anchor!=result && anchor.Kind==result.Kind;
            var tools=Row(Btn(T("Детали","Details"),()=>ShowTestResult(result,null),"Clear","Soft",9),compare,
                Tool("trash",T("Удалить","Delete"),()=>Delete(result.Id),"Muted"));
            var meta=result.Time.ToLocalTime().ToString("dd.MM.yyyy   HH:mm:ss")+"   ·   "+result.Device;
            panel.Children.Add(Box(Split(Stack(Text(TestName(result.Kind)+"   ·   "+brief,15,"Ink",true,5),Text(meta,13,"Muted")),tools),
                14,anchor==result?"Selection":"Panel",12,8));
        }
        if(rows.Length>8)
        {
            var prev=Btn("←",()=>{t.HistoryPage--;TestRender(true);});
            var next=Btn("→",()=>{t.HistoryPage++;TestRender(true);});
            prev.IsEnabled=t.HistoryPage>0;next.IsEnabled=(t.HistoryPage+1)*8<rows.Length;
            panel.Children.Add(Row(prev,Space(10),Text($"{t.HistoryPage+1} / {(rows.Length+7)/8}",14,"Soft"),Space(10),next));
        }
    }

    internal void ShowTestResult(MouseTestResult a,MouseTestResult? b)
    {
        var content=Stack();
        void Header(MouseTestResult item,string letter)=>content.Children.Add(Text(letter+"    "+item.Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss")+
            "    ·    "+item.Device,14,"Soft",true,8));
        Header(a,"A");
        if(b!=null)
        {
            Header(b,"B");
            content.Children.Add(Text(T("Разница  B − A","Difference  B − A"),13,"Muted",false,10));
        }
        void Metric(string label,Func<MouseTestResult,double?> get,string format="0.##")
        {
            var first=get(a);
            var second=b==null?null:get(b);
            string number=first?.ToString(format)??"—";
            if(b!=null)
            {
                var delta=second-first;
                number+="     →     "+(second?.ToString(format)??"—")+"      ("+(delta>0?"+":"")+(delta?.ToString(format)??"—")+")";
            }
            content.Children.Add(Box(Split(Text(label,14,"Soft"),Text(number,14,"Ink",true)),11,"Base",8,5));
        }
        Metric(T("Время, с","Duration, s"),x=>x.Seconds);
        if(a.Polling!=null)
        {
            Metric(T("Средняя, Гц","Average, Hz"),x=>x.Polling!.AverageHz);
            Metric(T("Последние 100 мс, Гц","Final 100 ms, Hz"),x=>x.Polling!.CurrentHz);
            Metric(T("Минимум, Гц","Min, Hz"),x=>x.Polling!.MinimumHz);
            Metric(T("Максимум, Гц","Max, Hz"),x=>x.Polling!.MaximumHz);
            Metric(T("Интервал, мс","Interval, ms"),x=>x.Polling!.IntervalMs,"0.000");
            Metric(T("События","Events"),x=>x.Polling!.Events);
            foreach(var item in b==null?new[]{a}:new[]{a,b})
            {
                var chart=new RatePlot((int)item.Seconds){Height=142};
                chart.Show(item.Polling!.SamplesHz);
                content.Children.Add(Text(item==a?"A":"B",14,"Accent",true));
                content.Children.Add(chart);
            }
        }
        else if(a.Dpi!=null)
        {
            Metric(T("Номинал DPI","Nominal DPI"),x=>x.Dpi!.Nominal);
            Metric(T("Путь, см","Distance, cm"),x=>x.Dpi!.DistanceCm);
            Metric(T("Отсчёты","Counts"),x=>x.Dpi!.Counts);
            Metric(T("Измерено, DPI","Measured DPI"),x=>x.Dpi!.Measured);
            Metric(T("Отклонение, %","Deviation, %"),x=>x.Dpi!.DeviationPercent);
        }
        else
        {
            bool clicks=a.Kind==MouseTestKind.DoubleClick;
            if(clicks)
            {
                Metric(T("Порог, мс","Threshold, ms"),x=>x.Buttons!.ThresholdMs);
                Metric(T("Быстрые повторы","Fast repeats"),x=>x.Buttons!.Fast.Sum());
            }
            else
            {
                Metric(T("Колесо","Scroll events"),x=>x.Buttons!.WheelEvents);
                Metric("↑",x=>x.Buttons!.Up);Metric("↓",x=>x.Buttons!.Down);
                Metric("←",x=>x.Buttons!.Left);Metric("→",x=>x.Buttons!.Right);
            }
            for(int i=0;i<5;i++)
            {
                Metric(macros.ButtonName(i)+" ↓",x=>x.Buttons!.Downs[i]);
                Metric(macros.ButtonName(i)+" ↑",x=>x.Buttons!.Ups[i]);
                if(clicks)Metric(macros.ButtonName(i)+T(" · повторы"," · repeats"),x=>x.Buttons!.Fast[i]);
            }
        }
        HubDialog.Show(this,TestName(a.Kind),content,"OK",width:550);
    }
}
