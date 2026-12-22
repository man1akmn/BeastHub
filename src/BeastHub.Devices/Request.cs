using System.Buffers.Binary;
using BeastHub.Core;

namespace BeastHub.Devices;

internal enum Field
{
    Firmware, ReceiverFirmware, Battery, Profile, Polling, Stages, ActiveStage, Axes,
    Debounce, Sleep, LiftOff, AngleSnap, MotionSync, Ripple, Hyper, Button, Colors
}

// The only construction paths are a named read or a validated setting.
// Windows includes a zero report-ID byte before the 64-byte vendor payload.
internal sealed class Request
{
    private readonly byte[] _frame = new byte[65];
    internal Field Field { get; }
    internal int Index { get; }
    internal bool IsWrite => _frame[6] < 0x80;
    internal int DelayMs => Field switch
    {
        Field.Firmware => 200,
        Field.ReceiverFirmware or Field.Battery or Field.Stages or Field.Colors => 100,
        _ => 40
    };

    private Request(Field field, byte profile, int index, byte[]? value)
    {
        Field = field;
        Index = index;
        bool write = value != null;
        bool scoped = field is not (Field.Firmware or Field.ReceiverFirmware or Field.Profile or Field.Battery);
        if ((scoped ? profile is < 1 or > 3 : profile != 0 || write) ||
            (field == Field.Button ? index is < 1 or > 5 : index != 0))
            throw new DeviceProblem(DeviceStatus.Unsupported);

        (int page, int read, int length) = field switch
        {
            Field.Firmware or Field.ReceiverFirmware => (0, 0x81, 16),
            Field.Battery => (0, 0x83, 2),
            Field.Profile => (0, 0x85, 1),
            Field.Sleep => (0, 0x87, 3),
            Field.Debounce => (0, 0x88, 2),
            Field.Polling => (1, 0x80, 2),
            Field.Colors => (2, 0x81, 19),
            Field.Stages => (1, 0x81, write ? 26 : 10),
            Field.ActiveStage => (1, 0x82, 2),
            Field.AngleSnap => (1, 0x84, 2),
            Field.LiftOff => (1, 0x88, 3),
            Field.MotionSync => (1, 0x89, 2),
            Field.Ripple => (1, 0x8A, 2),
            Field.Hyper => (1, 0x8B, 2),
            Field.Axes => (1, 0x8D, 2),
            Field.Button => (3, 0x80, write ? 1 + value!.Length : 15),
            _ => throw new DeviceProblem(DeviceStatus.Unsupported)
        };
        _frame[3] = (byte)(field == Field.ReceiverFirmware ? 0 : 2);
        _frame[4] = (byte)length;
        _frame[5] = (byte)page;
        _frame[6] = (byte)(write ? read - 0x80 : read);
        _frame[7] = profile;
        if (write) value!.CopyTo(_frame, 8);
        else if (field == Field.Stages) _frame[8] = 6;
        else if (field == Field.Button)
        {
            _frame[8] = (byte)index;
            _frame[10] = 0xFF;
            _frame[11] = 10;
        }
    }

    internal byte[] Encode() => (byte[])_frame.Clone();
    internal static Request Read(Field field, byte profile = 0, int index = 0) =>
        new(field, profile, index, null);

    internal static Request Write(Field field, byte profile, MouseSettings settings, int index = 0)
    {
        ProfileValidator.Validate(settings);
        byte[] value = field switch
        {
            Field.Polling => [settings.PollingRate switch
            {
                125 => 8, 250 => 4, 500 => 2, 1000 => 1,
                2000 => 32, 4000 => 64, 8000 => 128,
                _ => throw new DeviceProblem(DeviceStatus.Unsupported)
            }],
            Field.Colors when settings.DpiColors is { } colors => colors.SelectMany(c =>
                new byte[] { (byte)(c >> 16), (byte)(c >> 8), (byte)c }).ToArray(),
            Field.Stages => Stages(settings),
            Field.ActiveStage => [(byte)(settings.ActiveStage + 1)],
            Field.Axes => [Convert.ToByte(settings.YStages != null)],
            Field.AngleSnap => [Convert.ToByte(settings.AngleSnap)],
            Field.MotionSync => [Convert.ToByte(settings.MotionSync)],
            Field.Ripple => [Convert.ToByte(settings.Ripple)],
            Field.Hyper => [Convert.ToByte(settings.HighPerformance)],
            Field.LiftOff => [settings.LiftOffMm == 0.7 ? (byte)0x87 : (byte)settings.LiftOffMm, 0],
            Field.Debounce => [(byte)settings.DebounceMs],
            Field.Sleep => Sleep(settings.SleepMinutes),
            Field.Button when index is >= 1 and <= 5 =>
                [(byte)index, 0, .. ButtonCodes.Encode((settings.Buttons ?? MouseSettings.StandardButtons)[index - 1])],
            _ => throw new DeviceProblem(DeviceStatus.Unsupported)
        };
        return new(field, profile, index, value);
    }

    private static byte[] Sleep(int minutes)
    {
        byte[] data = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(data, minutes == 0 ? ushort.MaxValue : (ushort)(minutes * 60));
        return data;
    }

    private static byte[] Stages(MouseSettings settings)
    {
        var data = new byte[25];
        data[0] = (byte)settings.Stages.Length;
        for (int i = 0; i < settings.Stages.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(1 + i * 4), (ushort)settings.Stages[i]);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(3 + i * 4), (ushort)(settings.YStages ?? settings.Stages)[i]);
        }
        return data;
    }

    internal void Validate(ReadOnlySpan<byte> reply)
    {
        if (reply.Length != 65 || reply[0] != 0 || reply[2] != 0 || reply[3] != _frame[3] ||
            reply[5] != _frame[5] || reply[6] != _frame[6])
            throw new DeviceProblem(DeviceStatus.Busy);
        if (reply[1] == 0xA0) throw new DeviceProblem(DeviceStatus.Sleeping);
        if (reply[1] != 0xA1 || (_frame[7] != 0 && reply[7] != _frame[7]) ||
            (Index != 0 && (reply[8] != Index || reply[9] != 0)))
            throw new DeviceProblem(DeviceStatus.Error);
        bool lengthOk = Field switch
        {
            Field.Firmware or Field.ReceiverFirmware => reply[4] is 4 or 6 or 16,
            Field.Stages => reply[4] == 26,
            Field.LiftOff => reply[4] is 2 or 3,
            _ => reply[4] == _frame[4]
        };
        if (!lengthOk) throw new DeviceProblem(DeviceStatus.Error);
    }
}
