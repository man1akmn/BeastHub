using System.Text.Json;
using System.Text.Json.Serialization;
using BeastHub.Core;

namespace BeastHub.Devices;

public sealed class BeastXMaxDevice : IMouseDevice
{
    private readonly IDeviceDiscoveryService _discovery;
    private readonly Action<Snapshot> _backup;
    private readonly TimeSpan _timeout;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly SemaphoreSlim _queue = new(1, 1);
    private Snapshot? _last;

    public BeastXMaxDevice() : this(new BeastDiscovery(), SaveBackup, TimeSpan.FromSeconds(10)) { }

    internal BeastXMaxDevice(IDeviceDiscoveryService discovery, Action<Snapshot> backup, TimeSpan timeout)
    {
        _discovery = discovery;
        _backup = backup;
        _timeout = timeout;
    }

    public Task<DeviceState> ReadAsync(CancellationToken token) => Enqueue(null, Features.None, token);

    public Task<DeviceState> ApplyAsync(MouseSettings settings, Features changes, CancellationToken token)
    {
        if (settings?.Stages == null)
            return Task.FromResult(new DeviceState(Link.Unknown, DeviceStatus.Unsupported));
        return Enqueue(settings.Copy(), changes, token);
    }

    private async Task<DeviceState> Enqueue(MouseSettings? desired, Features changes, CancellationToken token)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token, token);
        lifetime.CancelAfter(_timeout);
        // HidSharp Feature APIs are synchronous. If the driver blocks, keep ownership of
        // the gate and handle until it returns, even though the UI has already timed out.
        var ct = lifetime.Token;
        var work = Task.Run(async () =>
        {
            await _queue.WaitAsync(ct).ConfigureAwait(false);
            try { return await Execute(desired, changes, ct).ConfigureAwait(false); }
            finally { _queue.Release(); }
        }, ct);
        try { return await work.WaitAsync(ct).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && !_shutdown.IsCancellationRequested)
        {
            return new(Link.Unknown, DeviceStatus.Timeout);
        }
    }

    private async Task<DeviceState> Execute(MouseSettings? desired, Features changes, CancellationToken token)
    {
        Link link = Link.Unknown;
        var previous = _last;
        _last = null;
        try
        {
            var endpoint = _discovery.Find();
            if (endpoint == null) return DeviceState.Offline;
            link = endpoint.Connection;
            if (link is not (Link.Wireless or Link.Wired)) return new(link, DeviceStatus.Unsupported);
            using var transport = endpoint.Open();
            IMouseProtocol protocol = new BeastProtocol(transport, link, _backup, token);
            Snapshot current = await protocol.ReadAsync();
            DeviceState result = current.State;
            if (desired != null)
            {
                if (current.State.Status != DeviceStatus.Ready) return current.State;
                if (previous == null || previous.Profile != current.Profile ||
                    previous.State.Connection != link || previous.State.Firmware != current.State.Firmware ||
                    previous.ReceiverFirmware != current.ReceiverFirmware ||
                    previous.State.Settings is not { } expected ||
                    BeastProtocol.Plan(current, expected, changes).Count != 0)
                    return current.State with { Status = DeviceStatus.Busy };
                result = await protocol.ApplyAsync(current, desired, changes);
            }
            token.ThrowIfCancellationRequested();
            if (result.Status == DeviceStatus.Ready)
                _last = current with { State = result with { Settings = result.Settings?.Copy() } };
            return result;
        }
        catch (DeviceProblem problem) { return new(link, problem.Status); }
        catch (UnauthorizedAccessException) { return new(link, DeviceStatus.Busy); }
        catch (TimeoutException) { return new(link, DeviceStatus.Timeout); }
        catch (IOException) { return new(link, DeviceStatus.Error); }
        catch (InvalidOperationException) { return new(link, DeviceStatus.Error); }
        catch (NotSupportedException) { return new(link, DeviceStatus.Unsupported); }
    }

    internal static void SaveBackup(Snapshot snapshot)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BeastHub", "Backups");
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, $"Mouse-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.json");
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(file, new { SchemaVersion = 1, CapturedUtc = DateTime.UtcNow, Snapshot = snapshot },
            new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } });
        file.Flush(flushToDisk: true);
    }

    public void Dispose() => _shutdown.Cancel();
}
