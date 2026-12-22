using BeastHub.Core;
using BeastHub.Devices;

namespace BeastHub.Devices.Tests;

// 36A7:A880, receiver and mouse 1.0.2.7. Captured Feature responses, omitting trailing zeros.
// Only the read frames are captures. Writes and ACKs in this double are synthetic.
internal sealed class RecordedReceiver : IDeviceDiscoveryService, IHidTransport
{
    internal readonly Dictionary<string, string> Captures = new()
    {
        // Synthetic six-slot palette for protocol tests.
        ["0213028101"] = "00A1000213028101FF00000000FF00FF00FF00FFFFFF00FFFFFF",
        ["02020083"] = "00A100020200830037",
        ["02100081"] = "00A1000206008101000207A881",
        ["00100081"] = "00A1000010008101000207",
        ["02010085"] = "00A1000201008501",
        ["0202018001"] = "00A100020201800120",
        ["0202018201"] = "00A100020201820102",
        ["0202018D01"] = "00A1000202018D0100",
        ["020A01810106"] = "00A100021A01810106019001900320032004B004B0064006401900190075307530",
        ["0202008801"] = "00A100020200880100",
        ["0203008701"] = "00A1000203008701003C",
        ["0203018801"] = "00A100020201880102",
        ["0202018401"] = "00A100020201840100",
        ["0202018901"] = "00A100020201890100",
        ["0202018A01"] = "00A1000202018A0100",
        ["0202018B01"] = "00A1000202018B0100",
        ["020F0380010100FF0A"] = "00A100020F0380010100010101",
        ["020F0380010200FF0A"] = "00A100020F0380010200010102",
        ["020F0380010300FF0A"] = "00A100020F0380010300010103",
        ["020F0380010400FF0A"] = "00A100020F0380010400010104",
        ["020F0380010500FF0A"] = "00A100020F0380010500010105"
    };

    internal Link Link { get; set; } = Link.Wireless;
    internal List<byte[]> Writes { get; } = [];
    internal List<Snapshot> Backups { get; } = [];
    internal bool DropAck { get; set; }
    internal bool IgnoreWrites { get; set; }
    internal bool FirstReadIsStale { get; set; }
    private byte[]? _stale;
    internal bool DisconnectOnWrite { get; set; }
    internal Func<Task>? OnExchange { get; set; }
    internal int Overlap { get; private set; }
    internal int Exchanges { get; private set; }
    private int _handles;

    public Endpoint? Find() => Link == Link.Disconnected ? null : new(Link, () =>
    {
        if (Interlocked.Increment(ref _handles) > 1) Overlap++;
        return this;
    });

    public void Dispose() => Interlocked.Decrement(ref _handles);

    internal BeastXMaxDevice Create(int timeout = 3000) =>
        new(this, Backups.Add, TimeSpan.FromMilliseconds(timeout));

    public async Task<byte[]> ExchangeAsync(Request request, CancellationToken token)
    {
        Exchanges++;
        if (OnExchange != null) await OnExchange();
        if (Link == Link.Disconnected) throw new IOException();
        byte[] frame = request.Encode();
        if (request.IsWrite)
        {
            Assert.NotEmpty(Backups);
            Writes.Add([.. frame]);
            if (DisconnectOnWrite)
            {
                Link = Link.Disconnected;
                throw new IOException();
            }
            if (!IgnoreWrites)
            {
                var read = Request.Read(request.Field, frame[7], request.Index);
                var key = Key(read.Encode());
                byte[] result = Convert.FromHexString(Captures[key].PadRight(130, '0'));
                if (FirstReadIsStale) _stale = [.. result];
                frame.AsSpan(8).CopyTo(result.AsSpan(8));
                Captures[key] = Convert.ToHexString(result);
            }
            frame[1] = DropAck ? (byte)0xA2 : (byte)0xA1;
            return frame;
        }
        if (_stale != null && _stale[5] == frame[5] && _stale[6] == frame[6])
        {
            var stale = _stale;
            _stale = null;
            return stale;
        }
        return Convert.FromHexString(Captures[Key(frame)].PadRight(130, '0'));
    }

    private static string Key(byte[] frame) =>
        Convert.ToHexString(frame.AsSpan(3, Array.FindLastIndex(frame, b => b != 0) - 2));
}
