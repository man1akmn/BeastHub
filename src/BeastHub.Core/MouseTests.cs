namespace BeastHub.Core;

public enum MouseTestKind { Polling, Dpi, DoubleClick, Buttons }
public sealed record TestOptions(MouseTestKind Kind,int Duration=10,int Nominal=800,double DistanceCm=10,int ThresholdMs=50);
public sealed record PollingMetrics(int Events,int CurrentHz,double AverageHz,int MinimumHz,int MaximumHz,
    double? IntervalMs,int[] SamplesHz);
public sealed record DpiMetrics(int Nominal,double DistanceCm,double Counts,double Measured,double DeviationPercent);
public sealed record ButtonMetrics(int[] Downs,int[] Ups,int[] Fast,int ThresholdMs,int Up,int Down,int Left,int Right)
{
    public int WheelEvents=>Up+Down+Left+Right;
}
public sealed record MouseTestResult(Guid Id,DateTimeOffset Time,MouseTestKind Kind,string Device,double Seconds,
    PollingMetrics? Polling=null,DpiMetrics? Dpi=null,ButtonMetrics? Buttons=null);
public readonly record struct MousePacket(int X,int Y,ushort Flags,short Wheel,bool Absolute=false);
public readonly record struct ButtonEvent(int Index,bool Down,double? GapMs,bool Suspicious);
public sealed record TestFrame(MouseTestResult Data,bool Started,bool Complete,int Pressed,int LastWheel,
    ButtonEvent[] Recent,int FlashMask);

/// <summary>One writer on the input thread. The UI takes independent snapshots at a lower rate.</summary>
public sealed class MouseTestSession
{
    readonly Lock gate=new();
    readonly int[] samples,downs=new int[5],ups=new int[5],fast=new int[5];
    readonly long[] lastDown=[-1,-1,-1,-1,-1],pulse=[-1,-1,-1,-1,-1];
    readonly Queue<ButtonEvent> recent=new(6);
    readonly long frequency;
    readonly string device;
    readonly Guid id=Guid.NewGuid();
    long start=-1,last=-1,dx,dy;
    int count,pressed,wheel,up,down,left,right;
    public TestOptions Options {get;}
    public MouseTestSession(TestOptions options,string device,long frequency)
    {
        if(!Enum.IsDefined(options.Kind) || options.Duration is not (10 or 15 or 30) ||
            options.Nominal is <1 or >100000 || !double.IsFinite(options.DistanceCm) ||
            options.DistanceCm is <0.1 or >1000 || options.ThresholdMs is <1 or >500 ||
            frequency is <1000 or >10000000000 || string.IsNullOrWhiteSpace(device))throw new ArgumentOutOfRangeException();
        Options=options;
        this.device=device;
        this.frequency=frequency;
        samples=new int[10*options.Duration];
    }

    // Polling starts on the first motion report. Other tests start when the reader is ready.
    public void Begin(long ticks)
    {
        lock(gate)if(start<0 && Options.Kind!=MouseTestKind.Polling)start=ticks;
    }

    public void Feed(long ticks,MousePacket packet)
    {
        lock(gate)
        {
            if(ticks<last || ticks<start)return;
            if(Options.Kind is MouseTestKind.Polling or MouseTestKind.Dpi)
            {
                if(packet.Absolute || (packet.X==0 && packet.Y==0))return;
                if(start<0)start=ticks;
                if(Options.Kind==MouseTestKind.Polling)
                {
                    long elapsed=ticks-start;
                    if(elapsed>=Options.Duration*frequency)return;
                    samples[elapsed*10/frequency]+=10;
                    count++;
                    last=ticks;
                }
                else {dx+=packet.X;dy+=packet.Y;}
                return;
            }
            if(start<0)start=ticks;
            int flags=packet.Flags;
            if((flags&0xfff)==0)return;
            last=ticks;
            for(int i=0;i<5;i++)
            {
                int bit=1<<i;
                if((flags&(1<<(2*i)))!=0)
                {
                    double? gap=lastDown[i]<0?null:(ticks-lastDown[i])*1000d/frequency;
                    bool suspect=(pressed&bit)==0 && gap<=Options.ThresholdMs;
                    if(suspect)fast[i]++;
                    downs[i]++;
                    lastDown[i]=pulse[i]=ticks;
                    pressed|=bit;
                    Log(new(i,true,gap,suspect));
                }
                if((flags&(2<<(2*i)))!=0)
                {
                    ups[i]++;
                    pressed&=~bit;
                    Log(new(i,false,null,false));
                }
            }
            if(packet.Wheel==0)return;
            if((flags&0x400)!=0)
            {
                if(packet.Wheel>0){up++;wheel=1;}else{down++;wheel=-1;}
            }
            if((flags&0x800)!=0)
            {
                if(packet.Wheel>0){right++;wheel=2;}else{left++;wheel=-2;}
            }
        }
    }

    void Log(ButtonEvent item)
    {
        if(recent.Count==6)recent.Dequeue();
        recent.Enqueue(item);
    }

    public TestFrame Read(long ticks)
    {
        lock(gate)
        {
            long elapsed=start<0?0:Math.Max(0,Math.Max(ticks,last)-start);
            double seconds=(double)elapsed/frequency;
            var data=new MouseTestResult(id,DateTimeOffset.UtcNow,Options.Kind,device,seconds);
            bool complete=false;
            int flash=0;
            switch(Options.Kind)
            {
                case MouseTestKind.Polling:
                    complete=elapsed>=Options.Duration*frequency;
                    int bins=complete?samples.Length:(int)(elapsed*10/frequency);
                    int[] points=samples[..bins];
                    // Do not mix the partial bucket into the statistics.
                    int events=complete?count:count-samples[bins]/10;
                    data=data with {Seconds=Math.Min(seconds,Options.Duration),
                        Polling=new(count,bins==0?0:points[^1],bins==0?0:events*10d/bins,
                            bins==0?0:points.Min(),bins==0?0:points.Max(),
                            count>1?(last-start)*1000d/frequency/(count-1):null,points)};
                    break;
                case MouseTestKind.Dpi:
                    double length=Math.Sqrt((double)dx*dx+(double)dy*dy);
                    double measured=length/(Options.DistanceCm/2.54);
                    data=data with {Dpi=new(Options.Nominal,Options.DistanceCm,length,measured,
                        (measured-Options.Nominal)*100/Options.Nominal)};
                    break;
                default:
                    for(int i=0;i<5;i++)if(pulse[i]>=0 && ticks-pulse[i]<frequency/7)flash|=1<<i;
                    data=data with {Buttons=new([..downs],[..ups],[..fast],Options.ThresholdMs,up,down,left,right)};
                    break;
            }
            var log=recent.ToArray();
            Array.Reverse(log);
            return new(data,start>=0,complete,pressed,wheel,log,flash);
        }
    }
}
