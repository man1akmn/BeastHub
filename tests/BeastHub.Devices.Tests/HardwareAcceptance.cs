#if BEAST_HARDWARE
using System.Text.Json;
using BeastHub.Core;
using BeastHub.Devices;
using Xunit.Abstractions;

namespace BeastHub.Devices.Tests;

// Excluded from ordinary builds. Requires explicit consent, a separate build switch,
// a process-local opt-in and the known 1.0.2.7 radio pair with the original settings.
public sealed class HardwareAcceptance(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Hardware")]
    public async Task RoundTrip()
    {
        string? selected = Environment.GetEnvironmentVariable("BEASTHUB_CONFIRMED_TEST");
        Assert.True(selected is "dpi" or "polling" or "both", "No explicit authorization. Hardware test blocked.");
        var discovery = new TraceDiscovery(output);
        using var receiver = new BeastXMaxDevice(discovery, BeastXMaxDevice.SaveBackup, TimeSpan.FromSeconds(15));
        var initial = await receiver.ReadAsync(default);
        Assert.True(Compatible(initial), $"Incompatible receiver or mouse ({initial.Status}).");
        MouseSettings original = initial.Settings!.Copy();
        Assert.Equal(800, original.Dpi);
        Assert.Equal(2000, original.PollingRate);
        Assert.Null(original.YStages);

        if (selected is "dpi" or "both")
        {
            var changed = original.Copy();
            changed.Stages[original.ActiveStage] = 850;
            await Check(Features.Dpi, changed);
        }
        if (selected is "polling" or "both")
            await Check(Features.Polling, original with { PollingRate = 1000 });

        async Task Check(Features feature, MouseSettings wanted)
        {
            var before = await receiver.ReadAsync(default);
            Assert.True(Equal(before, original), "Settings changed before test. Write blocked.");
            discovery.Allow(feature, wanted);
            DeviceState applied, separate, restored;
            try
            {
                applied = await receiver.ApplyAsync(wanted, feature, default);
                output.WriteLine($"Apply status = {applied.Status}.");
                separate = await receiver.ReadAsync(default);
                output.WriteLine($"Independent read = {separate.Status}, matches target = {Equal(separate, wanted)}.");
            }
            finally
            {
                discovery.Block();
                var live = await receiver.ReadAsync(default);
                if (Equal(live, wanted))
                {
                    discovery.Allow(feature, original);
                    restored = await receiver.ApplyAsync(original, feature, default);
                    discovery.Block();
                    output.WriteLine($"Restore status = {restored.Status}.");
                }
                else restored = live;
                var after = await receiver.ReadAsync(default);
                output.WriteLine($"Verification = {after.Status}, matches original = {Equal(after, original)}.");
                Assert.True(Equal(after, original), "Check the device and the snapshot in BeastHub/Backups.");
            }
            Assert.True(Equal(applied, wanted), "Change not confirmed.");
            Assert.True(Equal(separate, wanted), "Independent verification failed.");
            Assert.True(Equal(restored, original), "Restoration not acknowledged.");
        }
    }

    private static bool Compatible(DeviceState state) => state is
    {
        Status: DeviceStatus.Ready, Firmware: "1.0.2.7", Connection: Link.Wireless,
        Settings: not null, Writable: Features.All
    };

    private static bool Equal(DeviceState state, MouseSettings expected) =>
        Compatible(state) && JsonSerializer.Serialize(state.Settings) == JsonSerializer.Serialize(expected);

    private sealed class TraceDiscovery(ITestOutputHelper output) : IDeviceDiscoveryService
    {
        private byte[]? _allowed;
        public void Allow(Features feature, MouseSettings settings) =>
            _allowed = Request.Write(feature == Features.Polling ? Field.Polling : Field.Stages, 1, settings).Encode();
        public void Block() => _allowed = null;

        public Endpoint? Find()
        {
            var endpoint = new BeastDiscovery().Find();
            if (endpoint?.Connection != Link.Wireless) return null;
            return new(Link.Wireless, () => new TraceTransport(endpoint.Open(), this, output));
        }

        private sealed class TraceTransport(IHidTransport inner, TraceDiscovery guard,
            ITestOutputHelper output) : IHidTransport
        {
            public void Dispose() => inner.Dispose();
            public async Task<byte[]> ExchangeAsync(Request request, CancellationToken token)
            {
                if (request.IsWrite)
                {
                    byte[]? allowed = Interlocked.Exchange(ref guard._allowed, null);
                    if (allowed == null || !request.Encode().SequenceEqual(allowed))
                        throw new DeviceProblem(DeviceStatus.Unsupported);
                }
                byte[] response = await inner.ExchangeAsync(request, token);
                if (request.Field is Field.Polling or Field.Stages)
                    output.WriteLine($"{(request.IsWrite ? "ACK" : "READ")} {request.Field} " +
                                     Convert.ToHexString(response[..(request.Field == Field.Stages ? 33 : 9)]));
                try { request.Validate(response); }
                catch (DeviceProblem problem)
                {
                    output.WriteLine($"{request.Field} rejection: {problem.Status}, header {Convert.ToHexString(response[..7])}.");
                    throw;
                }
                return response;
            }
        }
    }
}
#endif
