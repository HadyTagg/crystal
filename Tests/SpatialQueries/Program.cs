// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;


var originalDirectory = Directory.GetCurrentDirectory();
var disposableWorld = Directory.CreateTempSubdirectory("crystal-spatialqueries-");
Directory.SetCurrentDirectory(disposableWorld.FullName);
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    Directory.SetCurrentDirectory(originalDirectory);
    disposableWorld.Delete(recursive: true);
};

// These are real Crystal broadcast and monster-aloneness entry points with
// in-memory map/player fixtures; benchmark mode measures CPU-side dispatch,
// not sockets, real accounts or a full live server.
int checks = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
    checks++;
}
Map MakeMap() => new(new MapInfo { Index = 1, FileName = "spatial-fixture" });
var calls = new List<int>();
RecordingPlayer Player(Map map, Point location, bool record = true)
{
    var p = new RecordingPlayer
    {
        Info = new CharacterInfo(),
        CurrentMap = map,
        CurrentLocation = location,
        Receipts = record ? calls : null
    };
    map.Players.Add(p);
    return p;
}
int[] Expected(Map map, Point center, int range, PlayerObject skip = null)
{
    return map.Players.Where(p => p != skip && Functions.InRange(center, p.CurrentLocation, range))
        .Reverse().Select(p => ((RecordingPlayer)p).Id).ToArray();
}
void Dispatch(Map map, Point p, int range, Action send, string name, PlayerObject skip = null)
{
    calls.Clear();
    send();
    Check(calls.SequenceEqual(Expected(map, p, range, skip)), name);
}

var map = MakeMap();
var origin = new Point(100, 100);
var near = Player(map, new Point(116, 116));
var outer = Player(map, new Point(124, 124));
var outside = Player(map, new Point(125, 124));
var edge32 = Player(map, new Point(132, 132));
var owner = Player(map, origin);
var gold = new ItemObject(owner, 1u, origin);
var packet = new S.ObjectGold { ObjectID = gold.ObjectID, Gold = 1, Location = origin };
var stock = new S.ObjectMagic { ObjectID = gold.ObjectID };
void TestSight(string label)
{
    Dispatch(map, origin, 16, () => map.Broadcast(stock, origin), label + ": stock map range and join order");
    Dispatch(map, origin, 24, () => gold.Broadcast(packet), label + ": gold range and join order");
    Dispatch(map, origin, 16, () => gold.Broadcast(stock), label + ": no wider non-presentation packet");
    Dispatch(map, origin, 16, () => map.BroadcastNPC(new S.NPCImageUpdate { ObjectID = uint.MaxValue }, origin),
        label + ": NPC packet without matching actor retains near range");

    gold.Hidden = true;
    Dispatch(map, origin, 16, () => gold.Broadcast(packet), label + ": hidden actor has no outer band");
    Dispatch(map, origin, 24, () => gold.Broadcast(new S.ObjectRemove { ObjectID = gold.ObjectID }),
        label + ": hidden removal keeps outer band");
    gold.Hidden = false;
    gold.Observer = true;
    Dispatch(map, origin, 16, () => gold.Broadcast(packet), label + ": observer actor has no outer band");
    gold.Observer = false;
}
TestSight("small map");
var far = new List<RecordingPlayer>();
for (int i = 0; i < 100; i++)
    far.Add(Player(map, new Point(400 + i * 12, 400 + i * 7)));
TestSight("indexed sparse map");

// NPC's near packet behavior stays stock; only eligible outer viewers
// receive the presentation. Use an actual NPC with script-free fixture data.
var npc = new NPCObject(new NPCInfo { Name = "Spatial fixture NPC", FileName = "spatial-query-fixture", Location = origin, FlagNeeded = 7 })
    { CurrentMap = map };
var eligibleOuter = Player(map, new Point(118, 100));
eligibleOuter.Info.Flags[7] = true;
void NpcCheck(string name, bool visible)
{
    var expected = map.Players.Where(p => Functions.InRange(origin, p.CurrentLocation, 16) ||
        visible && p.Info.Flags[7] && Functions.InRange(origin, p.CurrentLocation, 24))
        .Reverse().Select(p => ((RecordingPlayer)p).Id).ToArray();
    calls.Clear();
    map.BroadcastNPC(npc.GetUpdateInfo(), origin);
    Check(calls.SequenceEqual(expected), name + ": special NPC map dispatch");
    calls.Clear();
    npc.Broadcast(npc.GetUpdateInfo());
    Check(calls.SequenceEqual(expected), name + ": NPC actor dispatch");
}
NpcCheck("eligible outer vs ineligible outer", true);
npc.Visible = false;
NpcCheck("invisible NPC", false);
map.Players.Remove(eligibleOuter);
npc.Despawn();
outside.CurrentLocation = new Point(95, 95); // crosses a 32-tile bucket boundary
TestSight("movement to nearby bucket");
outside.CurrentLocation = new Point(94, 94);
TestSight("movement within the same bucket");
outside.CurrentLocation = new Point(101, 101);
outer.CurrentLocation = new Point(800, 801);
TestSight("movement away");
map.Players.Remove(near);
TestSight("disconnect");
map.Players.Add(near);
TestSight("rejoin appended to order");

// Actual Map.AddObject/RemoveObject transitions, including the login path
// where CurrentMap is assigned after the player becomes a map member.
var destination = MakeMap();
destination.Width = destination.Height = 200;
destination.Cells = new Cell[200, 200];
destination.Cells[100, 100] = new Cell();
map.Width = map.Height = 200;
map.Cells = new Cell[200, 200];
map.Cells[101, 101] = new Cell();
map.Cells[101, 101].Add(outside);
map.RemoveObject(outside);
outside.CurrentLocation = origin;
destination.AddObject(outside);
outside.CurrentMap = destination;
TestSight("map transfer excludes old map");
Dispatch(destination, origin, 16, () => destination.Broadcast(stock, origin),
    "new map member receives immediately after transfer");
destination.RemoveObject(outside);
outside.CurrentMap = map;
outside.CurrentLocation = new Point(101, 101);
map.AddObject(outside);
TestSight("map transfer back");

var monster = new CheckingMonster(new MonsterInfo()) { CurrentMap = map, CurrentLocation = new Point(164,164) };
Check(!monster.CheckNow(), "32-tile diagonal player keeps monster active");
edge32.CurrentLocation = new Point(131, 132);
Check(monster.CheckNow(), "33-tile separation leaves monster alone");
monster.CurrentLocation = new Point(400, 400);
Check(!monster.CheckNow(), "indexed far-region player keeps monster active");
monster.CurrentLocation = new Point(300, 300);
Check(monster.CheckNow(), "empty indexed region leaves monster alone");

foreach (var p in far) map.Players.Remove(p);
TestSight("drop below threshold");
for (int i=0;i<100;i++) far[i] = Player(map, new Point(100 + i % 3, 100 + i % 4));
TestSight("dense indexed fallback");
map.Players.Clear();
Check(monster.CheckNow(), "cleared membership produces no stale players");
Dispatch(map, origin, 16, () => map.Broadcast(stock, origin), "no stale broadcast after clear");
Console.WriteLine($"PASS: {checks} spatial query checks.");

if (args.Contains("--benchmark"))
{
    const int queries = 100_000;
    foreach (int count in new[] { 8, 64, 256, 1024 })
    {
        var random = new Random(487 + count);
        var benchMap = MakeMap();
        var players = new List<RecordingPlayer>();
        for (int i = 0; i < count; i++)
            players.Add(Player(benchMap, new Point(random.Next(1000), random.Next(800)), false));
        var item = new ItemObject(players[0], 1u);
        var mob = new CheckingMonster(new MonsterInfo()) { CurrentMap = benchMap };
        var positions = Enumerable.Range(0, queries).Select(i => new Point(random.Next(1000), random.Next(800))).ToArray();
        var movements = Enumerable.Range(0, queries / 10).Select(i => new Point(random.Next(1000), random.Next(800))).ToArray();
        double Measure(Action run, out long bytes)
        {
            run(); // warm JIT and lookup paths
            var samples = new double[3];
            long[] allocations = new long[3];
            for (int i=0;i<3;i++)
            {
                GC.Collect();
                long before = GC.GetAllocatedBytesForCurrentThread();
                var sw=Stopwatch.StartNew();
                run();
                sw.Stop();
                samples[i] = sw.Elapsed.TotalMilliseconds;
                allocations[i] = GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Array.Sort(samples);
            Array.Sort(allocations);
            bytes = allocations[1];
            return samples[1];
        }
        var p = new S.ObjectGold { Gold=1 };
        long recipients=0, nonAlone=0;
        double broadcast=Measure(() =>
        {
            // Identical movements and query positions accompany dispatch,
            // including membership updates rather than static-only lookups.
            int move=0;
            for (int i=0;i<positions.Length;i++)
            {
                if (i % 10 == 0)
                    players[move % count].CurrentLocation=movements[move++];
                item.CurrentLocation=positions[i];
                item.Broadcast(p);
            }
            recipients = players.Sum(x=>x.Count);
            foreach (var player in players) player.Count=0;
        },out long dispatchBytes);
        double alone=Measure(() =>
        {
            nonAlone=0;
            for(int i=0;i<positions.Length;i++)
            {
                mob.CurrentLocation=positions[i];
                if (!mob.CheckNow()) nonAlone++;
            }
        },out long aloneBytes);
        Console.WriteLine($"{count} players: {queries} actor broadcasts {broadcast:F2} ms, {dispatchBytes:N0} B, {recipients} receipts; {queries} monster checks {alone:F2} ms, {aloneBytes:N0} B, {nonAlone} active.");
    }
}

sealed class RecordingPlayer : PlayerObject
{
    private static int next;
    public readonly int Id = ++next;
    public List<int> Receipts;
    public long Count;
    public override void Enqueue(Packet p)
    {
        if (p == null) return;
        Count++;
        Receipts?.Add(Id);
    }
}
sealed class CheckingMonster(MonsterInfo info) : MonsterObject(info)
{
    public bool CheckNow()
    {
        AloneTime = 0;
        CheckAlone();
        return Alone;
    }
}
