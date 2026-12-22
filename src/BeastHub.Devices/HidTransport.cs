using BeastHub.Core;
using HidSharp;

namespace BeastHub.Devices;

internal interface IHidTransport : IDisposable
{
    Task<byte[]> ExchangeAsync(Request request, CancellationToken token);
}

internal interface IDeviceDiscoveryService
{
    Endpoint? Find();
}

internal sealed record Endpoint(Link Connection, Func<IHidTransport> Open);

internal sealed record Collection(int VendorId, int ProductId, bool IsInterface2, uint Usage,
    int InputLength, int OutputLength, int FeatureLength, int ReportId);

internal sealed class BeastDiscovery : IDeviceDiscoveryService
{
    internal static Link Identify(Collection item) => item switch
    {
        (0x36A7, 0xA880, true, 0xFFFF0000, 0, 0, 65, 0) => Link.Wireless,
        (0x36A7, 0xA881, true, 0xFFFF0000, 0, 0, 65, 0) => Link.Wired,
        _ => Link.Unknown
    };

    public Endpoint? Find()
    {
        var candidates = DeviceList.Local.GetHidDevices(0x36A7).ToArray();
        // A882 is shared with other models. Never open it, even if its usage matches.
        foreach (var pid in new[] { 0xA881, 0xA880 })
        {
            var group = candidates.Where(d => d.ProductID == pid).ToList();
            if (group.Count == 0) continue;

            var interfaces = group.Where(d => d.DevicePath.Contains("&mi_02#",
                StringComparison.OrdinalIgnoreCase)).ToList();
            if (interfaces.Count > 1) throw new DeviceProblem(DeviceStatus.Busy);
            if (interfaces.Count != 1) throw new DeviceProblem(DeviceStatus.Unsupported);

            var device = interfaces[0];
            var descriptor = device.GetReportDescriptor();
            var usages = descriptor.DeviceItems.SelectMany(item => item.Usages.GetAllValues()).ToArray();
            var reports = descriptor.FeatureReports.ToArray();
            var link = Identify(new(device.VendorID, device.ProductID, true,
                usages.Length == 1 ? usages[0] : 0, device.GetMaxInputReportLength(),
                device.GetMaxOutputReportLength(), device.GetMaxFeatureReportLength(),
                reports.Length == 1 ? reports[0].ReportID : -1));
            if (link == Link.Unknown) throw new DeviceProblem(DeviceStatus.Unsupported);

            return new(link, () => device.TryOpen(out var stream)
                ? new HidTransport(stream)
                : throw new DeviceProblem(DeviceStatus.Busy));
        }
        if (candidates.Any(d => d.ProductID == 0xA882)) throw new DeviceProblem(DeviceStatus.Unsupported);
        return null;
    }
}

internal sealed class HidTransport(HidStream stream) : IHidTransport
{
    public async Task<byte[]> ExchangeAsync(Request request, CancellationToken token)
    {
        var data = request.Encode();
        token.ThrowIfCancellationRequested();
        stream.SetFeature(data);
        // A0 can be transient. Only retry GET, never re-send an unconfirmed change.
        for (int attempt = 0; ; attempt++)
        {
            await Task.Delay(attempt == 0 ? request.DelayMs : 40, token).ConfigureAwait(false);
            byte[] result = new byte[65];
            token.ThrowIfCancellationRequested();
            stream.GetFeature(result);
            token.ThrowIfCancellationRequested();
            if (result[1] == 0xA0 && attempt < 4) continue;
            // An A1 ACK can precede the change becoming observable on the radio link.
            if (request.IsWrite && result[1] == 0xA1)
                await Task.Delay(200, token).ConfigureAwait(false);
            return result;
        }
    }

    public void Dispose() => stream.Dispose();
}

internal sealed class DeviceProblem(DeviceStatus status) : Exception
{
    internal DeviceStatus Status { get; } = status;
}
