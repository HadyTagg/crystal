// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Server;
using Server.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

var originalDirectory = Directory.GetCurrentDirectory();
var disposableWorld = Directory.CreateTempSubdirectory("crystal-networkperformance-");
Directory.SetCurrentDirectory(disposableWorld.FullName);
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    Directory.SetCurrentDirectory(originalDirectory);
    disposableWorld.Delete(recursive: true);
};

int checks = 0;
void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException(name);
    checks++;
}

Packet[] outgoing =
{
    new S.Connected(),
    new S.KeepAlive { Time = 1234567890 },
    new S.ClientVersion { Result = 2 },
    new S.Disconnect { Reason = 21 },
    new S.ObjectWalk { ObjectID = 15, Location = new Point(37, 45), Direction = (MirDirection)3 },
    new S.ObjectRun { ObjectID = 16, Location = new Point(40, 45), Direction = (MirDirection)1 },
    new S.Chat { Message = "Héllo 世界", Type = ChatType.Hint },
    new S.PlayerUpdate { ObjectID = 27, HelmetImage = 100, Light = 5 },
    new S.NPCGoods { Rate = 1.15f, HideAddedStats = true }
};
Packet[] incoming =
{
    new C.ClientVersion { VersionHash = new byte[] { 0, 2, 5, 7 }, ProtocolVersion = C.ClientVersion.CurrentProtocolVersion },
    new C.Walk { Direction = (MirDirection)3 },
    new C.Run { Direction = (MirDirection)6 },
    new C.Attack { RequestID = 931, Direction = (MirDirection)1 },
    new C.Attack { Direction = (MirDirection)2 },
    new C.KeepAlive { Time = 987654321 },
    new C.Chat { Message = "Hello world 世界" },
    new C.Disconnect()
};

// Independent source-format reference, matching the prior two-stream framing.
static byte[] LegacyFrame(Packet packet)
{
    if (packet.Index < 0) return Array.Empty<byte>();
    using var payload = new MemoryStream();
    using var writer = new BinaryWriter(payload);
    typeof(Packet).GetMethod("WritePacket", BindingFlags.Instance | BindingFlags.NonPublic)
        .Invoke(packet, new object[] { writer });
    var data = payload.ToArray();
    if (packet.Compressed) data = Functions.CompressBytes(data);
    using var result = new MemoryStream();
    using var frame = new BinaryWriter(result);
    frame.Write((ushort)(4 + data.Length));
    frame.Write(packet.Index);
    frame.Write(data);
    return result.ToArray();
}

static byte[] Framed(Packet packet) => packet.GetPacketBytes().ToArray();
foreach (Packet p in outgoing.Concat(incoming))
{
    Check(Framed(p).SequenceEqual(LegacyFrame(p)), $"Frame parity {p.GetType()}.");
}

#if !BASELINE
foreach (Packet[] group in new[] { outgoing, incoming })
{
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    foreach (Packet packet in group) packet.WriteFramedPacket(writer);
    Check(stream.ToArray().SequenceEqual(group.SelectMany(LegacyFrame)), "Concatenated batch parity.");
}
#endif

foreach (var (isServer, group) in new[] { (true, incoming), (false, outgoing) })
{
    Packet.IsServer = isServer;
    byte[] frames = group.SelectMany(LegacyFrame).ToArray();
    // Every possible two-chunk split, including partial headers and payloads.
    for (int split = 0; split <= frames.Length; split++)
    {
        var actual = new List<Packet>();
        ParseChunks(frames, new[] { split, frames.Length - split }, actual.Add);
        Check(actual.Count == group.Length, $"Fragment count {split}.");
        Check(actual.SelectMany(Framed).SequenceEqual(frames), $"Fragment byte/order parity {split}.");
    }
}

// Largest valid frame crosses multiple socket reads. Complete packets after
// the fragment must be decoded in order without including adjacent bytes.
Packet.IsServer = true;
var huge = new C.ReportIssue { Image = new byte[ushort.MaxValue - 16], ImageSize = 65519, ImageChunk = 2 };
byte[] hugeBytes = Framed(huge).Concat(Framed(incoming[5])).ToArray();
var maxFrame = new List<Packet>();
ParseChunks(hugeBytes, ChunkSizes(hugeBytes.Length, 8192), maxFrame.Add);
Check(maxFrame.Count == 2 && maxFrame[0] is C.ReportIssue report &&
    report.Image.Length == huge.Image.Length && report.ImageChunk == 2 && maxFrame[1] is C.KeepAlive,
    "65,535-byte frame plus a subsequent keepalive.");

#if !BASELINE
// Invalid payload lengths must be bounded to their own frame, even if the
// next valid frame has enough bytes to satisfy the malformed payload.
var goodFrame = Framed(incoming[5]);
foreach (ushort badLength in new ushort[] { 0, 1, 2, 3, 4, 5, 6 })
{
    byte[] data = new byte[4 + goodFrame.Length];
    BitConverter.GetBytes(badLength).CopyTo(data, 0);
    BitConverter.GetBytes((short)ClientPacketIds.KeepAlive).CopyTo(data, 2);
    goodFrame.CopyTo(data, 4);
    int offset = 0;
    bool rejected = false;
    try { Packet.ReceivePacket(data, ref offset, data.Length); }
    catch (InvalidDataException) { rejected = true; }
    Check(rejected && offset == 0, $"Malformed length {badLength} cannot consume another frame.");
}
byte[] unknown = new byte[] { 4, 0, 255, 127 }.Concat(goodFrame).ToArray();
int unknownOffset = 0;
bool unknownRejected = false;
try { Packet.ReceivePacket(unknown, ref unknownOffset, unknown.Length); }
catch (InvalidDataException) { unknownRejected = true; }
Check(unknownRejected && unknownOffset == 0, "Unknown client opcode must not consume the next frame.");
#endif

// Real MirConnection, not a mock: handshake, split header, concatenated
// requests, then ordered server responses over an ephemeral loopback socket.
using (var listener = new TcpListener(IPAddress.Loopback, 0))

{
    listener.Start();
    using var peer = new TcpClient();
    peer.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
    peer.ReceiveTimeout = 4000;
    using var socket = listener.AcceptTcpClient();
    var connection = new MirConnection(7654321, socket);
    bool checkVersion = Settings.CheckVersion;
    Settings.CheckVersion = false;
    try
    {
        connection.Process();
        byte[] connectedBytes = Framed(new S.Connected());
        byte[] first = new byte[connectedBytes.Length];
        peer.GetStream().ReadExactly(first);
        Check(first.SequenceEqual(connectedBytes), "Socket initial connected frame.");

        byte[] login = Framed(incoming[0]);
        peer.GetStream().Write(login, 0, 3);
        Thread.Sleep(25);
        connection.Process();
        Check(connection.Stage == GameStage.None, "Partial header has no gameplay effect.");
        byte[] rest = login.Skip(3).Concat(Framed(new C.KeepAlive { Time = 10 }))
            .Concat(Framed(new C.KeepAlive { Time = 11 })).ToArray();
        peer.GetStream().Write(rest);
        byte[] expected = Framed(new S.ClientVersion { Result = 1 })
            .Concat(Framed(new S.KeepAlive { Time = 10 })).Concat(Framed(new S.KeepAlive { Time = 11 })).ToArray();
        byte[] reply = new byte[expected.Length];
        var deadline = Stopwatch.StartNew();
        int read = 0;
        while (read < reply.Length && deadline.ElapsedMilliseconds < 4000)
        {
            connection.Process();
            if (peer.Available == 0) { Thread.Sleep(1); continue; }
            read += peer.GetStream().Read(reply, read, Math.Min(peer.Available, reply.Length - read));
        }
        Check(read == reply.Length && reply.SequenceEqual(expected) && connection.Stage == GameStage.Login,
            "Real handshake and ordered keepalive replies.");
        peer.GetStream().Write(hugeBytes);
        byte[] maxReply = Framed(new S.KeepAlive { Time = 987654321 });
        byte[] actualMaxReply = new byte[maxReply.Length];
        deadline.Restart();
        read = 0;
        while (read < actualMaxReply.Length && deadline.ElapsedMilliseconds < 4000)
        {
            connection.Process();
            if (peer.Available == 0) { Thread.Sleep(1); continue; }
            read += peer.GetStream().Read(actualMaxReply, read, Math.Min(peer.Available, actualMaxReply.Length - read));
        }
        Check(read == actualMaxReply.Length && maxReply.SequenceEqual(actualMaxReply),
            "Real maximum-size fragmented report followed by keepalive.");
        connection.SendDisconnect(21);
        byte[] bye = new byte[Framed(new S.Disconnect { Reason = 21 }).Length];
        peer.GetStream().ReadExactly(bye);
        Check(bye.SequenceEqual(Framed(new S.Disconnect { Reason = 21 })), "Real disconnect frame.");
    }
    finally
    {
        connection.Disconnect(21);
        Settings.CheckVersion = checkVersion;
    }
}
Console.WriteLine($"PASS: {checks} network regression checks.");

if (!args.Contains("--benchmark")) return;

// Same 256-packet batches and 8 KiB socket chunks in both builds. Serialize
// real movement/chat/update packets, then decode a mixed request workload.
Packet[] sendBatch = Enumerable.Range(0, 256).Select(i => outgoing[4 + i % 4]).ToArray();
byte[] receiveData = Enumerable.Range(0, 512).SelectMany(i => Framed(incoming[1 + i % 6])).ToArray();
int[] chunks = ChunkSizes(receiveData.Length, 8192);
byte[] receiveBuffer = new byte[8192];
byte[] smallReceive = Enumerable.Range(0, 4).SelectMany(i => Framed(incoming[i + 1])).ToArray();
int[] smallChunks = ChunkSizes(smallReceive.Length, 8192);
long sink = 0;
void SerializeBatch()
{
#if BASELINE
    var data = new List<byte>();
    foreach (Packet p in sendBatch) data.AddRange(p.GetPacketBytes());
    sink += data.ToArray().Length;
#else
    using var data = new MemoryStream();
    using var batchWriter = new BinaryWriter(data);
    foreach (Packet p in sendBatch) p.WriteFramedPacket(batchWriter);
    sink += data.Length;
    GC.KeepAlive(data.GetBuffer());
#endif
}
void ParseBatch() => ParseChunks(receiveData, chunks, p => sink += p.Index, receiveBuffer);
void ParseSmallBatch() => ParseChunks(smallReceive, smallChunks, p => sink += p.Index, receiveBuffer);
static void Benchmark(string name, Action operation, int count)
{
    for (int i = 0; i < 150; i++) operation();
    var trials = new List<(double Milliseconds, double CpuMilliseconds, long Allocated)>();
    using var process = Process.GetCurrentProcess();
    for (int trial = 0; trial < 5; trial++)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var cpuBefore = process.TotalProcessorTime;
        long before = GC.GetAllocatedBytesForCurrentThread();
        var stopwatch = Stopwatch.StartNew();
        for (int i = 0; i < count; i++) operation();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        trials.Add((stopwatch.Elapsed.TotalMilliseconds,
            (process.TotalProcessorTime - cpuBefore).TotalMilliseconds, allocated));
    }
    Console.WriteLine($"{name}: {count} batches; median {trials.Select(t => t.Milliseconds).Order().ElementAt(2):F2} ms, " +
        $"{trials.Select(t => t.CpuMilliseconds).Order().ElementAt(2):F2} CPU ms, " +
        $"{trials.Select(t => t.Allocated).Order().ElementAt(2):N0} bytes; trials " +
        string.Join(", ", trials.Select(t => $"{t.Milliseconds:F1} ms")));
}
Benchmark("serialize", SerializeBatch, 5000);
Benchmark("receive (512 packets)", ParseBatch, 2000);
Benchmark("receive (4 packets)", ParseSmallBatch, 100000);
GC.KeepAlive(sink);

static int[] ChunkSizes(int total, int size) => Enumerable.Range(0, (total + size - 1) / size)
    .Select(i => Math.Min(size, total - i * size)).ToArray();

static void ParseChunks(byte[] source, int[] chunks, Action<Packet> accept, byte[] reusableBuffer = null)
{
    int position = 0;
#if BASELINE
    byte[] pending = Array.Empty<byte>();
    foreach (int chunk in chunks)
    {
        byte[] joined = new byte[pending.Length + chunk];
        Buffer.BlockCopy(pending, 0, joined, 0, pending.Length);
        Buffer.BlockCopy(source, position, joined, pending.Length, chunk);
        position += chunk;
        pending = joined;
        Packet packet;
        while ((packet = Packet.ReceivePacket(pending, out pending)) != null) accept(packet);
    }
    if (pending.Length != 0) throw new InvalidDataException("Undecoded tail.");
#else
    // Same buffering policy as MirConnection: socket fills the available
    // region directly and only the fragmented final frame is compacted.
    byte[] buffer = reusableBuffer ?? new byte[8192];
    int pending = 0;
    foreach (int chunk in chunks)
    {
        if (buffer.Length - pending < chunk)
            Array.Resize(ref buffer, Math.Max(buffer.Length * 2, pending + chunk));
        Buffer.BlockCopy(source, position, buffer, pending, chunk);
        position += chunk;
        pending += chunk;
        int offset = 0;
        Packet packet;
        while ((packet = Packet.ReceivePacket(buffer, ref offset, pending)) != null) accept(packet);
        pending -= offset;
        if (pending > 0 && offset != 0) Buffer.BlockCopy(buffer, offset, buffer, 0, pending);
    }
    if (pending != 0) throw new InvalidDataException("Undecoded tail.");
#endif
}
