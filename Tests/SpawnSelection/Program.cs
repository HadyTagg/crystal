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
    .CreateDelegate<Func<Map, Point, ushort, IReadOnlyList<Point>>>();

void Compare(Map map, RespawnInfo info)
{
    var before = Baseline(map, info);
    var after = candidate(map, info.Location, info.Spread);
    Check(before.SequenceEqual(after), $"Candidate order differs for {map.Info.FileName}: {info.Location}, spread {info.Spread}");
    // Verify every index on small/edge fixtures, including slice boundaries.
    if (map.WalkableCells.Count <= 1000)
        for (int i = 0; i < before.Count; i++)
            Check(before[i] == after[i], "Indexed candidate differs");
    // The compact representation is read-only and rejects out-of-range indices.
    foreach (int index in new[] { -1, after.Count })
    {
        bool rejected = false;
        try { _ = after[index]; }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        catch (IndexOutOfRangeException) when (after.Count == 0) { rejected = true; }
        Check(rejected, "Invalid index accepted");
    }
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

// Exact a7d4dc4e candidate materialisation algorithm (the immediately
// preceding production implementation), using the same underlying master list.
List<Point> Previous(List<Point> cells, RespawnInfo info)
{
    int minX = unchecked(info.Location.X - info.Spread), maxX = unchecked(info.Location.X + info.Spread);
    int minY = unchecked(info.Location.Y - info.Spread), maxY = unchecked(info.Location.Y + info.Spread);
    var result = new List<Point>();
    if (minX > maxX || minY > maxY) return result;

    int LowerBound(int first, int x, int y)
    {
        int last = cells.Count;
        while (first < last)
        {
            int mid = first + (last - first) / 2;
            Point cell = cells[mid];
            if (cell.X < x || (cell.X == x && cell.Y < y)) first = mid + 1;
            else last = mid;
        }
        return first;
    }

    int index = LowerBound(0, minX, minY);
    while (index < cells.Count)
    {
        Point cell = cells[index];
        if (cell.X > maxX) break;
        if (cell.Y < minY) { index = LowerBound(index + 1, cell.X, minY); continue; }
        if (cell.Y > maxY)
        {
            if (cell.X == maxX) break;
            index = LowerBound(index + 1, cell.X + 1, minY);
            continue;
        }

        result.Add(cell);
        index++;
    }
    return result;
}

void Measure(Map map, List<RespawnInfo> rows)
{
    var source = (List<Point>)typeof(Map).GetField("_walkableCells", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(map)!;
    IReadOnlyList<Point> Old(Map m, RespawnInfo r) => Previous(source, r);
    IReadOnlyList<Point> Fast(Map m, RespawnInfo r) => candidate(m, r.Location, r.Spread);

    // Warm both identical workloads; alternate timings and use medians.
    // Candidate construction only, not total world startup. All views consumed.
    long Run(Func<Map, RespawnInfo, IReadOnlyList<Point>> selection)
    {
        long n = 0;
        foreach (var row in rows) n += selection(map, row).Count;
        return n;
    }
    long expected = Run(Old);
    Check(Run(Fast) == expected, "Benchmark selection count differs");
    (double ms, long bytes) Sample(Func<Map, RespawnInfo, IReadOnlyList<Point>> selection)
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
        if (i % 2 == 0) { oldSamples.Add(Sample(Old)); newSamples.Add(Sample(Fast)); }
        else { newSamples.Add(Sample(Fast)); oldSamples.Add(Sample(Old)); }
    }
    double oldMs = oldSamples.OrderBy(s => s.ms).ElementAt(3).ms;
    double newMs = newSamples.OrderBy(s => s.ms).ElementAt(3).ms;
    long oldBytes = oldSamples.OrderBy(s => s.bytes).ElementAt(3).bytes;
    long newBytes = newSamples.OrderBy(s => s.bytes).ElementAt(3).bytes;
    Console.WriteLine($"{map.Info.FileName}: {map.WalkableCells.Count:N0} walkable tiles, {rows.Count:N0} spawn rows, {expected:N0} selected points. Median 7 samples, {oldMs:F3} -> {newMs:F3} ms, allocations {oldBytes:N0} -> {newBytes:N0} B.");

    var oldCandidates = rows.Select(r => Previous(source, r)).ToArray();
    var newCandidates = rows.Select(r => Fast(map, r)).ToArray();
    for (int i = 0; i < rows.Count; i++)
        Check(oldCandidates[i].SequenceEqual(newCandidates[i]), "Retained candidate order differs");
    long oldStorage = oldCandidates.Sum(r => (long)r.Capacity * sizeof(int) * 2);
    var compactType = typeof(Map).Assembly.GetType("Server.MirEnvir.SpawnCandidateList")!;
    var sliceCount = compactType.GetProperty("SliceCount", BindingFlags.Instance | BindingFlags.NonPublic)!;
    long slices = newCandidates.Sum(r => r.Count == 0 ? 0L : (int)sliceCount.GetValue(r)!);
    long newStorage = slices * sizeof(int) * 2 + (long)(map.Width + 1) * sizeof(int);
    Console.WriteLine($"  Retained array payload: {oldStorage:N0} -> {newStorage:N0} B (including shared column table; {slices:N0} slices; excludes common map cache and object/array headers).");

    // The runtime performs exactly one random indexed read per spawn attempt.
    // Precompute offsets outside timing to isolate index lookup costs.
    var active = Enumerable.Range(0, rows.Count).Where(r => oldCandidates[r].Count > 0).ToArray();
    if (active.Length == 0) return;
    var random = new Random(523);
    var probes = Enumerable.Range(0, 1_000_000).Select(_ =>
    {
        int row = active[random.Next(active.Length)];
        return (row, index: random.Next(oldCandidates[row].Count));
    }).ToArray();
    long OldPick()
    {
        long result = 0;
        foreach (var (row, index) in probes)
        {
            var point = oldCandidates[row][index];
            result += (long)point.X * 65536 + point.Y;
        }
        return result;
    }
    long NewPick()
    {
        long result = 0;
        foreach (var (row, index) in probes)
        {
            var point = newCandidates[row][index];
            result += (long)point.X * 65536 + point.Y;
        }
        return result;
    }
    long picks = OldPick();
    Check(NewPick() == picks, "Random lookup checksum differs");
    double PickSample(Func<long> pick)
    {
        var watch = Stopwatch.StartNew();
        long result = pick();
        watch.Stop();
        Check(result == picks, "Random lookup checksum differs");
        return watch.Elapsed.TotalMilliseconds;
    }
    var oldPickTimes = new List<double>();
    var newPickTimes = new List<double>();
    for (int i = 0; i < 7; i++)
    {
        if (i % 2 == 0) { oldPickTimes.Add(PickSample(OldPick)); newPickTimes.Add(PickSample(NewPick)); }
        else { newPickTimes.Add(PickSample(NewPick)); oldPickTimes.Add(PickSample(OldPick)); }
    }
    Console.WriteLine($"  Indexed lookup (1,000,000 precomputed offsets, median 7): {oldPickTimes.Order().ElementAt(3):F3} -> {newPickTimes.Order().ElementAt(3):F3} ms.");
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

    // Cache is read-only and preserved on repeat calls even if the grid changes.
    var cached = small.WalkableCells;
    var snapshot = cached.ToArray();
    bool readOnly = false;
    try { ((IList<Point>)cached).Add(new Point(99, 99)); }
    catch (NotSupportedException) { readOnly = true; }
    Check(readOnly && cached.SequenceEqual(snapshot), "Public cache could be modified");
    small.Cells = new Cell[0, 0];
    small.Width = small.Height = 0;
    small.GetWalkableCells();
    Check(ReferenceEquals(cached, small.WalkableCells), "Repeated cache build changed previously cached indices");
    Compare(small, new RespawnInfo { Location = new Point(8, 6), Spread = 20 });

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
