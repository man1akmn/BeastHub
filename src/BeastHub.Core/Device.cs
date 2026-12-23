using System.Text.Json.Serialization;

namespace BeastHub.Core;

public sealed record MouseSettings(int[] Stages, int ActiveStage, int PollingRate,
    bool MotionSync = false, int DebounceMs = 4, double LiftOffMm = 1,
    bool Ripple = false, bool AngleSnap = false, int SleepMinutes = 3,
    bool HighPerformance = false, string[]? Buttons = null, int[]? YStages = null, int[]? DpiColors = null)
{
    [JsonIgnore] public int Dpi => Stages[ActiveStage];
    public static MouseSettings Default => new([400, 800, 1600, 3200], 2, 1000);
    public static string[] StandardButtons => ["Left", "Right", "Middle", "Back", "Forward"];
    public MouseSettings Copy() => this with
    {
        Stages = [.. Stages],
        Buttons = Buttons is null ? null : [.. Buttons],
        DpiColors = DpiColors is null ? null : [.. DpiColors],
        YStages = YStages is null ? null : [.. YStages]
    };
}

[Flags]
public enum Features
{
    None = 0, Dpi = 1, Polling = 2, MotionSync = 4, Debounce = 8, LiftOff = 16,
    Ripple = 32, AngleSnap = 64, Sleep = 128, HighPerformance = 256,
    Buttons = 512, SeparateAxes = 1024, DpiColors = 2048, All = 4095
}
public enum Link { Disconnected, Wired, Wireless, Unknown }
public enum DeviceStatus { Offline, Ready, Sleeping, Unsupported, Busy, Error, Timeout, Unconfirmed }

public sealed record DeviceState(Link Connection, DeviceStatus Status, int? Battery = null,
    string? Firmware = null, MouseSettings? Settings = null,
    Features Readable = Features.None, Features Writable = Features.None,
    int[]? Rates = null, bool? Charging = null, string? ReceiverFirmware = null, int? HardwareProfile = null)
{
    public static DeviceState Offline => new(Link.Disconnected, DeviceStatus.Offline);
}

public interface IMouseDevice : IDisposable
{
    Task<DeviceState> ReadAsync(CancellationToken token);
    Task<DeviceState> ApplyAsync(MouseSettings settings, Features changes, CancellationToken token);
}
