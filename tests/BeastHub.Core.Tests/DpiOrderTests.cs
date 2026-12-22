namespace BeastHub.Core.Tests;

public class DpiOrderTests
{
    [Fact]
    public void AllMovesPreserveActiveLevelAndColorIdentity()
    {
        for(int count=1;count<=6;count++)
        for(int active=0;active<count;active++)
        for(int from=0;from<count;from++)
        for(int to=0;to<count;to++)
        {
            var original=new MouseSettings(Enumerable.Repeat(800,count).ToArray(),active,1000,
                YStages:Enumerable.Range(1,count).Select(x=>x*100).ToArray(),DpiColors:[1,2,3,4,5,6]);
            var expected=Enumerable.Range(1,6).ToList();
            expected.RemoveAt(from);
            expected.Insert(to,from+1);
            var result=DpiOrder.Move(original,from,to);
            Assert.Equal(expected.ToArray(),result.DpiColors);
            Assert.Equal(expected.Take(count).Select(x=>x*100).ToArray(),result.YStages);
            Assert.Equal(active+1,result.DpiColors![result.ActiveStage]);
            Assert.Equal([1,2,3,4,5,6],original.DpiColors!);
            Assert.Equal(Features.None,SettingsMerge.Differences(original,DpiOrder.Move(result,to,from)));
        }
    }

    [Fact]
    public void MoveLastToFirstWithoutPaletteOrSplitAxes()
    {
        var settings=new MouseSettings([800,1600,3200,400],1,1000);
        var moved=DpiOrder.Move(settings,3,0);
        Assert.Equal([400,800,1600,3200],moved.Stages);
        Assert.Equal(1600,moved.Dpi);
        Assert.Null(moved.YStages);
        Assert.Null(moved.DpiColors);
        Assert.Same(settings,DpiOrder.Move(settings,0,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>DpiOrder.Move(settings,4,0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>DpiOrder.Move(settings,0,-1));
    }

    [Fact]
    public void DeleteThenRecreateKeepsColorSlots()
    {
        var settings=new MouseSettings([400,800,1200],0,1000,DpiColors:[1,2,3,4,5,6]);
        var reduced=DpiOrder.RemoveActive(settings);
        Assert.Equal([2,3,1,4,5,6],reduced.DpiColors!);
        var restored=DpiOrder.Move(reduced with { Stages=[800,1200,400], ActiveStage=2 },2,0);
        Assert.Equal(Features.None,SettingsMerge.Differences(settings,restored));
    }
}
