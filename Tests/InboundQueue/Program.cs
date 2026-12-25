// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;

string original = Directory.GetCurrentDirectory();
var temporary = Directory.CreateTempSubdirectory("crystal-inbound-tests-");
Directory.SetCurrentDirectory(temporary.FullName);
int checks = 0;
int originalPackets = Settings.MaxDecodedPacketsPer5Seconds, originalBytes = Settings.MaxInboundBytesPer5Seconds;
bool originalDirection = Packet.IsServer;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    checks++;
}
static long Metric(MirConnection connection, string property) =>
    Convert.ToInt64(typeof(MirConnection).GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(connection));
static void SetTime(long value) => typeof(Envir).GetProperty(nameof(Envir.Time)).SetValue(Envir.Main, value);
static void Invalidate(HumanObject actor) => typeof(HumanObject).GetMethod("InvalidateDeferredActions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(actor, null);
static void Await(Func<bool> predicate, string description)
{
    if (!SpinWait.SpinUntil(predicate, 5000)) throw new TimeoutException(description);
}
static byte[] Frame(Packet packet) => packet.GetPacketBytes().ToArray();
static byte[] KeepAlives(int count, int start = 0) =>
    Enumerable.Range(start, count).SelectMany(i => Frame(new C.KeepAlive { Time = i })).ToArray();
static PlayerObject Player(MirConnection connection, long actionTime)
{
    var player = (PlayerObject)RuntimeHelpers.GetUninitializedObject(typeof(PlayerObject));
    player.Info = new CharacterInfo { Name = "Disposable inbound player" };
    player.Connection = connection;
    player.ActionTime = actionTime;
    // A cooldown can expire and still encounter native movement restrictions;
    // Turn sends its usual location acknowledgement without touching a live map.
    player.CurrentPoison = PoisonType.Paralysis;
    connection.Player = player;
    connection.Stage = GameStage.Game;
    return player;
}

try
{
    Packet.IsServer = true;
    Settings.MaxDecodedPacketsPer5Seconds = 1000;
    Settings.MaxInboundBytesPer5Seconds = 4 * 1024 * 1024;
    SetTime(1000);
    using (var fixture = new Loopback())
    {
        var c = fixture.Connection;
        fixture.Write(KeepAlives(80));
        Await(() => Metric(c, "InboundQueuedPackets") == 80, "80 coalesced decoded frames");
        Check(Metric(c, "DecodedFrames") == 80 && Metric(c, "InboundQueuedBytes") == 80 * 12,
            "Decoded frame and byte accounting is independent of socket callback count.");
        c.Process();
        long remaining = Metric(c, "InboundQueuedPackets");
        Check(remaining >= 16 && remaining < 80, "One world turn processes at least one and at most 64 packets.");
        while (Metric(c, "InboundQueuedPackets") != 0) c.Process();
        Check(Metric(c, "InboundQueuedBytes") == 0, "Processed reservations are released.");
        var replies = new List<long>();
        while (replies.Count < 80)
        {
            var frame = fixture.ReadFrame();
            if (frame.Id == (short)ServerPacketIds.KeepAlive) replies.Add(BitConverter.ToInt64(frame.Payload));
        }
        Check(replies.SequenceEqual(Enumerable.Range(0, 80).Select(i => (long)i)),
            "Actual dispatcher and ordered socket return every accepted keepalive in FIFO order.");
    }

    // Many individual TCP reads are not many decoded packets.
    Settings.MaxDecodedPacketsPer5Seconds = 2;
    using (var fixture = new Loopback())
    {
        var c = fixture.Connection;
        var bytes = KeepAlives(2);
        for (int i = 0; i < bytes.Length; i++)
        {
            fixture.Write(new[] { bytes[i] });
            int completed = i + 1;
            Await(() => Metric(c, "ReceivedWireBytes") >= completed, "fragment received");
        }
        Await(() => Metric(c, "InboundQueuedPackets") == 2, "two fragmented frames decoded");
        Check(Metric(c, "DecodedFrames") == 2 && Metric(c, "InboundRejected") == 0,
            "Fragmented legitimate frames do not consume one rate token per callback.");
        fixture.Write(KeepAlives(1, 2));
        Await(() => Metric(c, "InboundRejected") == 1, "decoded rate limit");
        Check(Metric(c, "DecodedFrames") == 3 && Metric(c, "InboundQueuedPackets") == 2,
            "Actual decoded count rejects the first over-limit frame before queueing.");
        c.Process();
        Check(!c.Connected, "Rate rejection closes on the world thread without dispatching more input.");
    }

    Settings.MaxDecodedPacketsPer5Seconds = 10000;
    using (var fixture = new Loopback())
    {
        var c = fixture.Connection;
        fixture.Write(KeepAlives(513));
        Await(() => Metric(c, "InboundRejected") == 1, "packet backlog bound");
        Check(Metric(c, "InboundQueuedPackets") == 512 && Metric(c, "InboundPeak") == 512,
            "Queued packet count remains hard bounded without draining the world.");
        c.Process();
        Check(!c.Connected, "Backlog overflow fails closed instead of silently dropping a transaction.");
    }

    Settings.MaxInboundBytesPer5Seconds = 16 * 1024 * 1024;
    using (var fixture = new Loopback())
    {
        var c = fixture.Connection;
        byte[] frame = Frame(new C.ReportIssue { Image = new byte[65519], ImageSize = 65519 });
        for (int i = 0; i < 33; i++) fixture.Write(frame);
        Await(() => Metric(c, "InboundRejected") == 1, "wire backlog bound");
        Check(Metric(c, "InboundQueuedPackets") == 32 && Metric(c, "InboundQueuedBytes") <= 2 * 1024 * 1024,
            "Maximum-size valid frames obey the independent wire-size queue cap.");
        c.Process();
        Check(!c.Connected, "Byte backlog overflow closes safely.");
    }

    Settings.MaxDecodedPacketsPer5Seconds = 1000;
    Settings.MaxInboundBytesPer5Seconds = 4 * 1024 * 1024;
    SetTime(1000);
    using (var fixture = new Loopback())
    {
        var c = fixture.Connection;
        var player = Player(c, 1100);
        fixture.Write(Frame(new C.Turn { Direction = MirDirection.Up }));
        Await(() => Metric(c, "InboundQueuedPackets") == 1, "one legacy action");
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 1 && Metric(c, "ExpiredRetries") == 0,
            "Ordinary legacy action is deferred while native cooldown is active.");
        int reserved = (int)Metric(c, "InboundQueuedBytes");
        for (int i = 0; i < 5; i++) c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 1 && Metric(c, "InboundQueuedBytes") == reserved,
            "Repeated cooldown checks neither duplicate nor re-reserve a deferred action.");
        fixture.Write(KeepAlives(1, 42));
        Await(() => Metric(c, "InboundQueuedPackets") == 2, "fresh keepalive behind retry");
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 1,
            "A fresh packet can pass a still-cooling legacy retry.");
        SetTime(1100);
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 0 && Metric(c, "ExpiredRetries") == 0,
            "Original retry executes on native cooldown boundary, without added delay or expiry.");
        bool keepAlive = false, location = false;
        while (!keepAlive || !location)
        {
            var frame = fixture.ReadFrame();
            if (frame.Id == (short)ServerPacketIds.KeepAlive) keepAlive = BitConverter.ToInt64(frame.Payload) == 42;
            if (frame.Id == (short)ServerPacketIds.UserLocation) location = true;
        }
        Check(keepAlive && location, "Actual native Turn acknowledgement and keepalive are returned.");

        void DeferTurn()
        {
            player.ActionTime = Envir.Main.Time + 100;
            fixture.Write(Frame(new C.Turn()));
            Await(() => Metric(c, "InboundQueuedPackets") == 1, "new action to defer");
            c.Process();
            Check(Metric(c, "InboundQueuedPackets") == 1, "Action queued for bounded retry.");
        }
        DeferTurn();
        Invalidate(player); // Same-map teleport/death/despawn hooks use this epoch.
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 0 && Metric(c, "ExpiredRetries") == 1,
            "An invalidated actor epoch cancels a stale action before dispatch.");
        DeferTurn();
        player.CurrentMap = new Map(new MapInfo { Index = 1 });
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 0 && Metric(c, "ExpiredRetries") == 2,
            "Changing map invalidates the deferred action.");
        DeferTurn();
        player.Dead = true;
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 0 && Metric(c, "ExpiredRetries") == 3,
            "A dead actor cannot execute deferred actions.");
        player.Dead = false;

        var hero = (WarriorHero)RuntimeHelpers.GetUninitializedObject(typeof(WarriorHero));
        hero.ActionTime = 2000;
        player.Hero = hero;
        fixture.Write(Frame(new C.Magic { ObjectID = hero.ObjectID }));
        Await(() => Metric(c, "InboundQueuedPackets") == 1, "hero spell to defer");
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 1, "A cooling hero spell is deferred natively.");
        player.Hero = null;
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 0 && Metric(c, "ExpiredRetries") == 4,
            "A despawned hero spell cannot fall back to the player actor.");

        DeferTurn();
        // Keep the connection itself live while advancing the synthetic clock.
        SetTime(10000);
        fixture.Write(KeepAlives(1, 43));
        Await(() => Metric(c, "InboundQueuedPackets") == 2, "refresh connection before retry expiry");
        // Maintain a cooldown beyond the original retry lifetime.
        player.ActionTime = 13000;
        c.Process();
        var keepAliveReply = fixture.ReadFrame();
        Check(keepAliveReply.Id == (short)ServerPacketIds.KeepAlive,
            "Fresh traffic keeps the connection alive during a long native cooldown.");
        SetTime(12100);
        c.Process();
        Check(Metric(c, "InboundQueuedPackets") == 0 && Metric(c, "ExpiredRetries") == 5,
            "A legacy packet cannot survive unbounded retry age.");
        var correction = fixture.ReadFrame();
        Check(correction.Id == (short)ServerPacketIds.UserLocation,
            "An expired input in the unchanged live context returns the native location correction.");
    }

    SetTime(1000);
    using (var fixture = new Loopback())
    {
        var c = fixture.Connection;
        Player(c, 5000);
        fixture.Write(Enumerable.Repeat(Frame(new C.Turn()), 129).SelectMany(x => x).ToArray());
        Await(() => Metric(c, "InboundQueuedPackets") == 129, "deferred limit input");
        for (int i = 0; i < 10 && c.Connected; i++) c.Process();
        Check(Metric(c, "InboundRejected") == 1 && !c.Connected,
            "A cooldown flood cannot create an unbounded deferred queue.");
    }

    // Typical normal input requires one native Process turn, not an artificial
    // additional server buffering delay. Report measured local loopback RTT
    // with an immediate caller-driven world turn; no production network claim.
    SetTime(1000);
    using (var fixture = new Loopback())
    {
        var c = fixture.Connection;
        c.Process();
        fixture.ReadFrame(); // Connected.
        long[] timings = new long[100];
        for (int i = 0; i < timings.Length; i++)
        {
            long begin = Stopwatch.GetTimestamp();
            fixture.Write(KeepAlives(1, i));
            Await(() => Metric(c, "InboundQueuedPackets") == 1, "single normal input");
            c.Process();
            var response = fixture.ReadFrame();
            Check(response.Id == (short)ServerPacketIds.KeepAlive && BitConverter.ToInt64(response.Payload) == i &&
                Metric(c, "InboundQueuedPackets") == 0, "Normal input is handled in a single world turn.");
            timings[i] = Stopwatch.GetTimestamp() - begin;
        }
        Array.Sort(timings);
        Console.WriteLine($"Loopback 100 sequential normal inputs: median={timings[50] * 1000.0 / Stopwatch.Frequency:F3}ms, p95={timings[94] * 1000.0 / Stopwatch.Frequency:F3}ms; all one world turn.");
    }
    Console.WriteLine($"PASS: {checks} inbound queue checks.");
}
finally
{
    Settings.MaxDecodedPacketsPer5Seconds = originalPackets;
    Settings.MaxInboundBytesPer5Seconds = originalBytes;
    Packet.IsServer = originalDirection;
    Directory.SetCurrentDirectory(original);
    temporary.Delete(recursive: true);
}

sealed class Loopback : IDisposable
{
    private readonly TcpClient client;
    private readonly TcpListener listener;
    private readonly BinaryReader reader;
    public MirConnection Connection { get; }

    public Loopback()
    {
        listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        client = new TcpClient { NoDelay = true, ReceiveTimeout = 5000, SendTimeout = 5000 };
        client.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        Connection = new MirConnection(1, listener.AcceptTcpClient());
        reader = new BinaryReader(client.GetStream());
    }
    public void Write(byte[] bytes) => client.GetStream().Write(bytes);
    public (short Id, byte[] Payload) ReadFrame()
    {
        ushort length = reader.ReadUInt16();
        short id = reader.ReadInt16();
        if (length < 4) throw new InvalidDataException("Invalid outbound frame.");
        byte[] payload = reader.ReadBytes(length - 4);
        if (payload.Length != length - 4) throw new EndOfStreamException();
        return (id, payload);
    }
    public void Dispose()
    {
        Connection.Disconnect(20);
        reader.Dispose();
        client.Dispose();
        listener.Stop();
    }
}
