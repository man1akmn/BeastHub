using BeastHub.Core;
using BeastHub.Devices;

namespace BeastHub.Devices.Tests;

public class ColorTests
{
    [Fact]
    public async Task ChangesOnlyOneRgbTripleAndVerifiesReadback()
    {
        var hid=new RecordedReceiver();
        using var device=hid.Create();
        var original=(await device.ReadAsync(default)).Settings!;
        var edit=original.Copy();
        edit.DpiColors![0]=0xff8000;
        Assert.Equal(0xff0000,original.DpiColors![0]);
        Assert.Equal(Features.DpiColors,SettingsMerge.Differences(original,edit));
        var after=await device.ApplyAsync(edit,Features.DpiColors,default);
        Assert.Equal(DeviceStatus.Ready,after.Status);
        Assert.Equal(Features.None,SettingsMerge.Differences(edit,after.Settings!));
        var frame=Assert.Single(hid.Writes);
        Assert.Equal("0000000213020101FF8000",Convert.ToHexString(frame[..11]));
        Assert.Equal(original.DpiColors[1..],after.Settings!.DpiColors![1..]);
        Assert.Equal(Features.None,SettingsMerge.Differences(original,hid.Backups.Single().State.Settings!));
    }

    [Fact]
    public async Task RejectedPaletteLeavesOrdinaryDpiAvailable()
    {
        var hid=new RecordedReceiver();
        hid.Captures["0213028101"]="00A100020202810100";
        using var device=hid.Create();
        var result=await device.ReadAsync(default);
        Assert.Equal(DeviceStatus.Ready,result.Status);
        Assert.True(result.Writable.HasFlag(Features.Dpi));
        Assert.False(result.Writable.HasFlag(Features.DpiColors));
        Assert.Null(result.Settings!.DpiColors);
    }

    [Fact]
    public void OldProfilesPreserveExistingPaletteAndInvalidColorsAreRejected()
    {
        var original=MouseSettings.Default with { DpiColors=[1,2,3,4,5,6] };
        Assert.Equal(original.DpiColors,SettingsMerge.Combine(original,MouseSettings.Default,Features.All).DpiColors);
        Assert.Throws<ArgumentException>(()=>ProfileValidator.Validate(original with {DpiColors=[1]}));
        Assert.Throws<ArgumentException>(()=>ProfileValidator.Validate(original with {DpiColors=[1,2,3,4,5,0x1000000]}));
    }
}
