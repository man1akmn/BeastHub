using System.Buffers.Binary;
using BeastHub.Core;

namespace BeastHub.Devices;

internal sealed record Snapshot(DeviceState State, byte Profile = 0, string? ReceiverFirmware = null);

internal interface IMouseProtocol
{
    Task<Snapshot> ReadAsync();
    Task<DeviceState> ApplyAsync(Snapshot before, MouseSettings desired, Features changes);
}

internal sealed class BeastProtocol(IHidTransport transport, Link link,
    Action<Snapshot> backup, CancellationToken token) : IMouseProtocol
{
    private async Task<byte[]> Exchange(Request request)
    {
        token.ThrowIfCancellationRequested();
        byte[] response = await transport.ExchangeAsync(request, token);
        request.Validate(response);
        return response;
    }

    private static string Version(byte[] reply) => string.Join(".", reply[7..11]);
    private static int Word(byte[] reply, int offset) =>
        BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(offset));

    public async Task<Snapshot> ReadAsync()
    {
        var battery = await Exchange(Request.Read(Field.Battery));
        if (battery[7] > 1 || battery[8] > 100) throw new DeviceProblem(DeviceStatus.Error);
        var fw = await Exchange(Request.Read(Field.Firmware));
        var firmware = Version(fw);
        var receiver = link == Link.Wireless
            ? Version(await Exchange(Request.Read(Field.ReceiverFirmware))) : null;
        var basic = new DeviceState(link, DeviceStatus.Unsupported, battery[8],
            firmware == "0.0.0.0" ? null : firmware, Charging: battery[7] == 1);
        // The returned model identifier matters even on an A880: a receiver alone
        // cannot establish which mouse is paired. Unknown layouts stay read-only.
        if (basic.Firmware is null || fw[4] != 6 || Word(fw, 11) != 0xA881)
            return new(basic);
        var profile = (await Exchange(Request.Read(Field.Profile)))[7];
        if (profile is < 1 or > 3) return new(basic);
        Task<byte[]> Get(Field field, int button = 0) => Exchange(Request.Read(field, profile, button));
        async Task<bool> Flag(Field field) => (await Get(field))[8] switch
        {
            0 => false, 1 => true, _ => throw new DeviceProblem(DeviceStatus.Error)
        };

        int[] rates = link == Link.Wireless ? [125, 250, 500, 1000, 2000, 4000, 8000] : [125, 250, 500, 1000];
        int polling = (await Get(Field.Polling))[8] switch
        {
            8 => 125, 4 => 250, 2 => 500, 1 or 16 => 1000,
            32 => 2000, 64 => 4000, 128 => 8000,
            _ => throw new DeviceProblem(DeviceStatus.Error)
        };
        if (!rates.Contains(polling)) return new(basic);

        int active = (await Get(Field.ActiveStage))[8] - 1;
        bool split = await Flag(Field.Axes);
        byte[] table = await Get(Field.Stages);
        int count = table[8];
        if (count is < 1 or > 6 || active < 0 || active >= count) throw new DeviceProblem(DeviceStatus.Error);
        int[] x = new int[count], y = new int[count];
        for (int i = 0; i < count; i++)
        {
            x[i] = Word(table, 9 + i * 4);
            y[i] = Word(table, 11 + i * 4);
        }
        var delay = (await Get(Field.Debounce))[8];
        int seconds = Word(await Get(Field.Sleep), 8);
        int minutes = seconds switch
        {
            0 or 0xFF00 or 0xFFFF => 0,
            _ when seconds % 60 == 0 => seconds / 60,
            _ => throw new DeviceProblem(DeviceStatus.Error)
        };
        double lod = (await Get(Field.LiftOff))[8] switch
        {
            0x87 => 0.7, 1 => 1, 2 => 2,
            _ => throw new DeviceProblem(DeviceStatus.Error)
        };
        var motion = await Flag(Field.MotionSync);
        var ripple = await Flag(Field.Ripple);
        var angle = await Flag(Field.AngleSnap);
        var hyper = await Flag(Field.Hyper);

        Features readable = Features.All & ~Features.DpiColors;
        int[]? colors = null;
        if (firmware == "1.0.2.7" && (link == Link.Wired || receiver == "1.0.2.7"))
        {
            // Optional profile field. A rejected or malformed palette must not
            // hide the remaining device settings. Never infer default colors.
            try
            {
                var rgb = await Get(Field.Colors);
                colors = Enumerable.Range(0, 6).Select(i =>
                    (rgb[8+i*3] << 16) | (rgb[9+i*3] << 8) | rgb[10+i*3]).ToArray();
                readable |= Features.DpiColors;
            }
            catch (DeviceProblem e) when (e.Status == DeviceStatus.Error) { }
        }
        string[] mappings = new string[5];
        for (int i = 0; i < 5; i++)
        {
            byte[] data = await Get(Field.Button, i + 1);
            mappings[i] = ButtonCodes.Decode(data.AsSpan(10)) ?? "";
        }
        if (mappings.Contains("") || !mappings.Contains("Left") || !mappings.Contains("Right"))
            readable &= ~Features.Buttons;
        if ((await Exchange(Request.Read(Field.Profile)))[7] != profile)
            throw new DeviceProblem(DeviceStatus.Busy);
        var settings = new MouseSettings(x, active, polling, motion, delay, lod, ripple, angle, minutes,
            hyper, readable.HasFlag(Features.Buttons) ? mappings : null, split ? y : null, colors);
        try { ProfileValidator.Validate(settings); }
        catch (ArgumentException) { throw new DeviceProblem(DeviceStatus.Error); }

        // Restrict writes to the validated revision pair. Never silently flatten a hidden Y table.
        bool supported = firmware == "1.0.2.7" && (link == Link.Wired || receiver == "1.0.2.7");
        Features writable = supported ? readable : Features.None;
        if (!split && !x.SequenceEqual(y)) writable &= ~(Features.Dpi | Features.SeparateAxes);
        return new(basic with
        {
            Status = DeviceStatus.Ready, Settings = settings, Readable = readable, Writable = writable,
            Rates = rates, ReceiverFirmware = receiver, HardwareProfile = profile
        }, profile, receiver);
    }

    // Build the whole transaction up front so unsupported requests cannot lead to partial changes.
    internal static List<Request> Plan(Snapshot before, MouseSettings desired, Features changes)
    {
        var state = before.State;
        if (changes == Features.None || (changes & ~state.Writable) != 0 ||
            state.Settings is not { } current || state.Status != DeviceStatus.Ready ||
            (changes.HasFlag(Features.Polling) && state.Rates?.Contains(desired.PollingRate) != true))
            throw new DeviceProblem(DeviceStatus.Unsupported);
        try { ProfileValidator.Validate(desired); }
        catch (ArgumentException) { throw new DeviceProblem(DeviceStatus.Unsupported); }

        List<Request> plan = [];
        void Set(Field field, int index = 0) => plan.Add(Request.Write(field, before.Profile, desired, index));
        if ((changes & (Features.Dpi | Features.SeparateAxes)) != 0)
        {
            bool axesChanged = (current.YStages == null) != (desired.YStages == null);
            if (!state.Writable.HasFlag(Features.Dpi) ||
                (axesChanged && !state.Writable.HasFlag(Features.SeparateAxes)))
                throw new DeviceProblem(DeviceStatus.Unsupported);
            bool shrink = desired.Stages.Length <= current.ActiveStage;
            if (shrink) Set(Field.ActiveStage);
            if (axesChanged) Set(Field.Axes);
            if (axesChanged || !desired.Stages.SequenceEqual(current.Stages) ||
                !(desired.YStages ?? desired.Stages).SequenceEqual(current.YStages ?? current.Stages)) Set(Field.Stages);
            if (!shrink && current.ActiveStage != desired.ActiveStage) Set(Field.ActiveStage);
        }
        if (changes.HasFlag(Features.DpiColors) && desired.DpiColors is { } palette &&
            !palette.SequenceEqual(current.DpiColors ?? [])) Set(Field.Colors);
        if (changes.HasFlag(Features.Polling) && current.PollingRate != desired.PollingRate) Set(Field.Polling);
        if (changes.HasFlag(Features.Debounce) && current.DebounceMs != desired.DebounceMs) Set(Field.Debounce);
        if (changes.HasFlag(Features.LiftOff) && current.LiftOffMm != desired.LiftOffMm) Set(Field.LiftOff);
        if (changes.HasFlag(Features.Sleep) && current.SleepMinutes != desired.SleepMinutes) Set(Field.Sleep);
        if (changes.HasFlag(Features.Ripple) && current.Ripple != desired.Ripple) Set(Field.Ripple);
        if (changes.HasFlag(Features.MotionSync) && current.MotionSync != desired.MotionSync) Set(Field.MotionSync);
        if (changes.HasFlag(Features.AngleSnap) && current.AngleSnap != desired.AngleSnap) Set(Field.AngleSnap);
        if (changes.HasFlag(Features.HighPerformance) && current.HighPerformance != desired.HighPerformance) Set(Field.Hyper);
        if (changes.HasFlag(Features.Buttons))
            foreach (int i in ButtonCodes.Order(current.Buttons ?? MouseSettings.StandardButtons,
                         desired.Buttons ?? MouseSettings.StandardButtons))
                Set(Field.Button, i);
        return plan;
    }

    public async Task<DeviceState> ApplyAsync(Snapshot before, MouseSettings desired, Features changes)
    {
        var plan = Plan(before, desired, changes);
        if (plan.Count == 0) return before.State;
        token.ThrowIfCancellationRequested();
        backup(before);
        try
        {
            for (int i = 0; i < plan.Count; i++)
            {
                var request = plan[i];
                if ((await Exchange(Request.Read(Field.Profile)))[7] != before.Profile)
                    throw new DeviceProblem(DeviceStatus.Busy);
                await Exchange(request);
                // Verify every intermediate step before sending another write. The final
                // step is checked as part of a complete, independent read below.
                if (i == plan.Count - 1) break;
                var readback = Request.Read(request.Field, before.Profile, request.Index);
                if (!Matches(request, await Exchange(readback)))
                {
                    // A valid but stale reading warrants one more read, never another write.
                    await Task.Delay(200, token);
                    if (!Matches(request, await Exchange(readback)))
                        throw new DeviceProblem(DeviceStatus.Unconfirmed);
                }
            }
            if (changes.HasFlag(Features.SeparateAxes)) changes |= Features.Dpi;
            var expected = SettingsMerge.Combine(before.State.Settings!, desired, changes);
            for (int attempt = 0; ; attempt++)
            {
                Snapshot after = await ReadAsync();
                if (after.Profile != before.Profile || after.State.Status != DeviceStatus.Ready ||
                    after.State.Firmware != before.State.Firmware || after.ReceiverFirmware != before.ReceiverFirmware ||
                    after.State.Readable != before.State.Readable || after.State.Settings == null)
                    return after.State with { Status = DeviceStatus.Unconfirmed };
                Features difference = SettingsMerge.Differences(expected, after.State.Settings);
                if (difference == Features.None) return after.State;
                if (attempt > 0 || (difference & ~changes) != 0)
                    return after.State with { Status = DeviceStatus.Unconfirmed };
                await Task.Delay(200, token);
            }
        }
        catch (Exception ex) when (ex is DeviceProblem or IOException)
        {
            // An unacknowledged write may have reached the mouse. Read again, never replay a write.
            var actual = await ReadAsync();
            return actual.State with { Status = DeviceStatus.Unconfirmed };
        }
    }

    private static bool Matches(Request request, byte[] result)
    {
        byte[] sent = request.Encode();
        return request.Field switch
        {
            Field.Colors => result.AsSpan(8,18).SequenceEqual(sent.AsSpan(8,18)),
            Field.Stages => result[8] == sent[8] && result.AsSpan(9, 4 * sent[8]).SequenceEqual(sent.AsSpan(9, 4 * sent[8])),
            Field.Button => result.AsSpan(10, sent[11] + 2).SequenceEqual(sent.AsSpan(10, sent[11] + 2)),
            Field.Sleep => Word(result, 8) == Word(sent, 8) ||
                           (Word(sent, 8) == 0xFFFF && Word(result, 8) is 0 or 0xFF00),
            Field.Polling => result[8] == sent[8] || (result[8] == 16 && sent[8] == 1),
            _ => sent[8] == result[8]
        };
    }
}
