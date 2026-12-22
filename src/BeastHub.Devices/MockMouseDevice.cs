using BeastHub.Core;

namespace BeastHub.Devices;

/// <summary>In-memory device with no dependency on a transport or discovery service.</summary>
public sealed class MockMouseDevice : IMouseDevice
{
    private MouseSettings _settings = AppState.Create(true).Active.Settings with
        { DpiColors = [0xff4040,0x458cff,0x47df90,0xfd55ce,0xffd340,0xffffff] };
    private readonly object _gate = new();
    private bool _disposed;

    public Task<DeviceState> ReadAsync(CancellationToken token)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new DeviceState(Link.Wireless, DeviceStatus.Ready, 84, null,
                _settings.Copy(), Features.All, Features.All, [125,250,500,1000,2000,4000,8000], false));
        }
    }

    public Task<DeviceState> ApplyAsync(MouseSettings settings, Features changes, CancellationToken token)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            token.ThrowIfCancellationRequested();
            if ((changes & ~Features.All) != 0) throw new NotSupportedException();
            ProfileValidator.Validate(settings);
            _settings = SettingsMerge.Combine(_settings, settings, changes).Copy();
            return ReadAsync(token);
        }
    }

    public void Dispose() { lock (_gate) _disposed = true; }
}
