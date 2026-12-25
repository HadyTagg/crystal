// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using Server;
using Server.MirEnvir;
using C = ClientPackets;

if (args.Length < 2) throw new ArgumentException("GameplayScale <fresh-disposable-seed-copy> <--prepare|sample seconds>");
string world = Path.GetFullPath(args[0]);
if (Path.GetFileName(world).Equals("Jev", StringComparison.OrdinalIgnoreCase) ||
    !File.Exists(Path.Combine(world, ".disposable-perf-world")) ||
    !File.Exists(Path.Combine(world, "Server.MirDB")) || File.Exists(Path.Combine(world, "Server.MirADB")))
    throw new InvalidOperationException("Fresh disposable seed marker and no accounts required.");
Directory.SetCurrentDirectory(world);
Packet.IsServer = true;
Settings.Load();
Settings.IPAddress = "127.0.0.1";
Settings.Port = 0;
Settings.StartHTTPService = false;
Settings.CheckVersion = false; // disposable seed has no approved client executable; mandatory protocol still checked
Settings.MaxUser = 250;
if (args[1] == "--prepare")
{
    if (!Envir.Edit.LoadDB()) throw new InvalidOperationException("Seed metadata could not be read.");
    var maps = Directory.GetFiles("Maps").Where(p => Path.GetExtension(p).Equals(".map", StringComparison.OrdinalIgnoreCase))
        .GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    int aliases = 0;
    foreach (var map in Envir.Edit.MapInfoList)
    {
        string name = map.FileName + ".map", target = Path.Combine("Maps", name);
        if (File.Exists(target)) continue;
        if (!maps.TryGetValue(name, out string original)) throw new FileNotFoundException(name);
        File.Copy(original, target);
        aliases++;
    }
    Console.WriteLine($"Prepared {Envir.Edit.MapInfoList.Count} maps, {aliases} aliases.");
    return;
}

int sampleSeconds = int.Parse(args[1]);
if (sampleSeconds < 5 || sampleSeconds > 120) throw new ArgumentException("Sample seconds 5–120.");
int maxClients = args.Length > 2 ? int.Parse(args[2]) : 200;
int paceMs = args.Length > 3 ? int.Parse(args[3]) : 800;
var checkAttributes = C.ClientVersion.CurrentProtocolVersion >= 3;
if(paceMs<400||paceMs>2000)throw new ArgumentException("Pace 400–2000 ms.");
if (maxClients < 1 || maxClients > 200) throw new ArgumentException("1–200 clients.");
var envir = Envir.Main;
typeof(Envir).GetField("StatusPortEnabled", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(envir, false);
var listenerField = typeof(Envir).GetField("_listener", BindingFlags.Instance | BindingFlags.NonPublic)!;
using var process = Process.GetCurrentProcess();
var started = Stopwatch.StartNew();
var clients = new List<Bot>();
var peerIds = new ConcurrentDictionary<uint, byte>();
var faults = new ConcurrentQueue<string>();
var diagnostics = new ConcurrentQueue<string>();
var connType=typeof(Server.MirNetwork.MirConnection);
var pendingProperty=connType.GetProperty("PendingSendBytes",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
var highProperty=connType.GetProperty("SendHighWaterBytes",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
var queuedProperty=connType.GetProperty("QueuedSendPackets",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
var inboundProperty=connType.GetProperty("InboundPeak",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
long ReadMetric(PropertyInfo property,object instance)=>property?.GetValue(instance) is int value?value:0;
async Task Drain()
{
    while (MessageQueue.Instance.MessageLog.TryDequeue(out string line))
    {
        if (line.Contains("Exception") || line.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("worker", StringComparison.OrdinalIgnoreCase) &&
            (line.Contains("timeout", StringComparison.OrdinalIgnoreCase)||line.Contains("failure",StringComparison.OrdinalIgnoreCase)||
             line.Contains("fault", StringComparison.OrdinalIgnoreCase)))
            faults.Enqueue(line.Trim());
        if(line.Contains("logout",StringComparison.OrdinalIgnoreCase)||line.Contains("logged out",StringComparison.OrdinalIgnoreCase)||
            line.Contains("disconnected",StringComparison.OrdinalIgnoreCase)||line.Contains("backlog",StringComparison.OrdinalIgnoreCase)||
            line.Contains("transport failed",StringComparison.OrdinalIgnoreCase)||line.Contains("timeout",StringComparison.OrdinalIgnoreCase)||
            line.Contains("exception",StringComparison.OrdinalIgnoreCase)||line.Contains("inbound ",StringComparison.OrdinalIgnoreCase))
        { diagnostics.Enqueue(line.Trim()); Console.WriteLine("SERVER: "+line.Trim()); }
    }
    await Task.Yield();
}
try
{
    envir.Start();
    while (envir.Running && started.Elapsed < TimeSpan.FromMinutes(3))
    {
        await Drain();
        if (listenerField.GetValue(envir) is TcpListener listener && listener.Server.IsBound) break;
        await Task.Delay(25);
    }
    if (!envir.Running || listenerField.GetValue(envir) is not TcpListener ready || !ready.Server.IsBound)
        throw new InvalidOperationException($"World startup failed ({envir.MapList.Count} maps). {string.Join(" ", faults.Take(3))}");
    int port = ((IPEndPoint)ready.LocalEndpoint).Port;
    Console.WriteLine(JsonSerializer.Serialize(new { phase = "ready", maps = envir.MapList.Count,
        monsters = envir.MonsterCount, startupMs = started.Elapsed.TotalMilliseconds, cores = Environment.ProcessorCount }));
    await Task.Delay(3000);
    foreach (int target in new[] { Math.Min(100, maxClients), maxClients }.Distinct())
    {
        var loginTimer = Stopwatch.StartNew();
        while (clients.Count < target)
        {
            var batch = Enumerable.Range(clients.Count, Math.Min(10, target - clients.Count))
                .Select(i => new Bot(i, port, peerIds, checkAttributes)).ToArray();
            clients.AddRange(batch);
            await Task.WhenAll(batch.Select(bot => bot.Join()));
            await Drain();
            Console.WriteLine($"Native joins complete: {clients.Count}/{target}; game players {envir.PlayerCount}");
        }
        await Task.Delay(1000);
        if (!envir.Running || envir.PlayerCount != target || clients.Any(c => !c.Alive))
            throw new InvalidOperationException($"Incomplete active joins: server {envir.PlayerCount}, live bots {clients.Count(c => c.Alive)}.");
        double loginSeconds = loginTimer.Elapsed.TotalSeconds;
        foreach (var bot in clients) bot.ResetCounters();
        var allocations = GC.GetTotalAllocatedBytes(true);
        var cpu = process.TotalProcessorTime;
        process.Refresh();
        long rssBefore = process.WorkingSet64;
        var phases = Stopwatch.StartNew();
        int commandsPerBot = sampleSeconds * 1000 / paceMs;
        var workers = clients.Select(bot => bot.WalkSample(commandsPerBot,paceMs)).ToArray();
        var workload = Task.WhenAll(workers);
        var ticks = new List<long>();
        long maxPending=0,maxHighWater=0,maxQueued=0,maxInbound=0;
        while (!workload.IsCompleted)
        {
            ticks.Add(Envir.LastRunTime);
            lock(envir.Connections)foreach(var c in envir.Connections)
            {
                maxPending=Math.Max(maxPending,ReadMetric(pendingProperty,c));
                maxHighWater=Math.Max(maxHighWater,ReadMetric(highProperty,c));
                maxQueued=Math.Max(maxQueued,ReadMetric(queuedProperty,c));
                maxInbound=Math.Max(maxInbound,ReadMetric(inboundProperty,c));
            }
            await Drain();
            await Task.Delay(100);
        }
        await workload;
        var elapsed = phases.Elapsed.TotalMilliseconds;
        process.Refresh();
        double[] samples = clients.SelectMany(c => c.MoveMs).Order().ToArray();
        double Percentile(double p) => samples.Length==0 ? -1 : samples[(int)Math.Ceiling(p * samples.Length) - 1];
        double P95(IEnumerable<double> source){var arr=source.Order().ToArray();return arr.Length==0?-1:arr[(int)Math.Ceiling(.95*arr.Length)-1];}
        long totalAccepted = clients.Sum(c => c.Accepted), corrected = clients.Sum(c => c.Corrected),
            unexpected = clients.Sum(c => c.Unexpected), peerUpdates = clients.Sum(c => c.PeerMoves);
        // Compare client-authoritative last confirmed location to engine's actual
        // position after all outstanding commands completed.
        await Task.Delay(100);
        int positionMatches = 0, attributeMatches = 0;
        foreach (var bot in clients)
        {
            var player = envir.Players.SingleOrDefault(p => p.ObjectID == bot.ObjectId);
            if (player != null && player.CurrentLocation == bot.Location) positionMatches++;
            if (checkAttributes && player != null &&
                (bot.ReceivesAttributes
                    ? bot.AttributeFrames > 0 && bot.AttributeOwner == player.ObjectID &&
                      bot.AttributeHP == player.Stats[Stat.HP] && bot.AttributeMP == player.Stats[Stat.MP]
                    : bot.AttributeFrames == 0))
                attributeMatches++;
        }
        await Drain();
        Console.WriteLine(JsonSerializer.Serialize(new { phase = "active", target, nativeJoins = clients.Count,
            serverPlayers = envir.PlayerCount, loginSeconds,
            paceMs, commands = samples.Length, expectedCommands=target*commandsPerBot, totalAccepted, corrected, unexpected, positionMatches, peerUpdates,
            acceptedP95Ms=P95(clients.SelectMany(c=>c.AcceptedMs)), correctedP95Ms=P95(clients.SelectMany(c=>c.CorrectedMs)),
            queueMetricsAvailable = pendingProperty != null && highProperty != null && queuedProperty != null && inboundProperty != null,
            peakPendingBytes=pendingProperty==null?(long?)null:maxPending,
            peakSendHighWaterBytes=highProperty==null?(long?)null:maxHighWater,
            peakQueuedPackets=queuedProperty==null?(long?)null:maxQueued,
            peakInboundPackets=inboundProperty==null?(long?)null:maxInbound,
            receivedBytes=clients.Sum(c=>c.PhaseReceivedBytes),
            attributeMatches = checkAttributes ? attributeMatches : (int?)null,
            attributeReceivers = clients.Count(c=>c.ReceivesAttributes),
            attributeFrames = clients.Sum(c=>c.AttributeFrames),
            attributeBytes = clients.Sum(c=>c.AttributeBytes), monsters=envir.MonsterCount, failures=clients.Where(c=>c.Failure!=null).Select(c=>c.Failure).ToArray(),
            p50Ms = Percentile(.5), p95Ms = Percentile(.95), p99Ms = Percentile(.99), maxMs = samples.Length==0 ? -1 : samples[^1],
            elapsedSeconds = elapsed / 1000, cpuMs = (process.TotalProcessorTime-cpu).TotalMilliseconds,
            rssBefore, rssAfter=process.WorkingSet64, managedBytes=GC.GetTotalMemory(false),
            allocated = GC.GetTotalAllocatedBytes(true)-allocations,
            tickSampleMaxMs=ticks.Max(), tickSampleP95Ms=ticks.Order().ElementAt((int)(.95*(ticks.Count-1))),
            errors=faults.Count, alive=clients.Count(c=>c.Alive) }));
        if (samples.Length != target * commandsPerBot || unexpected != 0 || positionMatches != target ||
            (checkAttributes && attributeMatches != target) ||
            !envir.Running || envir.PlayerCount != target || clients.Any(c => !c.Alive || c.Failure != null) || faults.Count != 0)
            throw new InvalidOperationException($"Active sample invariant failed. {string.Join(" ", faults.Take(5))}. Recent diagnostics: {string.Join(" ",diagnostics.TakeLast(10))}");
    }
}
finally
{
    foreach (var bot in clients) bot.Dispose();
    envir.Stop();
}

// Real TCP clients; no client Packet.IsServer change (the server owns it).
// Selective frame parsing avoids a second game engine or reflection on the hot path.
sealed class Bot : IDisposable
{
    readonly TcpClient socket;
    readonly string account, password = "LabPass123";
    readonly int number, port;
    readonly ConcurrentDictionary<uint, byte> peerIds;
    readonly Channel<Frame> control = Channel.CreateUnbounded<Frame>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
    readonly CancellationTokenSource cancel = new();
    NetworkStream stream;
    Task readerTask;
    Task keepaliveTask;
    readonly SemaphoreSlim writeGate=new(1,1);
    long receivedBytes, receiveStart;
    public long PhaseReceivedBytes=>Interlocked.Read(ref receivedBytes)-receiveStart;
    public string Failure{get;private set;}
    readonly object gate = new();
    Point location;
    long peerMoves;
    public Point Location { get { lock(gate) return location; } }
    public uint ObjectId {get; private set;}
    public bool Alive => readerTask != null && !readerTask.IsCompleted;
    public List<double> MoveMs {get;} = new();
    public List<double> AcceptedMs {get;} = new();
    public List<double> CorrectedMs {get;} = new();
    public long PeerMoves => Interlocked.Read(ref peerMoves);
    public long Accepted, Corrected, Unexpected;
    public bool ReceivesAttributes {get;}
    public long AttributeFrames=>Interlocked.Read(ref attributeFrames);
    public long AttributeBytes=>Interlocked.Read(ref attributeBytes);
    long attributeFrames,attributeBytes;
    public uint AttributeOwner {get;private set;}
    public int AttributeHP {get;private set;}
    public int AttributeMP {get;private set;}
    // Additive wire opcodes, use numeric IDs so normal benchmark still
    // compiles against pre-feature protocol-2 baseline libraries.
    const short EffectiveAttributes=281;
    public Bot(int number,int port,ConcurrentDictionary<uint,byte> peerIds,bool receiveAttributes=false)
    {
        this.number=number; this.port=port; this.peerIds=peerIds; ReceivesAttributes=receiveAttributes;
        account=$"LabAcct{number:D3}";
        socket=new TcpClient(new IPEndPoint(IPAddress.Parse($"127.0.0.{number+2}"),0));
        socket.NoDelay=true;
    }
    static short Id(ServerPacketIds value) => (short)value;
    async Task Send(Packet packet)
    {
        await writeGate.WaitAsync(cancel.Token);
        try{await stream.WriteAsync(packet.GetPacketBytes().ToArray(),cancel.Token);}
        finally{writeGate.Release();}
    }
    async Task Keepalive()
    {
        try
        {
            await Task.Delay(500+number%20*50,cancel.Token);
            while(!cancel.IsCancellationRequested)
            {
                await Send(new C.KeepAlive{Time=Stopwatch.GetTimestamp()});
                await Task.Delay(2000,cancel.Token);
            }
        }
        catch(Exception e){if(!cancel.IsCancellationRequested)Failure??=$"Bot {number} keepalive: {e.Message}";}
    }
    async Task<Frame> Expect(ServerPacketIds expected, params ServerPacketIds[] refusals)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while(true)
        {
            var f=await control.Reader.ReadAsync(deadline.Token);
            if(f.Id == Id(expected)) return f;
            if(refusals.Any(x=>f.Id==Id(x)) || f.Id==Id(ServerPacketIds.Disconnect))
                throw new InvalidOperationException($"Bot {number} refused {expected}: packet {f.Id}, result {f.Bytes.FirstOrDefault()}.");
        }
    }
    public async Task Join()
    {
        await socket.ConnectAsync(IPAddress.Loopback,port);
        stream=socket.GetStream();
        readerTask=ReadLoop();
        await Expect(ServerPacketIds.Connected);
        await Send(new C.ClientVersion { VersionHash=new byte[16], ProtocolVersion=C.ClientVersion.CurrentProtocolVersion });
        var version=await Expect(ServerPacketIds.ClientVersion);
        if(version.Bytes[0]!=1) throw new InvalidOperationException($"Bot {number} version declined.");
        await Send(new C.NewAccount { AccountID=account, Password=password, BirthDate=new DateTime(1990,1,1) });
        var created=await Expect(ServerPacketIds.NewAccount);
        if(created.Bytes[0]!=8) throw new InvalidOperationException($"Bot {number} account declined {created.Bytes[0]}.");
        await Send(new C.Login { AccountID=account,Password=password });
        await Expect(ServerPacketIds.LoginSuccess,ServerPacketIds.Login,ServerPacketIds.LoginBanned);
        await Send(new C.NewCharacter { Name=$"LabChar{number:D3}",Gender=MirGender.Male,Class=MirClass.Warrior });
        var character=await Expect(ServerPacketIds.NewCharacterSuccess,ServerPacketIds.NewCharacter);
        int characterId=BitConverter.ToInt32(character.Bytes,0);
        await Send(new C.StartGame { CharacterIndex=characterId });
        var start=await Expect(ServerPacketIds.StartGame,ServerPacketIds.StartGameBanned);
        if(start.Bytes[0]!=4) throw new InvalidOperationException($"Bot {number} game start refused {start.Bytes[0]}.");
        var info=await Expect(ServerPacketIds.UserInformation,ServerPacketIds.StartGameBanned);
        using var reader=new BinaryReader(new MemoryStream(info.Bytes));
        ObjectId=reader.ReadUInt32(); reader.ReadUInt32();
        reader.ReadString();reader.ReadString();reader.ReadString();reader.ReadInt32();
        reader.ReadByte();reader.ReadByte();reader.ReadUInt16();
        lock(gate) location=new Point(reader.ReadInt32(),reader.ReadInt32());
        peerIds.TryAdd(ObjectId,0);
        if(ReceivesAttributes)
        {
            var attributes=await Expect((ServerPacketIds)EffectiveAttributes);
            if(BitConverter.ToUInt32(attributes.Bytes)!=ObjectId)
                throw new InvalidOperationException("Initial snapshot has wrong owner.");
        }
        keepaliveTask=Keepalive();
    }
    public void ResetCounters()
    {
        MoveMs.Clear();AcceptedMs.Clear();CorrectedMs.Clear();Accepted=Corrected=Unexpected=0;Interlocked.Exchange(ref peerMoves,0);
        receiveStart=Interlocked.Read(ref receivedBytes);
        while(control.Reader.TryRead(out _)){}
    }
    public async Task WalkSample(int count,int paceMs)
    {
        try{
        var random=new Random(number+200);
        await Task.Delay(number%20*25,cancel.Token);
        var clock=Stopwatch.StartNew();
        for(int j=0;j<count;j++)
        {
            // One command outstanding per actor; deterministic random walks in
            // the dense native starting district exercise collision and visibility.
            var before=Location;
            MirDirection direction=(MirDirection)random.Next(8);
            var request=Stopwatch.StartNew();
            await Send(new C.Walk{Direction=direction});
            var reply=await Expect(ServerPacketIds.UserLocation);
            double ms=request.Elapsed.TotalMilliseconds;
            MoveMs.Add(ms);
            var after=new Point(BitConverter.ToInt32(reply.Bytes,0),BitConverter.ToInt32(reply.Bytes,4));
            if(after==before){ Corrected++; CorrectedMs.Add(ms); }
            else if(after==Functions.PointMove(before,direction,1)){Accepted++;AcceptedMs.Add(ms);}
            else Unexpected++;
            double wait=(j+1)*paceMs-clock.Elapsed.TotalMilliseconds;
            if(wait>0) await Task.Delay((int)wait,cancel.Token);
        }
        }
        catch(Exception e){Failure??=$"Bot {number} movement: {e.GetBaseException().Message}";}
    }
    async Task ReadLoop()
    {
        byte[] header=new byte[4], payload=new byte[65535];
        try
        {
            while(!cancel.IsCancellationRequested)
            {
                await stream.ReadExactlyAsync(header,cancel.Token);
                int len=BitConverter.ToUInt16(header)-4;
                short id=BitConverter.ToInt16(header,2);
                if(len<0)throw new InvalidDataException("Bad server frame");
                await stream.ReadExactlyAsync(payload.AsMemory(0,len),cancel.Token);
                Interlocked.Add(ref receivedBytes,len+4);
                if(id==EffectiveAttributes)
                {
                    if(!ReceivesAttributes || len<6)
                        throw new InvalidDataException("Unsolicited or short attributes packet.");
                    uint owner=BitConverter.ToUInt32(payload);
                    int count=BitConverter.ToUInt16(payload,4);
                    if(count>256 || len!=6+5*count || ObjectId!=0 && owner!=ObjectId)
                        throw new InvalidDataException("Invalid owner attributes shape.");
                    int previous=-1,hp=0,mp=0;
                    for(int row=0;row<count;row++)
                    {
                        int at=6+row*5,key=payload[at],value=BitConverter.ToInt32(payload,at+1);
                        if(key<=previous||value==0)throw new InvalidDataException("Invalid attributes row.");
                        if(key==12)hp=value;
                        if(key==13)mp=value;
                        previous=key;
                    }
                    AttributeOwner=owner; AttributeHP=hp; AttributeMP=mp;
                    Interlocked.Increment(ref attributeFrames); Interlocked.Add(ref attributeBytes,len+4);
                    control.Writer.TryWrite(new Frame(id,payload.AsSpan(0,len).ToArray()));
                    continue;
                }
                if(id==Id(ServerPacketIds.ObjectWalk)||id==Id(ServerPacketIds.ObjectRun))
                {
                    uint actor=BitConverter.ToUInt32(payload,0);
                    if(peerIds.ContainsKey(actor)&&actor!=ObjectId)Interlocked.Increment(ref peerMoves);
                    continue;
                }
                if(id==Id(ServerPacketIds.UserLocation))
                {
                    lock(gate) location=new Point(BitConverter.ToInt32(payload,0),BitConverter.ToInt32(payload,4));
                }
                if(id==Id(ServerPacketIds.Connected)||id==Id(ServerPacketIds.ClientVersion)||id==Id(ServerPacketIds.NewAccount)||
                    id==Id(ServerPacketIds.LoginSuccess)||id==Id(ServerPacketIds.Login)||id==Id(ServerPacketIds.LoginBanned)||
                    id==Id(ServerPacketIds.NewCharacterSuccess)||id==Id(ServerPacketIds.NewCharacter)||id==Id(ServerPacketIds.UserInformation)||
                    id==Id(ServerPacketIds.StartGame)||id==Id(ServerPacketIds.StartGameBanned)||id==Id(ServerPacketIds.UserLocation)||id==Id(ServerPacketIds.Disconnect))
                    control.Writer.TryWrite(new Frame(id,payload.AsSpan(0,len).ToArray()));
            }
        }
        catch(Exception e){if(!cancel.IsCancellationRequested)Failure??=$"Bot {number} reader: {e.GetBaseException().Message}";control.Writer.TryComplete(e);return;}
        control.Writer.TryComplete();
    }
    public void Dispose(){cancel.Cancel();socket.Dispose();}
    readonly record struct Frame(short Id,byte[] Bytes);
}
