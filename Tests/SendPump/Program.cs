// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using Server;
using Server.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}
static byte[] Frame(Packet p) => p.GetPacketBytes().ToArray();
static void Send(TcpClient peer, Packet packet) => peer.GetStream().Write(Frame(packet));
static byte[] Read(TcpClient peer, int size)
{
    var result = new byte[size];
    peer.GetStream().ReadExactly(result);
    return result;
}
static (TcpListener listener, TcpClient peer, TcpClient socket, MirConnection connection) Pair()
{
    var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var peer = new TcpClient { NoDelay = true, ReceiveTimeout = 10000 };
    peer.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
    var socket = listener.AcceptTcpClient();
    return (listener, peer, socket, new MirConnection(43781, socket));
}
static void WaitUntil(Func<bool> condition, string message)
{
    var timer = Stopwatch.StartNew();
    while (!condition())
    {
        if (timer.ElapsedMilliseconds > 10000) throw new InvalidOperationException(message);
        Thread.Yield();
    }
}

#if !BASELINE
static async Task Fake()
{
    var calls = Channel.CreateUnbounded<(byte[] bytes, TaskCompletionSource<int> completion)>();
    int active = 0, peak = 0;
    var pump = new OrderedSendPump(async (bytes, cancellation) =>
    {
        int now = Interlocked.Increment(ref active);
        peak = Math.Max(peak, now);
        var completion = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        calls.Writer.TryWrite((bytes.ToArray(), completion));
        try { return await completion.Task.WaitAsync(cancellation); }
        finally { Interlocked.Decrement(ref active); }
    }, 32);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    Check(pump.TryEnqueue(new byte[] {1,2,3,4}, 4), "Accept first");
    var first = await calls.Reader.ReadAsync(timeout.Token);
    Check(first.bytes.SequenceEqual(new byte[] {1,2,3,4}), "First offer");
    Check(pump.TryEnqueue(new byte[] {5,6,7}, 3), "Accept second");
    Check(!calls.Reader.TryRead(out _) && pump.PendingBytes == 7 && pump.HighWaterBytes == 7,
        "Only one outstanding call and correct pending accounting");
    first.completion.SetResult(2);
    var tail = await calls.Reader.ReadAsync(timeout.Token);
    Check(tail.bytes.SequenceEqual(new byte[] {3,4}) && pump.PendingBytes == 5, "Resume exact partial offset");
    tail.completion.SetResult(2);
    var second = await calls.Reader.ReadAsync(timeout.Token);
    Check(second.bytes.SequenceEqual(new byte[] {5,6,7}), "Second batch after complete first");
    pump.Complete();
    Check(!pump.TryEnqueue(new byte[] {8}, 1), "Reject after terminal");
    second.completion.SetResult(3);
    WaitUntil(() => pump.IsDrained, "Drain completion");
    Check(pump.PendingBytes == 0 && pump.Failure == null && peak == 1, "FIFO fully drained without overlap");

    var zero = new OrderedSendPump((_, _) => ValueTask.FromResult(0), 32);
    zero.TryEnqueue(new byte[1], 1);
    Check(zero.Failure is IOException && !zero.TryEnqueue(new byte[1], 1), "Invalid zero completion fails closed");
    var fail = new OrderedSendPump((_, _) => ValueTask.FromException<int>(new SocketException()), 32);
    fail.TryEnqueue(new byte[1], 1);
    Check(fail.Failure is SocketException && fail.PendingBytes == 0, "Socket failure not swallowed");
    var over = new OrderedSendPump(async (_, token) =>
    {
        await Task.Delay(Timeout.Infinite, token);
        return 1;
    }, 8);
    Check(over.TryEnqueue(new byte[6], 1), "Resident cap accepts first capacity");
    Check(!over.TryEnqueue(new byte[3], 1) && over.Failure is IOException && over.PendingBytes == 0,
        "Backpressure counts retained capacity, not wire length");
    over.Abort();
    var abort = new OrderedSendPump(async (_, token) =>
    {
        await Task.Delay(Timeout.Infinite, token);
        return 1;
    }, 8);
    Check(abort.TryEnqueue(new byte[4], 4), "Abort setup");
    abort.Abort();
    Check(!abort.TryEnqueue(new byte[1], 1) && abort.PendingBytes == 0, "Abort releases queue and rejects new work");
    Console.WriteLine("PASS: deterministic partial writes, single outstanding send, zero/exception, capacity and abort.");
}

static void TerminalOrdering()
{
    var (listener, peer, socket, connection) = Pair();
    using (listener) using (peer) using (socket)
    {
        try
        {
            connection.Enqueue(new S.KeepAlive { Time = 123 });
            connection.SendDisconnect(7);
            connection.Enqueue(new S.KeepAlive { Time = 456 });
            var expected = Frame(new S.Connected()).Concat(Frame(new S.KeepAlive { Time = 123 }))
                .Concat(Frame(new S.Disconnect { Reason = 7 })).ToArray();
            Check(Read(peer, expected.Length).SequenceEqual(expected), "Terminal follows unflushed greeting and data");
            WaitUntil(() => { connection.Process(); return !connection.Connected; }, "Terminal connection closed");
            Check(peer.GetStream().ReadByte() == -1, "No bytes after terminal");
        }
        finally { connection.Disconnect(20); }
    }

    (listener, peer, socket, connection) = Pair();
    using (listener) using (peer) using (socket)
    {
        try
        {
            Send(peer, new C.ClientVersion { ProtocolVersion = 2, VersionHash = new byte[] {1} });
            // Wait for actual decoder to queue the version; Process then seals
            // the outgoing queue without bypassing the greeting.
            WaitUntil(() =>
            {
                connection.Process();
                return connection.Disconnecting;
            }, "Previous protocol 2 was not rejected");
            var expected = Frame(new S.Connected()).Concat(Frame(new S.ClientVersion { Result = 2 })).ToArray();
            Check(Read(peer, expected.Length).SequenceEqual(expected), "Version rejection ordered and exact");
        }
        finally { connection.Disconnect(20); }
    }
    Console.WriteLine("PASS: loopback terminal, version rejection, greeting and exact order.");
}

static void SlowReader()
{
    var (listener, peer, socket, connection) = Pair();
    using (listener) using (peer) using (socket)
    {
        try
        {
            socket.SendBufferSize = 4096;
            peer.ReceiveBufferSize = 4096;
            int rows = 250;
            var expected = new MemoryStream();
            expected.Write(Frame(new S.Connected()));
            for (int i = 0; i < rows; i++)
            {
                var packet = new S.Chat { Type = ChatType.Hint, Message = $"{i:D5}:" + new string('x', 1500) };
                connection.Enqueue(packet);
                expected.Write(Frame(packet));
            }
            var start = Stopwatch.GetTimestamp();
            connection.Process();
            // Queue a terminal while the tiny sender buffer is backpressured.
            connection.SendDisconnect(8);
            expected.Write(Frame(new S.Disconnect { Reason = 8 }));
            double dispatch = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            byte[] actual = Read(peer, (int)expected.Length);
            Check(actual.AsSpan().SequenceEqual(expected.GetBuffer().AsSpan(0, (int)expected.Length)),
                "Slow-reader stream identical across multiple in-flight batches");
            Check(connection.SendHighWaterBytes > 0, "Send metrics recorded");
            WaitUntil(() => { connection.Process(); return !connection.Connected; }, "Slow-reader terminal close");
            Console.WriteLine($"PASS: slow loopback reader {actual.Length:N0} exact bytes, backlog high-water {connection.SendHighWaterBytes:N0} B, caller dispatch {dispatch:F3} ms.");
        }
        finally { connection.Disconnect(20); }
    }
}
#endif

static void Benchmark()
{
    var (listener, peer, socket, connection) = Pair();
    using (listener) using (peer) using (socket)
    {
        try
        {
            connection.Process();
            Check(Read(peer, Frame(new S.Connected()).Length).SequenceEqual(Frame(new S.Connected())), "Greeting");
            var samples = new List<double>();
            for (int i = 0; i < 550; i++)
            {
                var request = Frame(new C.KeepAlive { Time = i });
                var expected = Frame(new S.KeepAlive { Time = i });
                var start = Stopwatch.GetTimestamp();
                peer.GetStream().Write(request);
                WaitUntil(() =>
                {
                    connection.Process();
                    return peer.Available >= expected.Length;
                }, "Warm request/response timeout");
                var reply = Read(peer, expected.Length);
                double micros = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                Check(reply.SequenceEqual(expected), "Ordinary keepalive exact bytes/order");
                if (i >= 50) samples.Add(micros);
            }
            samples.Sort();
            Console.WriteLine($"Loopback sequential keepalive, 500 measured after 50 warmups, microseconds p50/p95/p99 = {samples[249]:F1}/{samples[474]:F1}/{samples[494]:F1}.");
        }
        finally { connection.Disconnect(20); }
    }
}

var original = Directory.GetCurrentDirectory();
var working = Directory.CreateTempSubdirectory("crystal-sendpump-");
ushort previousLimit = Settings.MaxPacket;
try
{
    Directory.SetCurrentDirectory(working.FullName);
    Packet.IsServer = true;
    Settings.MaxPacket = ushort.MaxValue; // Only the isolated comparison; no rate-limit artefact.
    if (args.SequenceEqual(new[] {"--benchmark"}))
    {
        Benchmark();
        return;
    }
#if !BASELINE
    await Fake();
    TerminalOrdering();
    SlowReader();
#endif
    Benchmark();
}
finally
{
    Settings.MaxPacket = previousLimit;
    Directory.SetCurrentDirectory(original);
    working.Delete(true);
}
