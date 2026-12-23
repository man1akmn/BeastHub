using BeastHub.Core;
namespace BeastHub.Devices.Tests;

public class MigrationTests
{
    static readonly MouseSettings Before=new([400,1200],1,500,true,5,1,true,true,6,false,
        MouseSettings.StandardButtons,DpiColors:[1,2,3,4,5,6]);
    static DeviceCapabilities Target(Link link=Link.Wired,Features mask=Features.All,string firmware="1.0.2.7")=>
        new BeastCapabilities().Describe(new(link,DeviceStatus.Ready,Firmware:firmware,Settings:Before,
            Readable:Features.All,Writable:mask,Rates:[125,250,500,1000,8000],ReceiverFirmware:link==Link.Wireless?firmware:null));
    static UniversalMouseProfile Sample()=>new(Guid.NewGuid(),"Game",new("Test","1"));
    static MigrationReport Analyze(UniversalMouseProfile p,DeviceCapabilities? t=null,MigrationOptions? options=null)=>
        new CompatibilityEngine().Analyze(p,t??Target(),options??new());
    [Fact]
    public void ChangedReceiverOrMemorySlotInvalidatesAnalysis()
    {
        var target=Target(Link.Wireless);
        Assert.False(target.Matches(target.Snapshot with {HardwareProfile=2}));
        var wrong=target.Snapshot with {ReceiverFirmware="unknown"};
        Assert.False(target.Matches(wrong));
        Assert.Equal(Features.None,new BeastCapabilities().Describe(wrong).Available);
    }
    [Fact]
    public void MissingIsNotOff()
    {
        var report=Analyze(Sample() with {MotionSync=false});
        Assert.False(report.Profile!.Settings.MotionSync);
        Assert.True(report.Profile.Settings.Ripple);
        Assert.Equal(Features.MotionSync,report.Mask);
        Assert.Contains(report.Entries,e=>e.Status==Compatibility.Missing && e.Key=="Ripple");
    }
    [Theory]
    [InlineData(2504)]
    [InlineData(30050)]
    [InlineData(25)]
    public void InvalidDpiPreservesTargetAndIndependentRate(int dpi)
    {
        var report=Analyze(Sample() with {Levels=[400,dpi],ActiveStage=1,Polling=1000});
        Assert.Equal(1200,report.Profile!.Settings.Dpi);
        Assert.Equal(1000,report.Profile.Settings.PollingRate);
        Assert.Equal(Features.Polling,report.Mask);
        Assert.Contains(report.Entries,e=>e.Field==Features.Dpi && e.Status==Compatibility.RequiresMapping);
    }
    [Fact]
    public void ReceiverAndFirmwareRestrictTransfer()
    {
        var p=Sample() with {Levels=[400,800],ActiveStage=1,Polling=8000};
        var cable=Analyze(p).Profile!.Settings;
        Assert.Equal(800,cable.Dpi);
        Assert.Equal(500,cable.PollingRate);
        Assert.Equal(8000,Analyze(p,Target(Link.Wireless)).Profile!.Settings.PollingRate);
        Assert.Null(Analyze(p,Target(firmware:"unknown")).Profile);
        Assert.Null(Analyze(p,Target(Link.Wireless,Features.None)).Profile);
        Assert.False(Target().Matches(Target(Link.Wireless).Snapshot));
    }
    [Fact]
    public void ExplicitAlternativesAndCategoryExclusion()
    {
        var p=Sample() with {Levels=[401],Polling=8000};
        var o=new MigrationOptions();
        o.SingleDpi.Add(p.Id,800);
        o.Rates.Add(p.Id,1000);
        var report=Analyze(p,options:o);
        Assert.Equal(800,report.Profile!.Settings.Dpi);
        Assert.Equal(1000,report.Profile.Settings.PollingRate);
        o.Excluded.Add(Category.Performance);
        Assert.Equal(500,Analyze(p,options:o).Profile!.Settings.PollingRate);
    }
    [Fact]
    public void NoFlatteningOrImplicitStageTruncation()
    {
        var p=Sample() with {Levels=[400,800],YLevels=[400,900],ActiveStage=1};
        Assert.Null(Analyze(p,Target(mask:Features.All & ~Features.SeparateAxes)).Profile);
        Assert.Equal(900,Analyze(p).Profile!.Settings.YStages![1]);
        Assert.Null(Analyze(p with {Levels=[100,200,300,400,500,600,700],YLevels=null}).Profile);
        Assert.Null(Analyze(p,Target() with {StageCount=1,Model="Single"}).Profile);
    }
    [Fact]
    public void MoreButtonsThanTargetAndNoAutomaticRemap()
    {
        var buttons=Enumerable.Range(1,12).Select(i=>new UniversalButton("G"+i,"Key:A")).ToArray();
        var p=Sample() with {Buttons=buttons};
        var report=Analyze(p);
        Assert.Null(report.Profile);
        Assert.Equal(12,report.Entries.Count(e=>e.Status==Compatibility.RequiresMapping));
        var options=new MigrationOptions();
        options.Positions[(p.Id,"G7")]="Back";
        Assert.Equal("Key:A",Analyze(p,options:options).Profile!.Settings.Buttons![3]);
        Assert.Equal("Back",Before.Buttons![3]);
        options.Positions[(p.Id,"G8")]="Back";
        Assert.Null(Analyze(p,options:options).Profile);
        Assert.Null(Analyze(p with {Buttons=[new("Left","Dpi")]}).Profile);
    }
    [Fact]
    public void PaletteUsesOnlyExplicitColorsAndRejectsLightingEffects()
    {
        var p=Sample() with {Colors=[null,0xff0000],Lighting=new(0x123456,Mode:"pulse"),SensorMode="vendor"};
        var report=Analyze(p);
        Assert.Equal(new[]{1,0xff0000,3,4,5,6},report.Profile!.Settings.DpiColors);
        Assert.Null(report.Profile.Rgb);
        Assert.Contains(report.Entries,e=>e.Key=="Effect" && e.Status==Compatibility.Unsupported);
        Assert.Contains(report.Entries,e=>e.Status==Compatibility.Converted);
        Assert.Contains(report.Entries,e=>e.Key=="Sensor" && e.Status==Compatibility.Unknown);
    }
    [Fact]
    public void DuplicateModesProtectActiveAndUnrelatedProfiles()
    {
        var state=AppState.Create();
        var existing=new ProfileService().Create(state,"Game") with {ActiveId=state.ActiveId};
        var p=Sample() with {Polling=1000};
        var service=new MigrationService(new());
        MigrationResult Run(DuplicateMode mode,string name="Game")=>service.Prepare(new(1,[p with {Name=name}],[]),
            Target(),new(){Duplicates=mode},existing,MacroLibrary.Empty);
        Assert.Equal(0,Run(DuplicateMode.Skip).Included);
        Assert.Equal("Game (2)",Run(DuplicateMode.Rename).State.Profiles[^1].Name);
        var replaced=Run(DuplicateMode.Replace);
        Assert.Equal(2,replaced.State.Profiles.Length);
        Assert.Equal(existing.Profiles[^1].Id,replaced.State.Profiles[^1].Id);
        Assert.Equal(0,Run(DuplicateMode.Replace,state.Active.Name).Included);
    }
}
