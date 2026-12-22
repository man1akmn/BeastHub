using BeastHub.Core;
using BeastHub.Devices;

namespace BeastHub.Devices.Tests;

public sealed class DeviceTests
{
    [Fact]
    public void DiscoveryRequiresExactCollection()
    {
        var good = new Collection(0x36A7, 0xA880, true, 0xFFFF0000, 0, 0, 65, 0);
        Assert.Equal(Link.Wireless, BeastDiscovery.Identify(good));
        Assert.Equal(Link.Wired, BeastDiscovery.Identify(good with { ProductId = 0xA881 }));
        foreach (var bad in new[]
        {
            good with { VendorId = 1 }, good with { ProductId = 0xA882 }, good with { ProductId = 0xB880 },
            good with { Usage = 0xFFFF0001 }, good with { FeatureLength = 513 }, good with { ReportId = 1 },
            good with { IsInterface2 = false }, good with { InputLength = 9 }, good with { OutputLength = 1 }
        }) Assert.Equal(Link.Unknown, BeastDiscovery.Identify(bad));
    }

    [Fact]
    public async Task UnknownAndMissingDevicesReceiveNothing()
    {
        var hid = new RecordedReceiver { Link = Link.Unknown };
        using var device = hid.Create();
        Assert.Equal(DeviceStatus.Unsupported, (await device.ReadAsync(default)).Status);
        hid.Link = Link.Disconnected;
        Assert.Equal(DeviceStatus.Offline, (await device.ReadAsync(default)).Status);
        Assert.Equal(0, hid.Exchanges);
    }

    [Fact]
    public async Task ParsesRealReceiverCapture()
    {
        var hid = new RecordedReceiver();
        using var device = hid.Create();
        var state = await device.ReadAsync(default);
        Assert.Equal(DeviceStatus.Ready, state.Status);
        Assert.Equal(55, state.Battery);
        Assert.Equal("1.0.2.7", state.Firmware);
        Assert.Equal(Features.All, state.Readable);
        Assert.Equal(800, state.Settings!.Dpi);
        Assert.Equal(2000, state.Settings.PollingRate);
        Assert.Equal(2, state.Settings.LiftOffMm);
        Assert.Equal(1, state.Settings.SleepMinutes);
        Assert.Equal([400, 800, 1200, 1600, 6400, 30000], state.Settings.Stages);
        Assert.Equal(MouseSettings.StandardButtons, state.Settings.Buttons);
        Assert.Empty(hid.Writes);
    }

    [Theory]
    [InlineData("02020083", "00A00002020083", DeviceStatus.Sleeping)]
    [InlineData("02020083", "00A100020200830065", DeviceStatus.Error)]
    [InlineData("02020083", "00A100020200840032", DeviceStatus.Busy)]
    [InlineData("02020083", "00A100020100830032", DeviceStatus.Error)]
    [InlineData("02100081", "00A1000206008101000207A884", DeviceStatus.Unsupported)]
    [InlineData("0202018001", "00A100020201800111", DeviceStatus.Error)]
    [InlineData("0202018201", "00A100020201820107", DeviceStatus.Error)]
    [InlineData("020A01810106", "00A100021A01810102", DeviceStatus.Error)]
    [InlineData("0202018901", "00A1000202018901FF", DeviceStatus.Error)]
    public async Task RejectsMalformedOrIncompatibleFrames(string query, string reply, DeviceStatus expected)
    {
        var hid = new RecordedReceiver();
        hid.Captures[query] = reply;
        using var device = hid.Create();
        Assert.Equal(expected, (await device.ReadAsync(default)).Status);
        Assert.Empty(hid.Writes);
    }

    [Fact]
    public void TruncatedResponseAndUnknownCommandAreRejected()
    {
        Assert.Throws<DeviceProblem>(() => Request.Read(Field.Battery).Validate(new byte[64]));
        Assert.Throws<DeviceProblem>(() => Request.Write(Field.Firmware, 1, MouseSettings.Default));
        Assert.Throws<DeviceProblem>(() => Request.Read((Field)999, 1));
        Assert.Throws<DeviceProblem>(() => Request.Write(Field.Button, 1, MouseSettings.Default, 6));
    }

    [Theory]
    [InlineData(Features.Polling, "000000020201000101")]
    [InlineData(Features.Dpi, "000000021A01010106019001900352035204B004B0064006401900190075307530")]
    public async Task ChangesVerifiedAfterBackupThenOriginalRestored(Features feature, string bytes)
    {
        var hid = new RecordedReceiver();
        using var device = hid.Create();
        var original = (await device.ReadAsync(default)).Settings!;
        var edit = original.Copy() with { PollingRate = 1000 };
        edit.Stages[1] = 850;
        var result = await device.ApplyAsync(edit, feature, default);
        Assert.Equal(DeviceStatus.Ready, result.Status);
        Assert.Equal(800, Assert.Single(hid.Backups).State.Settings!.Dpi);
        Assert.Equal(bytes.PadRight(130, '0'), Convert.ToHexString(Assert.Single(hid.Writes)));
        Assert.Equal(feature == Features.Polling ? 1000 : 2000, result.Settings!.PollingRate);
        Assert.Equal(feature == Features.Dpi ? 850 : 800, result.Settings.Dpi);
        var restored = await device.ApplyAsync(original, feature, default);
        Assert.Equal(DeviceStatus.Ready, restored.Status);
        Assert.Equal(800, restored.Settings!.Dpi);
        Assert.Equal(2000, restored.Settings.PollingRate);
        Assert.Equal(2, hid.Writes.Count);
    }

    [Fact]
    public async Task ValidatesEntireBatchBeforeSending()
    {
        var hid = new RecordedReceiver();
        using var device = hid.Create();
        var original = (await device.ReadAsync(default)).Settings!;
        foreach (var invalid in new[]
        {
            original with { Stages = [801, 900] }, original with { PollingRate = 3000 },
            original with { Buttons = ["Left", "Right", "Key:Unknown", "Back", "Forward"] },
            original with { Buttons = ["Right", "Left", "Middle", "Back", "Forward"] },
            original with { Buttons = ["Left", "Left", "Middle", "Back", "Forward"] }
        })
        {
            await device.ReadAsync(default);
            Assert.Equal(DeviceStatus.Unsupported,
                (await device.ApplyAsync(invalid with { Ripple = true }, Features.All, default)).Status);
        }
        Assert.Empty(hid.Backups);
        Assert.Empty(hid.Writes);
    }

    [Fact]
    public async Task RestrictsWiredPolling()
    {
        var hid = new RecordedReceiver { Link = Link.Wired };
        hid.Captures["0202018001"] = "00A100020201800101";
        using var device = hid.Create();
        var state = await device.ReadAsync(default);
        Assert.Equal([125, 250, 500, 1000], state.Rates!);
        Assert.Equal(DeviceStatus.Unsupported,
            (await device.ApplyAsync(state.Settings! with { PollingRate = 2000 }, Features.Polling, default)).Status);
        Assert.Empty(hid.Writes);
    }

    [Fact]
    public async Task UnknownFirmwareDoesNotAllowChanges()
    {
        var hid = new RecordedReceiver();
        hid.Captures["02100081"] = "00A1000206008101000210A881";
        using var device = hid.Create();
        var state = await device.ReadAsync(default);
        Assert.Equal(Features.None, state.Writable);
        Assert.Equal(DeviceStatus.Unsupported,
            (await device.ApplyAsync(MouseSettings.Default, Features.Polling, default)).Status);
        Assert.Empty(hid.Writes);
    }

    [Fact]
    public async Task ProtectsAgainstStaleSnapshotOrExternalWrite()
    {
        var hid = new RecordedReceiver();
        using var device = hid.Create();
        await device.ReadAsync(default);
        hid.Captures["0202018001"] = "00A100020201800140";
        Assert.Equal(DeviceStatus.Busy,
            (await device.ApplyAsync(MouseSettings.Default, Features.Polling, default)).Status);
        Assert.Empty(hid.Writes);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task NeverAcceptsMissingAckOrInconsistentReadBack(bool dropAck, bool ignore)
    {
        var hid = new RecordedReceiver { DropAck = dropAck, IgnoreWrites = ignore };
        using var device = hid.Create();
        await device.ReadAsync(default);
        var result = await device.ApplyAsync(MouseSettings.Default, Features.Polling, default);
        Assert.Equal(DeviceStatus.Unconfirmed, result.Status);
        Assert.Equal(ignore ? 2000 : 1000, result.Settings!.PollingRate);
        Assert.Single(hid.Writes);
    }

    [Fact]
    public async Task ValidAckAndDelayedReadbackDoNotResendWrite()
    {
        var hid = new RecordedReceiver { FirstReadIsStale = true };
        using var device = hid.Create();
        await device.ReadAsync(default);
        var result = await device.ApplyAsync(MouseSettings.Default, Features.Polling, default);
        Assert.Equal(DeviceStatus.Ready, result.Status);
        Assert.Equal(1000, result.Settings!.PollingRate);
        Assert.Single(hid.Writes);
    }

    [Theory]
    [InlineData(1000, "00A100020201000101000000000000")]
    [InlineData(2000, "00A100020201000120000000000000")]
    public void ValidatesCapturedPollingAcks(int rate, string captured)
    {
        var packet = Request.Write(Field.Polling, 1, MouseSettings.Default with { PollingRate = rate });
        packet.Validate(Convert.FromHexString(captured.PadRight(130, '0')));
    }

    [Fact]
    public void ValidatesCaptured850DpiAck()
    {
        const string captured = "00A100021A01010106019001900352035204B004B0064006401900190075307530";
        var settings = new MouseSettings([400, 850, 1200, 1600, 6400, 30000], 1, 2000);
        var packet = Request.Write(Field.Stages, 1, settings);
        byte[] response = Convert.FromHexString(captured.PadRight(130, '0'));
        packet.Validate(response);
        Assert.Equal(packet.Encode()[2..33], response[2..33]);
    }

    [Fact]
    public async Task ChangedUnrelatedParameterInvalidatesFullVerification()
    {
        var hid = new RecordedReceiver();
        using var device = hid.Create();
        await device.ReadAsync(default);
        hid.OnExchange = () =>
        {
            if (hid.Writes.Count != 0) hid.Captures["0202008801"] = "00A100020200880103";
            return Task.CompletedTask;
        };
        var result = await device.ApplyAsync(MouseSettings.Default, Features.Polling, default);
        Assert.Equal(DeviceStatus.Unconfirmed, result.Status);
        Assert.Equal(1000, result.Settings!.PollingRate);
        Assert.Equal(3, result.Settings.DebounceMs);
        Assert.Single(hid.Writes);
    }

    [Fact]
    public async Task UnsupportedMappingsCannotBeOverwritten()
    {
        var hid = new RecordedReceiver();
        hid.Captures["020F0380010400FF0A"] = "00A100020F0380010400100101";
        using var device = hid.Create();
        var state = await device.ReadAsync(default);
        Assert.Equal(DeviceStatus.Ready, state.Status);
        Assert.False(state.Readable.HasFlag(Features.Buttons));
        Assert.False(state.Writable.HasFlag(Features.Buttons));
        var result = await device.ApplyAsync(MouseSettings.Default, Features.Buttons, default);
        Assert.Equal(DeviceStatus.Unsupported, result.Status);
        Assert.Empty(hid.Writes);
    }

    [Fact]
    public async Task EqualSettingsRequireNoBackupOrWrite()
    {
        var hid = new RecordedReceiver();
        using var device = hid.Create();
        var state = await device.ReadAsync(default);
        var result = await device.ApplyAsync(state.Settings!, Features.All, default);
        Assert.Equal(DeviceStatus.Ready, result.Status);
        Assert.Empty(hid.Writes);
        Assert.Empty(hid.Backups);
    }

    [Fact]
    public async Task FailedBackupPreventsAnyWrites()
    {
        var hid = new RecordedReceiver();
        using var device = new BeastXMaxDevice(hid, _ => throw new IOException(), TimeSpan.FromSeconds(2));
        await device.ReadAsync(default);
        Assert.Equal(DeviceStatus.Error,
            (await device.ApplyAsync(MouseSettings.Default, Features.Polling, default)).Status);
        Assert.Empty(hid.Writes);
    }

    [Fact]
    public async Task DisconnectStopsRemainingWritesThenReenumerates()
    {
        var hid = new RecordedReceiver { DisconnectOnWrite = true };
        using var device = hid.Create();
        await device.ReadAsync(default);
        Assert.Equal(DeviceStatus.Error, (await device.ApplyAsync(MouseSettings.Default, Features.All, default)).Status);
        Assert.Single(hid.Writes);
        Assert.Equal(DeviceStatus.Offline, (await device.ReadAsync(default)).Status);
        hid.Link = Link.Wireless;
        Assert.Equal(DeviceStatus.Ready, (await device.ReadAsync(default)).Status);
    }

    [Fact]
    public async Task SerializedAndCancelableEvenDuringBlockedHidCall()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hid = new RecordedReceiver { OnExchange = () => gate.Task };
        using var device = hid.Create(150);
        try
        {
            Assert.Equal(DeviceStatus.Timeout, (await device.ReadAsync(default)).Status);
            Assert.Equal(DeviceStatus.Timeout, (await device.ReadAsync(default)).Status);
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => device.ReadAsync(cancel.Token));
            Assert.Equal(1, hid.Exchanges);
        }
        finally { gate.TrySetResult(); }
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => device.ReadAsync(default)));
        Assert.Equal(0, hid.Overlap);
    }

    [Fact]
    public async Task IndependentAxesAndButtonOrdering()
    {
        var hid = new RecordedReceiver();
        using var device = hid.Create();
        await device.ReadAsync(default);
        var desired = MouseSettings.Default with
        {
            Stages = [600], ActiveStage = 0, YStages = [1000],
            Buttons = ["Dpi", "Right", "Key:Ctrl+Shift+K", "Back", "Left"],
            SleepMinutes = 0, AngleSnap = true, HighPerformance = true, MotionSync = true, Ripple = true,
            LiftOffMm = 0.7
        };
        var result = await device.ApplyAsync(desired, Features.All, default);
        Assert.Equal(DeviceStatus.Ready, result.Status);
        Assert.Equal(desired.Buttons, result.Settings!.Buttons);
        Assert.Equal(desired.YStages, result.Settings.YStages);
        Assert.Equal(new byte[] { 3, 5, 1 }, hid.Writes.Where(p => p[5] == 3).Select(p => p[8]));
        Assert.Equal("000000020703000103000402030E", Convert.ToHexString(hid.Writes[^3][..14]));
    }
}
