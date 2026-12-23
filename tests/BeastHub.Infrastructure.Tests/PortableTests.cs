using BeastHub.Core;
using System.Text.Json;
namespace BeastHub.Infrastructure.Tests;

public class PortableTests : IDisposable
{
    readonly DirectoryInfo root=Directory.CreateTempSubdirectory("BH5-");
    readonly ImporterRegistry registry=new();
    string FileName(string name)=>Path.Combine(root.FullName,name);
    public void Dispose()=>root.Delete(true);

    [Fact]
    public void BackupRoundTripRechecksTargetAndRequiresConsentForBindings()
    {
        var state=AppState.Create(true);
        var now=DateTimeOffset.UtcNow;
        var macro=new Macro(Guid.NewGuid(),"Tap",now,now,[new(MacroActionType.KeyDown,65),new(MacroActionType.KeyUp,65)]);
        var lib=new MacroLibrary([macro],[new(state.ActiveId,3,macro.Id)]);
        string path=FileName("all.bhprofile");
        PortableFormat.Save(path,UniversalBundle.Export(state,lib));
        var original=File.ReadAllBytes(path);
        var copy=registry.Read(path,true).Data;
        Assert.Equal(2,copy.Profiles.Length);
        var target=new DeviceCapabilities("test","limited",new(Link.Wired,DeviceStatus.Ready,Settings:MouseSettings.Default,
            Readable:Features.All,Writable:Features.All,Rates:[500,1000]),50,30000,50,6,MouseSettings.StandardButtons,true);
        var service=new MigrationService(new CompatibilityEngine());
        var next=AppState.Create();
        var options=new MigrationOptions();
        var a=service.Prepare(copy,target,options,next,MacroLibrary.Empty);
        Assert.Empty(a.Library.Macros);
        Assert.Empty(a.Library.Bindings);
        Assert.Equal(1000,a.State.Profiles[^1].Settings.PollingRate);
        Assert.Contains(a.Entries,e=>e.Status==Compatibility.SoftwareOnly);
        options.MacroConsent.Add(macro.Id);
        var b=service.Prepare(copy,target,options,next,MacroLibrary.Empty);
        var binding=Assert.Single(b.Library.Bindings);
        Assert.Equal(Assert.Single(b.Library.Macros).Id,binding.MacroId);
        Assert.Equal(b.State.Profiles[^1].Id,binding.ProfileId);
        Assert.NotEqual(state.ActiveId,binding.ProfileId);
        Assert.Equal(next.ActiveId,b.State.ActiveId);
        Assert.Equal(original,File.ReadAllBytes(path));
        Assert.Empty(UniversalBundle.Export(state,lib,state.DefaultId).Macros);
    }
    [Fact]
    public void UnknownVersionBadReferenceAndUnknownMembersFailClosed()
    {
        var p=new UniversalMouseProfile(Guid.NewGuid(),"Demo",new("BH","1"));
        Assert.Throws<InvalidDataException>(()=>PortableFormat.Validate(new(4,[p],[])));
        Assert.Throws<InvalidDataException>(()=>PortableFormat.Validate(new(1,[p,p],[])));
        Assert.Throws<InvalidDataException>(()=>PortableFormat.Validate(new(1,[p with {Buttons=[new("Back",MacroId:Guid.NewGuid())]}],[])));
        Assert.Throws<InvalidDataException>(()=>PortableFormat.Validate(new(1,[p with {Levels=[800],ActiveStage=1}],[])));
        var path=FileName("invalid.bhprofile");
        File.WriteAllText(path,"""{"version":1,"profiles":[],"macros":[],"script":"ignored"}""");
        Assert.Throws<JsonException>(()=>registry.Read(path,false));
        using(var stream=File.Create(path))stream.SetLength(33*1024*1024);
        Assert.Throws<InvalidDataException>(()=>registry.Read(path,true));
    }
    [Fact]
    public void GhubMultipleDevicesAndMacroSlotKeepTheirIdentity()
    {
        var path=FileName("settings.json");
        File.WriteAllText(path,"""
            {"last_run_version":"2026.3.880543","cards":{"cards":[
            {"id":"a","mouseSettings":{"dpiTable":{"activeDpi":800,"levels":[400,800],"shiftDpi":400},"reportRate":{"value":1000}}},
            {"id":"b","mouseSettings":{"dpiTable":{"activeDpi":1600,"levels":[1600]}}},
            {"id":"m","name":"Tap","macro":{"type":"KEYSTROKE","keystroke":{"code":4}}}]},
            "profiles":{"profiles":[{"name":"Game","assignments":[{"slotId":"g305_mouse_settings","cardId":"a"},
            {"slotId":"g305_g4_m1","cardId":"m"},{"slotId":"other_mouse_settings","cardId":"b"}]}]}}
            """);
        var data=registry.Read(path,true).Data;
        Assert.Equal(2,data.Profiles.Length);
        var p=data.Profiles[0];
        Assert.Equal("g305",p.Origin.Model);
        Assert.Equal("2026.3.880543",p.Origin.Version);
        Assert.Equal(800,p.Levels![p.ActiveStage!.Value]);
        Assert.Equal(1000,p.Polling);
        Assert.Equal(400,p.ShiftDpi);
        Assert.Equal(Assert.Single(data.Macros).Id,p.Buttons![0].MacroId);
        Assert.Null(data.Profiles[1].Buttons);
        Assert.Null(data.Profiles[1].Polling);
    }
    [Fact]
    public void RedragonAndFolderDetection()
    {
        string path=FileName("F13.MSMACRO");
        File.WriteAllText(path,"""
            [Setting]
            DefaultDelay=10
            DelayType=0
            LoopType=0
            LoopTime=1
            Count=2
            Map_0=132
            DataH_0=0
            DataL_0=104
            Map_1=4
            DataH_1=0
            DataL_1=104
            """);
        File.WriteAllText(FileName("ignore.exe"),"ignored");
        Assert.Equal(path,Assert.Single(registry.Folder(root.FullName)));
        var m=Assert.Single(registry.Read(path,true).Data.Macros);
        Assert.Equal(new[]{124,10,124},m.Actions.Select(a=>a.Value));
        File.AppendAllText(path,"\nExtra=1");
        Assert.Empty(registry.Read(path,true).Data.Macros);
    }
    [Fact]
    public void BackupPreservesMetadataDisabledFlagsAndUnsupportedSettings()
    {
        var source=new UniversalMouseProfile(Guid.NewGuid(),"Game",new("Vendor","1","Model","1.1"))
        {
            Active=false,Levels=[2504,3200],YLevels=[900,1200],ActiveStage=0,ShiftDpi=500,MotionSync=false,
            Lighting=new(0x446688,false,70,80,"pulse",[new("wheel",0x112233,"static")]),
            AutoSwitch=true,Buttons=[new("G7","Media:Next")]
        };
        var path=FileName("raw.bhprofile");
        PortableFormat.Save(path,new(1,[source],[]));
        var read=Assert.Single(registry.Read(path,true).Data.Profiles);
        Assert.Equal(source.Origin,read.Origin);
        Assert.False(read.MotionSync);
        Assert.Null(read.Sleep);
        Assert.Equal(2504,read.Levels![0]);
        Assert.Equal("pulse",read.Lighting!.Mode);
        Assert.Equal("wheel",read.Lighting.Zones![0].Name);
        Assert.Equal("Media:Next",read.Buttons![0].Action);
    }

    [Fact]
    public void ExistingJsonAndDeviceBackupReadOnly()
    {
        var path=FileName("example.json");
        var store=new JsonSettingsStorage(root.FullName);
        store.Export(path,AppState.Create().Active);
        Assert.Single(registry.Read(path,true).Data.Profiles);
        var state=new DeviceState(Link.Wired,DeviceStatus.Ready,Settings:MouseSettings.Default,Readable:Features.Dpi);
        File.WriteAllText(path,JsonSerializer.Serialize(new{SchemaVersion=1,Snapshot=new{State=state}},
            new JsonSerializerOptions{Converters={new System.Text.Json.Serialization.JsonStringEnumConverter()}}));
        var p=Assert.Single(registry.Read(path,false).Data.Profiles);
        Assert.Null(p.Polling);
        Assert.Equal(4,p.Levels!.Length);
    }
}
