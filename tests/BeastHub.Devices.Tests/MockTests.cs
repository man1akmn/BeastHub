using BeastHub.Devices;
using BeastHub.Core;
using Xunit;

namespace BeastHub.Devices.Tests;

public class MockTests
{
    [Fact]
    public async Task IsolatedDemo()
    {
        using var demo = new MockMouseDevice();
        var state = await demo.ReadAsync(default);
        Assert.Equal(84, state.Battery);
        Assert.Equal(Link.Wireless, state.Connection);
        Assert.Equal(800, state.Settings!.Dpi);
        Assert.Equal(4000, state.Settings.PollingRate);
        state.Settings.Stages[1] = 50;
        Assert.Equal(800, (await demo.ReadAsync(default)).Settings!.Dpi);
        var next = await demo.ApplyAsync(MouseSettings.Default, Features.Polling, default);
        Assert.Equal(1000, next.Settings!.PollingRate);
        Assert.Equal(800, next.Settings.Dpi);
        Assert.Equal(state.Settings.DpiColors,next.Settings.DpiColors);
        Assert.Equal(Features.Dpi | Features.DpiColors, SettingsMerge.Differences(next.Settings, MouseSettings.Default));
    }

    [Fact]
    public void RejectsInvalidAndCancelledWork()
    {
        using var demo = new MockMouseDevice();
        Assert.Throws<ArgumentException>(() => { _ = demo.ApplyAsync(new([4], 0, 1000), Features.Dpi, default); });
        Assert.Throws<OperationCanceledException>(() => { _ = demo.ReadAsync(new CancellationToken(true)); });
        demo.Dispose();
        Assert.Throws<ObjectDisposedException>(() => { _ = demo.ReadAsync(default); });
    }
}
