// SPDX-License-Identifier: GPL-3.0-only
// Candidate parity and local benchmark only; never starts a game server.
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

var root = Directory.GetCurrentDirectory();
var seed = Path.GetFullPath(args.Length == 0 ? "Jev" : args.Single());
var temp = Directory.CreateTempSubdirectory("crystal-spawn-selection-");
int checks = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

List<Point> Baseline(Map map, RespawnInfo info) =>
    map.WalkableCells.Where(x => x.X <= info.Location.X + info.Spread &&
                                 x.X >= info.Location.X - info.Spread &&
                                 x.Y <= info.Location.Y + info.Spread &&
                                 x.Y >= info.Location.Y - info.Spread).ToList();

var candidate = typeof(Map).GetMethod("GetRespawnWalkableCells", BindingFlags.Instance | BindingFlags.NonPublic)!
    .CreateDelegate<Func<Map, Point, ushort, List<Point>>>();

void Compare(Map map, RespawnInfo info)
{
    var before = Baseline(map, info);
    var after = candidate(map, info.Location, info.Spread);
    Check(before.SequenceEqual(after), $"Candidate order differs for {map.Info.FileName}: {info.Location}, spread {info.Spread}");
    // Same RNG seed and identical candidate sequence must choose the same tiles.
    var oldRandom = new Random(991);
    var newRandom = new Random(991);
    for (int i = 0; before.Count != 0 && i < 5; i++)
        Check(before[oldRandom.Next(before.Count)] == after[newRandom.Next(after.Count)], "Seeded spawn selection differed");
}

Map Grid(int width, int height)
{
    var map = new Map(new MapInfo { FileName = $"grid-{width}x{height}" })
    {
        Cells = new Cell[width, height], Width = width, Height = height
    };
    for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
            map.Cells[x, y] = x % 7 == 3 || (x + y) % 5 == 0 ? Cell.HighWall
                             : (x + y) % 11 == 0 ? Cell.LowWall : new Cell { Attribute = CellAttribute.Walk };
    map.GetWalkableCells();
    return map;
}

void Measure(Map map, List<RespawnInfo> rows)
{
    // Warm both identical workloads; alternate timing order and use medians.
    // Candidate construction only, not total world startup. All lists are consumed.
    long Run(Func<Map, RespawnInfo, List<Point>> selection)
    {
        long n = 0;
        foreach (var row in rows) n += selection(map, row).Count;
        return n;
    }
    List<Point> Fast(Map m, RespawnInfo r) => candidate(m, r.Location, r.Spread);
    long expected = Run(Baseline);
    Check(Run(Fast) == expected, "Benchmark selection count differs");
    (double ms, long bytes) Sample(Func<Map, RespawnInfo, List<Point>> selection)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        long n = Run(selection);
        watch.Stop();
        Check(n == expected, "Benchmark returned a different count");
        return (watch.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated);
    }
    var oldSamples = new List<(double ms, long bytes)>();
    var newSamples = new List<(double ms, long bytes)>();
    for (int i = 0; i < 7; i++)
    {
        if (i % 2 == 0) { oldSamples.Add(Sample(Baseline)); newSamples.Add(Sample(Fast)); }
        else { newSamples.Add(Sample(Fast)); oldSamples.Add(Sample(Baseline)); }
    }
    double oldMs = oldSamples.OrderBy(s => s.ms).ElementAt(3).ms;
    double newMs = newSamples.OrderBy(s => s.ms).ElementAt(3).ms;
    long oldBytes = oldSamples.OrderBy(s => s.bytes).ElementAt(3).bytes;
    long newBytes = newSamples.OrderBy(s => s.bytes).ElementAt(3).bytes;
    Console.WriteLine($"{map.Info.FileName}: {map.WalkableCells.Count:N0} walkable tiles, {rows.Count:N0} spawn rows, {expected:N0} selected points. Median 7 samples, {oldMs:F3} -> {newMs:F3} ms ({oldMs/newMs:F2}x), allocations {oldBytes:N0} -> {newBytes:N0} B.");
}

try
{
    Directory.SetCurrentDirectory(temp.FullName);
    var small = Grid(17, 13);
    var empty = Grid(0, 0);
    var rnd = new Random(20261225);
    foreach (var map in new[] { small, empty })
    {
        foreach (int x in new[] { int.MinValue, -55, -1, 0, 3, 16, 17, 18, 45, int.MaxValue })
        foreach (int y in new[] { int.MinValue, -55, -1, 0, 6, 12, 13, 14, 45, int.MaxValue })
        foreach (ushort spread in new ushort[] { 0, 1, 3, 12, 32, ushort.MaxValue })
            Compare(map, new RespawnInfo { Location = new Point(x, y), Spread = spread });
        for (int i = 0; i < 500; i++)
            Compare(map, new RespawnInfo { Location = new Point(rnd.Next(-25, 45), rnd.Next(-25, 45)), Spread = (ushort)rnd.Next(0, 25) });
    }

    // Read only the bundled DB/maps, then exercise the actual Map.Load path
    // against copies. NPCs, mines and safe zones are unrelated to selection.
    File.Copy(Path.Combine(seed, "Server.MirDB"), "Server.MirDB");
    Directory.CreateDirectory("Maps");
    var files = Directory.EnumerateFiles(Path.Combine(seed, "Maps"))
        .ToDictionary(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
    foreach (string name in new[] { "0", "1", "3" })
        File.Copy(files[name + ".map"], Path.Combine("Maps", name + ".map"));
    Settings.Load();
    var world = Envir.Main;
    Check(world.LoadDB(), "Unable to load the disposable database");
    foreach (string name in new[] { "0", "1", "3" })
    {
        var source = world.MapInfoList.First(m => m.FileName == name);
        var eligible = source.Respawns.Where(r => world.GetMonsterInfo(r.MonsterIndex) != null).ToList();
        Check(eligible.Count > 0, "Native map has no valid spawn metadata");
        var info = new MapInfo { FileName = name, Title = source.Title };
        foreach (var row in eligible)
            info.Respawns.Add(new RespawnInfo { MonsterIndex = row.MonsterIndex, Location = row.Location, Spread = row.Spread });
        var map = new Map(info);
        Check(map.Load(), "Native map load failed");
        Check(map.Respawns.Count == eligible.Count, "Native load lost spawn rows");
        for (int i = 0; i < eligible.Count; i++)
        {
            Check(Baseline(map, eligible[i]).SequenceEqual(map.Respawns[i].WalkableCells), "Real Map.Load candidate order differed");
            Compare(map, eligible[i]);
        }
        Measure(map, eligible);
    }

    // Deliberately small spawn zones in a large map, plus one whole-map workload.
    // This demonstrates workload-specific scaling, not a live world estimate.
    var large = Grid(1000, 800);
    var localized = Enumerable.Range(0, 200).Select(_ =>
        new RespawnInfo { Location = new Point(rnd.Next(0, 1000), rnd.Next(0, 800)), Spread = (ushort)rnd.Next(1, 21) }).ToList();
    foreach (var row in localized) Compare(large, row);
    Measure(large, localized);
    var whole = new List<RespawnInfo> { new() { Location = new Point(500, 400), Spread = 1000 } };
    Compare(large, whole[0]);
    Measure(large, whole);
    Console.WriteLine($"PASS: {checks:N0} spawn selection checks.");
}
finally
{
    Directory.SetCurrentDirectory(root);
    temp.Delete(true);
}
