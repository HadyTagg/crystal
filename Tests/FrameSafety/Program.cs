// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Reflection;
using C = ClientPackets;
using S = ServerPackets;

int checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
}

static byte[] Frame(Packet packet) => packet.GetPacketBytes().ToArray();
static byte[] Raw(short id, byte[] payload) =>
    BitConverter.GetBytes(checked((ushort)(4 + payload.Length)))
        .Concat(BitConverter.GetBytes(id)).Concat(payload).ToArray();

static byte[] LegacyFrame(Packet packet)
{
    using var ms = new MemoryStream();
    using var writer = new BinaryWriter(ms);
    typeof(Packet).GetMethod("WritePacket", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(packet, new object[] { writer });
    var payload = ms.ToArray();
    if (packet.Compressed) payload = Functions.CompressBytes(payload);
    return Raw(packet.Index, payload);
}

Packet[] incoming =
{
    new C.ClientVersion { VersionHash = new byte[] { 1, 2, 3 }, ProtocolVersion = C.ClientVersion.CurrentProtocolVersion },
    new C.KeepAlive { Time = 13 },
    new C.Run { Direction = MirDirection.Up },
    new C.Attack { RequestID = 9, Direction = MirDirection.Down },
    new C.Attack { Direction = MirDirection.Down },
    new C.Chat { Message = "Héllo 世界", LinkedItems = { new ChatItem { UniqueID = 23, Title = "Sword" } } },
    new C.EditGuildNotice { notice = { "", "Hello" } },
    new C.ReportIssue { Image = new byte[] { 123, 234 }, ImageSize = 2, ImageChunk = 1 }
};
Packet[] outgoing =
{
    new S.Connected(),
    new S.ClientVersion { Result = 1 },
    new S.KeepAlive { Time = 13 },
    new S.MeleeAttackResult { RequestID = 9, Accepted = true, IntervalMilliseconds = 850 },
    new S.Chat { Message = "Héllo 世界", Type = ChatType.Hint },
    new S.NPCGoods { Rate = 1.15f, HideAddedStats = true }
};

foreach (var (isServer, group) in new[] { (true, incoming), (false, outgoing) })
{
    Packet.IsServer = isServer;
    foreach (var p in group)
    {
        byte[] bytes = Frame(p);
        Check(bytes.SequenceEqual(LegacyFrame(p)), $"Legacy bytes changed: {p.GetType()}");
        Check(Packet.ReceivePacket(bytes, out var extra) is Packet decoded &&
            extra.Length == 0 && Frame(decoded).SequenceEqual(bytes), $"Roundtrip changed: {p.GetType()}");
    }
}

var maxIncoming = new C.ReportIssue { Image = new byte[65519], ImageSize = 65519, ImageChunk = 2 };
var maxOutgoing = new S.Chat { Message = new string('x', 65527), Type = ChatType.System };

foreach (var (isServer, p, next) in new (bool, Packet, Packet)[] {
    (true, maxIncoming, incoming[1]), (false, maxOutgoing, outgoing[2]) })
{
    Packet.IsServer = isServer;
    var maximum = Frame(p);
    Check(maximum.Length == ushort.MaxValue && BitConverter.ToUInt16(maximum) == ushort.MaxValue,
        "Largest valid frame is not 65,535 bytes");
    var batch = maximum.Concat(Frame(next)).ToArray();
    int offset = 0;
    Check(Packet.ReceivePacket(batch, ref offset, 8192) == null && offset == 0,
        "Partial maximal frame consumed bytes");
    Check(Packet.ReceivePacket(batch, ref offset, batch.Length) is Packet complete &&
        Frame(complete).SequenceEqual(maximum) && offset == maximum.Length,
        "Largest frame changed at receive");
    Check(Packet.ReceivePacket(batch, ref offset, batch.Length) is Packet after &&
        Frame(after).SequenceEqual(Frame(next)) && offset == batch.Length,
        "Largest frame consumed following frame");
}

#if !BASELINE
void RejectFrame(byte[] bytes, int start, int end, string message)
{
    int offset = start;
    bool rejected = false;
    try { Packet.ReceivePacket(bytes, ref offset, end); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected && offset == start, message);
}

// A bad client frame is always rejected, and later frames are never
// dispatched, regardless of the split between TCP reads.
Packet.IsServer = true;
byte[] unknown = Raw(short.MaxValue, new byte[] { 77, 88, 99 });
var input = Frame(incoming[1]).Concat(unknown).Concat(Frame(incoming[2])).ToArray();
for (int split = 0; split <= input.Length; split++)
{
    var decoded = new List<Packet>();
    int offset = 0;
    bool failed = false;
    foreach (int end in new[] { split, input.Length })
    {
        try
        {
            while (Packet.ReceivePacket(input, ref offset, end) is Packet packet)
                decoded.Add(packet);
        }
        catch (InvalidDataException) { failed = true; break; }
    }
    Check(failed && offset == Frame(incoming[1]).Length && decoded.Count == 1 && decoded[0] is C.KeepAlive,
        $"Unknown client frame accepted or consumed following bytes at split {split}");
}

// In the upstream client direction, skip exact validated unknown frames.
// Known packets before and after them are independent of TCP segmentation.
Packet.IsServer = false;
var responses = new[] { Frame(outgoing[0]), Frame(outgoing[2]), Frame(outgoing[4]) };
var output = responses[0].Concat(unknown).Concat(unknown).Concat(responses[1])
    .Concat(unknown).Concat(responses[2]).ToArray();
for (int split = 0; split <= output.Length; split++)
{
    var decoded = new List<Packet>();
    int offset = 0;
    foreach (int end in new[] { split, output.Length })
        while (Packet.ReceivePacket(output, ref offset, end) is Packet packet)
            decoded.Add(packet);

    Check(offset == output.Length && decoded.SelectMany(Frame).SequenceEqual(responses.SelectMany(b => b)),
        $"Unknown server frame lost following bytes at split {split}");
}
var pending = unknown.Concat(responses[1][..3]).ToArray();
Check(Packet.ReceivePacket(pending, out var partial) == null && partial.SequenceEqual(responses[1][..3]),
    "Legacy adapter lost partial frame after validated unknown frame");
Check(Packet.ReceivePacket(partial.Concat(responses[1][3..]).ToArray(), out var tail) is S.KeepAlive { Time: 13 } &&
    tail.Length == 0, "Legacy adapter failed to resume exact trailing frame");
Check(Packet.ReceivePacket(unknown.Concat(unknown).Concat(responses[1]).ToArray(), out tail) is S.KeepAlive &&
    tail.Length == 0, "Legacy adapter cannot skip multiple complete unknown frames");

// Oversize rejection works for both directions and after compression. The
// append-only stream remains a valid prefix after any serializer exception.
foreach (Packet tooLarge in new Packet[] {
    new C.ReportIssue { Image = new byte[65520], ImageSize = 65520 },
    new S.Chat { Message = new string('x', 65528) },
    new RawCompressedPacket(90000) })
{
    bool rejected = false;
    try { Frame(tooLarge); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected, $"Oversized frame leaked: {tooLarge.GetType()}");
    using var ms = new MemoryStream();
    using var writer = new BinaryWriter(ms);
    outgoing[0].WriteFramedPacket(writer);
    byte[] prefix = ms.ToArray();
    rejected = false;
    try { tooLarge.WriteFramedPacket(writer); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected && ms.Position == prefix.Length && ms.ToArray().SequenceEqual(prefix),
        "Oversized frame corrupted previously serialized batch prefix");
    outgoing[2].WriteFramedPacket(writer);
    Check(ms.ToArray().SequenceEqual(prefix.Concat(Frame(outgoing[2]))),
        "Cannot append valid frame after failed serialization");
}

using (var ms = new MemoryStream())
using (var writer = new BinaryWriter(ms))
{
    outgoing[0].WriteFramedPacket(writer);
    bool rejected = false;
    try { new FailingPacket().WriteFramedPacket(writer); }
    catch (IOException) { rejected = true; }
    Check(rejected && ms.ToArray().SequenceEqual(Frame(outgoing[0])) && ms.Position == ms.Length,
        "Failed serializer left a partial frame");
    ms.Position = 0;
    rejected = false;
    try { outgoing[2].WriteFramedPacket(writer); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected && ms.ToArray().SequenceEqual(Frame(outgoing[0])),
        "Nonappend write overwrote an existing frame");
}

// Guard lengths before allocating from the untrusted declaration, not merely
// after reading a truncated frame. All invalid attempts must remain tiny.
Packet.IsServer = true;
foreach (int count in new[] { -1, int.MaxValue, 9 })
{
    byte[] declared = BitConverter.GetBytes(count);
    foreach (var (id, payload) in new (short, byte[])[] {
        ((short)ClientPacketIds.ClientVersion, declared),
        ((short)ClientPacketIds.ReportIssue, declared.Concat(new byte[8]).ToArray()),
        ((short)ClientPacketIds.Chat, new byte[] { 0 }.Concat(declared).ToArray()),
        ((short)ClientPacketIds.EditGuildNotice, declared) })
    {
        // Warm exception path with small malformed declaration first.
        var invalid = Raw(id, payload).Concat(Frame(incoming[1])).ToArray();
        long start = GC.GetAllocatedBytesForCurrentThread();
        RejectFrame(invalid, 0, invalid.Length, $"Invalid count {count} opcode {id} consumed neighboring bytes");
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(allocated < 100_000L, $"Invalid count {count} opcode {id} allocated {allocated} bytes");
    }
}
// Missing protocol version continues to report protocol zero as before.
var oldHello = Raw((short)ClientPacketIds.ClientVersion, new byte[] { 1, 0, 0, 0, 17 });
Check(Packet.ReceivePacket(oldHello, out _) is C.ClientVersion { ProtocolVersion: 0 },
    "Absent legacy protocol marker changed behavior");
#endif

// Benchmark same mixed valid frames, 200,000 operations per sample, on both
// the prior and candidate source. Include count guards and normal framing;
// compressed packet performance is separately covered by exact byte parity.
Packet.IsServer = true;
const int cycles = 25_000;
int packets = cycles * incoming.Length;
byte[] workload = Enumerable.Range(0, cycles).SelectMany(_ => incoming.SelectMany(Frame)).ToArray();

long ReadWorkload()
{
    int offset = 0, found = 0;
    while (Packet.ReceivePacket(workload, ref offset, workload.Length) != null) found++;
    if (found != packets || offset != workload.Length) throw new InvalidOperationException("Benchmark lost frames");
    return found;
}

long WriteWorkload()
{
    using var stream = new MemoryStream(workload.Length);
    using var writer = new BinaryWriter(stream);
    for (int i = 0; i < cycles; i++)
        foreach (Packet packet in incoming)
            packet.WriteFramedPacket(writer);
    if (stream.Length != workload.Length) throw new InvalidOperationException("Benchmark byte count changed");
    return stream.Length;
}

void Measure(string name, Func<long> task)
{
    task();
    var samples = new List<(double ms, long bytes)>();
    for (int i = 0; i < 7; i++)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var timer = Stopwatch.StartNew();
        task();
        timer.Stop();
        samples.Add((timer.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated));
    }
    Console.WriteLine($"{name}: {packets:N0} valid frames, median 7: {samples.OrderBy(x => x.ms).ElementAt(3).ms:F3} ms; {samples.OrderBy(x => x.bytes).ElementAt(3).bytes:N0} B allocated");
}
Measure("Decode", ReadWorkload);
Measure("Encode", WriteWorkload);
Console.WriteLine($"PASS: {checks} frame safety checks.");

#if !BASELINE
sealed class RawCompressedPacket : Packet
{
    readonly byte[] _payload;
    public RawCompressedPacket(int size)
    {
        _payload = new byte[size];
        new Random(19).NextBytes(_payload);
    }
    public override short Index => 123;
    public override bool Compressed => true;
    protected override void ReadPacket(BinaryReader reader) => throw new NotSupportedException();
    protected override void WritePacket(BinaryWriter writer) => writer.Write(_payload);
}
sealed class FailingPacket : Packet
{
    public override short Index => 123;
    protected override void ReadPacket(BinaryReader reader) => throw new NotSupportedException();
    protected override void WritePacket(BinaryWriter writer)
    {
        writer.Write(1234);
        throw new IOException("Injected serialization failure");
    }
}
#endif
