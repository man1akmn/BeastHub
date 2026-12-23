using BeastHub.Core;
using System.Xml;

namespace BeastHub.Infrastructure.Tests;

public class LauncherTests : IDisposable
{
    readonly DirectoryInfo dir=Directory.CreateTempSubdirectory("BeastHub-Import-");
    public void Dispose()=>dir.Delete(true);

    LauncherImport Parse(string text,string extension=".xml",MouseSettings? settings=null)
    {
        var path=Path.Combine(dir.FullName,"vendor"+extension);
        File.WriteAllText(path,text);
        var batch=LauncherImport.Read(path,false);
        Assert.Equal(text,File.ReadAllText(path));
        return batch;
    }

    [Fact]
    public void GhubResolvesAssignmentsAndCopiesWithoutActivation()
    {
        var data=Parse("""
            {"cards":{"cards":[
              {"id":"d","mouseSettings":{"dpiTable":{"levels":[400,800,1600],"activeDpi":800},"reportRate":{"value":500}}},
              {"id":"rgb","lighting":{"fixed":{"color":{"r":17,"g":34,"b":51}}}},
              {"id":"m","name":"Tap","macro":{"type":"SEQUENCE","sequence":{"simpleSequence":{"components":[
                  {"keyboard":{"hidUsage":4,"isDown":true}},{"delay":{"durationMs":30}},{"keyboard":{"hidUsage":4}}]}}}},
              {"id":"skip","macro":{"type":"ACTION"}},
              {"id":"stock","readOnly":true,"macro":{"type":"ACTION"}}]},
             "profiles":{"profiles":[{"name":"Game","assignments":[
                {"slotId":"g305_mouse_settings","cardId":"d"},{"slotId":"g305_lighting","cardId":"rgb"}]}]}}
            """,".json");
        var p=Assert.Single(data.Profiles);
        Assert.Equal("Game · g305",p.Name);
        Assert.Equal(800,p.Levels![p.ActiveStage!.Value]);
        Assert.Equal(500,p.Polling);
        Assert.Equal(0x112233,p.Lighting?.Color);
        Assert.Equal(1,data.SkippedMacros);
        var m=Assert.Single(data.Macros);
        Assert.Equal(new[]{65,30,65},m.Actions.Select(a=>a.Value));
        var state=AppState.Create();
        var service=new MigrationService(new CompatibilityEngine());
        var target=new DeviceCapabilities("test","test",new(Link.Wired,DeviceStatus.Ready,Settings:MouseSettings.Default,
            Readable:Features.All,Writable:Features.All,Rates:[500,1000]),50,30000,50,6,MouseSettings.StandardButtons,true);
        var options=new MigrationOptions();
        options.MacroConsent.Add(m.Id);
        var once=service.Prepare(data.Bundle,target,options,state,MacroLibrary.Empty);
        var twice=service.Prepare(data.Bundle,target,options,once.State,once.Library);
        Assert.Single(state.Profiles);
        Assert.Equal(state.ActiveId,twice.State.ActiveId);
        Assert.Equal(state.DefaultId,twice.State.DefaultId);
        Assert.Equal("Game · g305 (2)",twice.State.Profiles[^1].Name);
        Assert.Equal("Tap (2)",twice.Library.Macros[^1].Name);
        Assert.NotEqual(once.Library.Macros[0].Id,twice.Library.Macros[1].Id);
        Assert.Empty(twice.Library.Bindings);
    }

    [Fact]
    public void LgsKeepsEnabledLevelsAndIndependentAxes()
    {
        var data=Parse("""
            <profiles><profile name="Sample">
              <device reportrate="250" anglesnapping="1">
                <dpitable currentindex="2"><dpi x="50" enabled="0"/><dpi x="400"/><dpi x="800" y="900"/></dpitable>
              </device>
              <macro name="A"><multikey><key direction="down" value="A"/><delay milliseconds="50"/>
                <key direction="up" value="A"/></multikey></macro>
            </profile></profiles>
            """);
        var s=Assert.Single(data.Profiles);
        Assert.Equal(800,s.Levels![s.ActiveStage!.Value]);
        Assert.Equal(new[]{400,900},s.YLevels);
        Assert.True(s.AngleSnap);
        Assert.Equal(250,s.Polling);
        Assert.Equal(3,Assert.Single(data.Macros).Actions.Length);
    }

    [Fact]
    public void CorsairPreservesRawDpiAndSeparatesLighting()
    {
        var baseline=MouseSettings.Default with {DpiColors=[1,2,3,4,5,6]};
        var batch=Parse("""
            <cereal><profile><name>Test</name>
              <properties><value0><key>Mouse</key><lighting><polymorphic_name>StaticLighting</polymorphic_name>
                <color>#112233</color></lighting></value0></properties></profile>
              <dpiMode><defaultIndex>Dpi1</defaultIndex><settings><value0><key>Dpi1</key>
                <ptr_wrapper><data><dpiX>2504</dpiX><dpiY>400</dpiY><color>ff00ff00</color></data></ptr_wrapper>
              </value0></settings></dpiMode></cereal>
            """,".cueprofile",baseline);
        var p=Assert.Single(batch.Profiles);
        Assert.Equal(2504,p.Levels![p.ActiveStage!.Value]);
        Assert.Equal(400,p.YLevels![0]);
        Assert.Null(p.Polling);
        Assert.Equal(0x00ff00,p.Colors![0]);
        Assert.Equal(1,baseline.DpiColors![0]);
        Assert.Equal(0x112233,p.Lighting?.Color);
    }

    [Fact]
    public void LgsOnboardReadsModifiersBeforeMainKey()
    {
        var batch=Parse("""
            <obprofiles xmlns="urn:example"><profile name="Onboard">
              <buttons><button name="Copy"><keystroke xmlns="urn:keys"><key value="C"/>
                <modifier value="LCTRL"/></keystroke></button></buttons>
            </profile></obprofiles>
            """,".dat");
        Assert.Equal(new[]{162,67,67,162},Assert.Single(batch.Macros).Actions.Select(a=>a.Value));
    }

    [Fact]
    public void RazerUsesScanCodes()
    {
        var batch=Parse("""
            <Macro><Name>Scan</Name><MacroEvents>
              <MacroEvent><KeyEvent><Makecode>30</Makecode></KeyEvent></MacroEvent>
              <MacroEvent><Delay>40</Delay><KeyEvent><Makecode>30</Makecode><State>1</State></KeyEvent></MacroEvent>
            </MacroEvents></Macro>
            """);
        var macro=Assert.Single(batch.Macros);
        Assert.Equal(MacroActionType.KeyDown,macro.Actions[0].Type);
        Assert.Equal(40,macro.Actions[1].Value);
        Assert.Equal(MacroActionType.KeyUp,macro.Actions[2].Type);
        Assert.True(MacroValidator.IsKey(macro.Actions[0].Value));
    }

    [Fact]
    public void OscarAcceptsLinearStepsOnly()
    {
        LauncherImport Read(string step)=>Parse($"""
            <Root><DefaultMacro><Name>Tap</Name><KeyDown><Syntax>KeyDown 4 1
            {step}
            KeyUp 4 1</Syntax></KeyDown></DefaultMacro></Root>
            """,".amc");
        Assert.Equal(3,Assert.Single(Read("Delay 50 ms").Macros).Actions.Length);
        var skipped=Read("Jump 1");
        Assert.Empty(skipped.Macros);
        Assert.Equal(1,skipped.SkippedMacros);
    }

    [Fact]
    public void SteelSeriesRequiresMouseFields()
    {
        var batch=Parse("""
            {"configurations":[{"name":"Skip","settings":{"color":"#000000"}},
                {"name":"Mouse","settings":{"mouse":{"cpiLevels":[800,1600],"activeCpiIndex":1,
                    "pollingRate":125,"color":"#ff0022"}}}]}
            """,".json");
        Assert.Equal(1,batch.SkippedProfiles);
        var p=Assert.Single(batch.Profiles);
        Assert.Equal(1600,p.Levels![p.ActiveStage!.Value]);
        Assert.Equal(125,p.Polling);
        Assert.Equal(0xff0022,p.Lighting?.Color);
    }

    [Fact]
    public void RivalcfgReadsPresetFormatsAndRejectsMultiZoneColors()
    {
        var batch=Parse("""
            {"default":{"sensitivity1":400,"sensitivity2":800,"color":"#456789","polling_rate":500},
             "Work":{"sensitivity":"1000, 2000","z1_color":"#FF0000","z2_color":"#FFFFFF"}}
            """,".device.json");
        Assert.Equal(0x456789,batch.Profiles[0].Lighting?.Color);
        Assert.Equal(new[]{1000,2000},batch.Profiles[1].Levels);
        Assert.Null(batch.Profiles[1].Lighting?.Color);
    }

    [Fact]
    public void DeviceSnapshotUsesOnlyReadableFields()
    {
        Assert.Throws<InvalidDataException>(()=>VendorFiles.FromDevice(DeviceState.Offline));
        var live=MouseSettings.Default with {PollingRate=500};
        var batch=VendorFiles.FromDevice(new(Link.Wired,DeviceStatus.Ready,Settings:live,Readable:Features.Dpi));
        live.Stages[2]=50;
        var settings=Assert.Single(batch.Data.Profiles);
        Assert.Equal(1600,settings.Levels![settings.ActiveStage!.Value]);
        Assert.Null(settings.Polling);
    }

    [Fact]
    public void InvalidInputsNeverActivatePartialCommands()
    {
        Assert.Throws<InvalidDataException>(()=>Parse("<other/>"));
        Assert.Throws<InvalidDataException>(()=>Parse(string.Concat(Enumerable.Repeat("<a>",100))+
            string.Concat(Enumerable.Repeat("</a>",100))));
        Assert.Throws<XmlException>(()=>Parse("<!DOCTYPE profile [<!ENTITY x 'test'>]><profile/>"));
        Assert.Throws<System.Text.Json.JsonException>(()=>Parse("""{"cards":{},"cards":{}}""",".json"));
        var result=Parse("""
            <profile><device><dpitable><dpi x="-5"/></dpitable></device>
            <macro><multikey><key value="A" direction="up"/></multikey></macro></profile>
            """);
        Assert.Empty(result.Profiles);
        Assert.Empty(result.Macros);
        Assert.Equal(1,result.SkippedMacros);
        Assert.Equal(1,result.SkippedProfiles);
    }

    [Fact]
    public void PreviewMigrationPrefersPreviousPreviewAndPreservesLegacy()
    {
        var previous=new JsonSettingsStorage(Directory.CreateDirectory(Path.Combine(dir.FullName,"preview-0.3")).FullName);
        var original=AppState.Create();
        previous.Save(original);
        new JsonSettingsStorage(dir.FullName).Save(AppState.Create());
        var store=new JsonSettingsStorage(PreviewData.Prepare(false,dir.FullName));
        var active=store.Load().Active;
        Assert.Equal(original.ActiveId,active.Id);
        store.Save(original with {Profiles=[active with {Rgb=0xffffff}]});
        Assert.Equal(0xffffff,store.Load().Active.Rgb);
        Assert.Null(previous.Load().Active.Rgb);
    }
}
