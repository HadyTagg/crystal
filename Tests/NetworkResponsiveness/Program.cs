// SPDX-License-Identifier: GPL-3.0-only
// Actual MirConnection request/response; synthetic loopback clients, no accounts or world.
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Server;
using Server.MirNetwork;
using C = ClientPackets;
using S = ServerPackets;

var original = Directory.GetCurrentDirectory();
var fixture = Directory.CreateTempSubdirectory("crystal-net-latency-");
Directory.SetCurrentDirectory(fixture.FullName);
Packet.IsServer = true;
Settings.CheckVersion = false;
// Exclude the historical TCP callback rate limit from this latency fixture;
// decoded-frame/backlog protection is exercised separately by regression tests.
Settings.MaxPacket = ushort.MaxValue;
try
{
    var scenarios = args.Contains("--scale")
        ? new[] { (Clients: 100, Fragment: false), (Clients: 200, Fragment: false), (Clients: 200, Fragment: true) }
        : new[] { (Clients: 1, Fragment: false), (Clients: 32, Fragment: false), (Clients: 32, Fragment: true) };
    foreach (var scenario in scenarios)
        await Measure(scenario.Clients, scenario.Fragment);
}
finally
{
    Directory.SetCurrentDirectory(original);
    fixture.Delete(recursive: true);
}

static byte[] Frame(Packet p) => p.GetPacketBytes().ToArray();
static async Task Expect(NetworkStream stream, byte[] expected, CancellationToken token)
{
    byte[] actual = new byte[expected.Length];
    await stream.ReadExactlyAsync(actual, token);
    if (!actual.AsSpan().SequenceEqual(expected)) throw new InvalidDataException("Wrong or out-of-order response.");
}

static async Task Measure(int clients, bool fragment)
{
    const int warmup = 10, samples = 60;
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    var peers = new List<TcpClient>();
    var connections = new List<MirConnection>();
    using var stop = new CancellationTokenSource();
    Exception pumpFailure = null;
    Thread pump = null;
    try
    {
        for (int i = 0; i < clients; i++)
        {
            var peer = new TcpClient { NoDelay = true };
            peer.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
            peers.Add(peer);
            var server = listener.AcceptTcpClient();
            connections.Add(new MirConnection(100000 + i, server));
        }
        pump = new Thread(() =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    // Match roughly the existing 10ms game-loop slice, without
                    // running real maps or adding delay in production code.
                    long start = Stopwatch.GetTimestamp();
                    foreach (var connection in connections) connection.Process();
                    double remaining = 10 - Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    if (remaining > 0) stop.Token.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(remaining));
                }
            }
            catch (Exception error) { pumpFailure = error; deadline.Cancel(); }
        }) { IsBackground = true };
        pump.Start();
        int completedHandshakes = 0;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = peers.Select(async (peer, index) =>
        {
            using var _ = peer;
            var stream = peer.GetStream();
            var token = deadline.Token;
            await Expect(stream, Frame(new S.Connected()), token);
            await stream.WriteAsync(Frame(new C.ClientVersion { VersionHash = new byte[] { 0, 2, 5, 7 }, ProtocolVersion = C.ClientVersion.CurrentProtocolVersion }), token);
            await Expect(stream, Frame(new S.ClientVersion { Result = 1 }), token);
            Interlocked.Increment(ref completedHandshakes);
            if (Volatile.Read(ref completedHandshakes) == clients) ready.TrySetResult();
            await ready.Task.WaitAsync(token);
            var latencies = new double[samples];
            var rng = new Random(20261225 + index);
            for (int i = 0; i < warmup + samples; i++)
            {
                // Varied pacing avoids all clients falling on the same tick.
                await Task.Delay(rng.Next(1, 7), token);
                long value = (long)(index + 1) * 100000 + i;
                byte[] request = Frame(new C.KeepAlive { Time = value });
                byte[] expected = Frame(new S.KeepAlive { Time = value });
                long start = Stopwatch.GetTimestamp();
                if (fragment && i % 3 == 0)
                {
                    await stream.WriteAsync(request.AsMemory(0, 3), token);
                    await Task.Delay(rng.Next(2, 10), token);
                    await stream.WriteAsync(request.AsMemory(3), token);
                }
                else await stream.WriteAsync(request, token);
                await Expect(stream, expected, token);
                if (i >= warmup) latencies[i - warmup] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            return latencies;
        }).ToArray();
        double[] times = (await Task.WhenAll(tasks)).SelectMany(x => x).Order().ToArray();
        if (pumpFailure != null) throw new Exception("Game tick fixture failed.", pumpFailure);
        double Percentile(double p) => times[Math.Min(times.Length - 1, (int)Math.Ceiling(p * times.Length) - 1)];
        Console.WriteLine(JsonSerializer.Serialize(new { clients, fragmented = fragment, samples = times.Length, p50Ms = Percentile(.5), p95Ms = Percentile(.95), p99Ms = Percentile(.99), maxMs = times[^1], allConfirmed = times.Length == clients * samples }));
    }
    finally
    {
        stop.Cancel();
        if (pump != null && !pump.Join(3000)) throw new InvalidOperationException("Game tick fixture failed to stop.");
        foreach (var connection in connections) connection.Disconnect(21);
        foreach (var peer in peers) peer.Dispose();
    }
}
