using System.Diagnostics;
using System.Globalization;

namespace BeastHub.App;

internal sealed record InputMouse(nint Handle,string Name);
internal sealed class MouseTestsViewModel(HubViewModel hub,MacrosViewModel macros,MouseTestHistory history)
{
    public MouseTestKind Kind {get;set;}
    public int Duration {get;set;}=10;
    public string Nominal {get;set;}=(hub.Device.Settings?.Dpi??hub.Draft.Dpi).ToString();
    public string Distance {get;set;}="10";
    public string Threshold {get;set;}="50";
    public InputMouse[] Devices {get;private set;}=[];
    public InputMouse? Selected {get;set;}
    public bool HistoryVisible {get;set;}
    public MouseTestResult[] History {get;private set;}=[];
    public MouseTestResult? Saved {get;private set;}
    public Guid? CompareId {get;set;}
    public int HistoryPage {get;set;}
    public bool HistoryFailed {get;private set;}
    public bool Running=>pump!=null;
    public bool Lost=>pump?.Lost==true;
    public MouseTestSession? Session {get;private set;}
    public TestFrame? Frame {get;private set;}
    ITestInputPump? pump;
    internal Func<nint,MouseTestSession,ITestInputPump> CreatePump {get;set;}=(device,session)=>new TestInputPump(device,session);
    internal Func<long> Ticks {get;set;}=Stopwatch.GetTimestamp;
    public void RefreshDevices()
    {
        var list=new List<InputMouse>();
        foreach(var (handle,path) in TestMouseReader.Enumerate())
        {
            var entry=MouseCatalog.Identify(path);
            if(entry?.Id=="320F:5055")continue;
            if(entry?.IsMax==true && path.Contains("&MI_",StringComparison.OrdinalIgnoreCase) &&
                !path.Contains("&MI_00#",StringComparison.OrdinalIgnoreCase))continue;
            string name=entry==null?hub.T("Мышь","Mouse"):entry.Brand+" "+entry.Model;
            string label=name;
            int k=1;
            while(list.Any(x=>x.Name==label))label=name+" #"+(++k);
            list.Add(new(handle,label));
        }
        Devices=list.ToArray();
        var previous=Selected;
        Selected=Devices.FirstOrDefault(x=>x.Handle==previous?.Handle)??
            Devices.FirstOrDefault(x=>x.Name.Contains("BEAST X MAX"))??Devices.FirstOrDefault();
        if(previous!=Selected)ResetReading();
    }

    public void Load()
    {
        try{History=history.Load();HistoryFailed=false;}
        catch(Exception){HistoryFailed=true;History=[];}
    }

    public void ResetReading(){Frame=null;Saved=null;}
    public void Switch(MouseTestKind kind)
    {
        if(Kind!=kind)Frame=null;
        Kind=kind;
        HistoryVisible=false;
    }

    public void Start()
    {
        if(Running || Selected==null || macros.Playing || macros.Recorder.IsRecording || macros.Busy)
            throw new InvalidOperationException();
        int dpi=800,threshold=50;
        double cm=10;
        if(Kind==MouseTestKind.Dpi && (!int.TryParse(Nominal,out dpi) ||
            !double.TryParse(Distance.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out cm)))
            throw new ArgumentException();
        if(Kind==MouseTestKind.DoubleClick && !int.TryParse(Threshold,out threshold))throw new ArgumentException();
        var session=new MouseTestSession(new(Kind,Duration,dpi,cm,threshold),Selected.Name,Stopwatch.Frequency);
        macros.MeasureMouse(true);
        try
        {
            pump=CreatePump(Selected.Handle,session);
            Session=session;
            Frame=null;
            Saved=null;
        }
        catch{macros.MeasureMouse(false);throw;}
    }

    public TestFrame Sample()=>Frame=Session!.Read(Ticks());

    public bool Finish(bool save)
    {
        if(!Running)return false;
        try
        {
            var active=pump!;
            active.Dispose();
            if(!save || active.Lost){Frame=null;return false;}
            var frame=Frame=Sample() with {Pressed=0,FlashMask=0};
            var data=frame.Data;
            if(data.Polling!=null && (!frame.Complete || data.Polling.Events<2) ||
                data.Dpi?.Counts==0 || data.Buttons is {} b && b.Downs.Sum()+b.Ups.Sum()+
                (Kind==MouseTestKind.Buttons?b.WheelEvents:0)==0)return false;
            History=history.Add(data);
            HistoryFailed=false;
            Saved=data;
            HistoryPage=0;
            return true;
        }
        finally
        {
            pump=null;
            Session=null;
            macros.MeasureMouse(false);
        }
    }

    public void Delete(Guid? id)
    {
        if(id==null){history.Clear();History=[];HistoryFailed=false;}
        else History=history.Remove(id.Value);
        if(Saved?.Id==id || id==null){Saved=null;Frame=null;}
        HistoryPage=Math.Min(HistoryPage,Math.Max(0,(History.Length-1)/8));
        CompareId=null;
    }
    public void Export(string path)=>history.Export(path);
}
