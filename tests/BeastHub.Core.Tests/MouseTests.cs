using BeastHub.Core;
namespace BeastHub.Core.Tests;

public class MouseTests
{
    const long Frequency=10_000_000;
    [Theory]
    [InlineData(10,125)]
    [InlineData(15,1000)]
    [InlineData(30,8000)]
    public void PollingUsesFullWindowsAndExcludesTheEndBoundary(int seconds,int hz)
    {
        var test=new MouseTestSession(new(MouseTestKind.Polling,seconds),"Mouse",Frequency);
        test.Begin(0);
        test.Feed(5,new(0,0,1,0));
        test.Feed(6,new(10,10,0,0,true));
        Assert.False(test.Read(Frequency*5).Started);
        long origin=Frequency*7;
        for(int i=0;i<=hz*seconds;i++)test.Feed(origin+i*Frequency/hz,new(2,-1,0,0));
        var frame=test.Read(origin+Frequency*(seconds+5));
        Assert.True(frame.Complete);
        var p=frame.Data.Polling!;
        Assert.Equal(hz*seconds,p.Events);
        Assert.Equal(hz,p.AverageHz);
        Assert.Equal(1000d/hz,p.IntervalMs!.Value,6);
        Assert.Equal(10*seconds,p.SamplesHz.Length);
        Assert.Equal(hz/10*10,p.MinimumHz);
        Assert.Equal((hz+9)/10*10,p.MaximumHz);
    }

    [Fact]
    public void PausesRemainVisibleAndPartialBucketsStayOutOfAverage()
    {
        var test=new MouseTestSession(new(MouseTestKind.Polling),"Mouse",1000);
        for(int i=0;i<100;i++)test.Feed(i,new(1,0,0,0));
        test.Feed(205,new(1,0,0,0));
        var partial=test.Read(220).Data.Polling!;
        Assert.Equal(0,partial.CurrentHz);
        Assert.Equal(500,partial.AverageHz);
        Assert.Equal(101,partial.Events);
        Assert.Equal(new[]{1000,0},partial.SamplesHz);
        var full=test.Read(10000).Data.Polling!;
        Assert.Equal(0,full.MinimumHz);
        Assert.Equal(1000,full.MaximumHz);
        Assert.Equal(10.1,full.AverageHz);
        Assert.Equal(2.05,full.IntervalMs!.Value,8);
    }

    [Fact]
    public void PollingHotPathDoesNotAllocate()
    {
        var test=new MouseTestSession(new(MouseTestKind.Polling,30),"Mouse",Frequency);
        test.Feed(0,new(1,-1,0,0));
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=1;i<240000;i++)test.Feed(i*1250L,new(1,-1,0,0));
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.Equal(0,bytes);
    }

    [Theory]
    [InlineData(480,640,2.54,800,0)]
    [InlineData(-1620,0,5.08,810,1.25)]
    [InlineData(0,790,2.54,790,-1.25)]
    public void DpiUsesNetRelativeDistance(int x,int y,double cm,double dpi,double percent)
    {
        var test=new MouseTestSession(new(MouseTestKind.Dpi,DistanceCm:cm),"Mouse",Frequency);
        test.Begin(0);
        test.Feed(1,new(900,10,0,0,true));
        test.Feed(2,new(8,-5,0,0));
        test.Feed(3,new(x-8,y+5,0,0));
        var measured=test.Read(4).Data.Dpi!;
        Assert.Equal(dpi,measured.Measured,7);
        Assert.Equal(percent,measured.DeviationPercent,7);
    }

    [Fact]
    public void RapidDownRequiresReleaseOfSameButtonWithinInclusiveThreshold()
    {
        var test=new MouseTestSession(new(MouseTestKind.DoubleClick,ThresholdMs:40),"Mouse",1000);
        test.Feed(0,new(0,0,1,0));
        test.Feed(2,new(0,0,1,0));
        test.Feed(3,new(0,0,2,0));
        test.Feed(10,new(0,0,4,0));
        test.Feed(42,new(0,0,1,0));
        test.Feed(44,new(0,0,2,0));
        test.Feed(83,new(0,0,1,0));
        var frame=test.Read(83);
        Assert.Equal(3,frame.Pressed);
        var b=frame.Data.Buttons!;
        Assert.Equal(4,b.Downs[0]);Assert.Equal(2,b.Ups[0]);
        Assert.Equal(1,b.Fast[0]);Assert.Equal(0,b.Fast[1]);
        Assert.Equal(6,frame.Recent.Length);
        Assert.Equal(41d,frame.Recent[0].GapMs);
    }

    [Fact]
    public void FiveButtonsAndBothWheelAxesCountReportsIncludingHighResolutionDeltas()
    {
        var test=new MouseTestSession(new(MouseTestKind.Buttons),"Mouse",1000);
        test.Feed(1,new(0,0,0x155,0));
        Assert.Equal(31,test.Read(1).Pressed);
        test.Feed(2,new(0,0,0x2aa,0));
        test.Feed(3,new(0,0,0x400,15));
        test.Feed(4,new(0,0,0x400,-240));
        test.Feed(5,new(0,0,0x800,-15));
        test.Feed(6,new(0,0,0x800,120));
        var frame=test.Read(300);
        var b=frame.Data.Buttons!;
        Assert.Equal(0,frame.Pressed);Assert.Equal(0,frame.FlashMask);
        Assert.All(b.Downs,n=>Assert.Equal(1,n));
        Assert.All(b.Ups,n=>Assert.Equal(1,n));
        Assert.Equal((1,1,1,1,4,2),(b.Up,b.Down,b.Left,b.Right,b.WheelEvents,frame.LastWheel));
    }

    [Fact]
    public void RejectsInvalidConfiguration()
    {
        var options=new TestOptions(MouseTestKind.Dpi);
        foreach(var bad in new[]{options with {Duration=9},options with {Nominal=0},options with {ThresholdMs=0},
            options with {DistanceCm=double.NaN},options with {DistanceCm=0},options with {ThresholdMs=501}})
            Assert.Throws<ArgumentOutOfRangeException>(()=>new MouseTestSession(bad,"Mouse",Frequency));
    }
}
