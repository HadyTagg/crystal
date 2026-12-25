// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Security.Cryptography;
using Server.MirDatabase;
using Server.MirEnvir;

const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
int checks = 0;
static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
void Check(bool condition, string message)
{
    Require(condition, message);
    checks++;
}

var seed = Path.GetFullPath(args.Length == 0 ? "Jev" : args.Single());
var original = Directory.GetCurrentDirectory();
var working = Directory.CreateTempSubdirectory("crystal-door-index-");
var profiles = new List<Profile>();

// Native parser layout, including original town's separate field. Independent
// of the production sparse index, and includes every format's old dense semantics.
static (int start, int stride, int door) Layout(int type, bool town) => type switch
{
    0 => (52, 12, town ? 6 : 8),
    1 => (54, 15, 8),
    2 => (52, 14, 6),
    3 => (52, 36, 6),
    4 => (64, 12, 6),
    5 or 6 => (0, 0, -1),
    7 => (54, 15, 8),
    100 => (8, 26, 14),
    _ => throw new InvalidDataException($"Unknown format {type}")
};
static void Load(Map map, byte[] bytes, int type, bool town)
{
    var method = typeof(Map).GetMethod(type == 100 ? "LoadMapCellsV100" : $"LoadMapCellsv{type}", Private)!;
    method.Invoke(map, type == 0 ? new object[] { bytes, town } : new object[] { bytes });
}
Profile Compare(byte[] bytes, string name, int type, bool town)
{
    var map = new Map(new MapInfo { FileName = name });
    Load(map, bytes, type, town);
    var (start, stride, offset) = Layout(type, town);
    var groups = new Dictionary<byte, Door>();
    var positions = new List<(Point location, Door door)>();
    for (int x = 0; x < map.Width; x++)
    for (int y = 0; y < map.Height; y++)
    {
        byte expected = offset < 0 ? (byte)0 : bytes[start + (x * map.Height + y) * stride + offset];
        Door actual = map.DoorIndex[x, y];
        var point = new Point(x, y);
        if (expected == 0)
        {
            if (actual != null || !map.CheckDoorOpen(point))
                throw new InvalidOperationException($"Unexpected door {name} {point}");
            continue;
        }
        byte id = (byte)(expected & 0x7F);
        Require(actual != null && actual.index == id && !map.CheckDoorOpen(point), $"Lost or wrong door {name} {point}");
        if (groups.TryGetValue(id, out var existing))
            Require(ReferenceEquals(existing, actual), $"Group identity differed {name} {point}");
        else
        {
            Require(actual.Location == point, $"First group location differed {name} {point}");
            groups.Add(id, actual);
        }
        positions.Add((point, actual));
    }
    Check(map.Doors.SequenceEqual(groups.Values), $"Group order differed {name}");
    Check(map.DoorIndex.Count == positions.Count, $"Indexed door count differed {name}");
    foreach (var group in groups)
    {
        Check(map.OpenDoor(group.Key), "Native group cannot open");
        foreach (var position in positions.Where(pos => ReferenceEquals(pos.door, group.Value)))
            Check(map.CheckDoorOpen(position.location), "Opening one group must open every member");
        // Use native elapsed close path, without starting the server.
        group.Value.LastTick = -6000;
    }
    map.Process();
    foreach (var position in positions)
        Check(!map.CheckDoorOpen(position.location), "Native elapsed close failed");
    return new Profile(map.Width, map.Height, positions);
}

static byte[] Fixture(int format, bool town)
{
    // 2x3 tiles, two members sharing masked group 7, one distinct group 2,
    // and masked group zero from nonzero raw byte 128.
    const short width = 2, height = 3;
    var bytes = new byte[320];
    (int w, int h) = format switch
    {
        0 or 2 or 3 => (0, 2), 1 => (21, 25), 4 => (31, 35),
        5 => (22, 24), 6 => (16, 18), 7 => (21, 25),
        100 => (4, 6), _ => throw new InvalidDataException()
    };
    BitConverter.TryWriteBytes(bytes.AsSpan(w, 2), width);
    BitConverter.TryWriteBytes(bytes.AsSpan(h, 2), height);
    if (format == 100) { bytes[0] = 1; bytes[2] = 0x43; bytes[3] = 0x23; }
    var (start, stride, offset) = Layout(format, town);
    if (offset >= 0)
    {
        byte[] doors = { 7, 0, 135, 2, 128, 0 };
        for (int tile = 0; tile < doors.Length; tile++) bytes[start + tile * stride + offset] = doors[tile];
    }
    return bytes;
}

static void Collect()
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
}

static void Measure(List<Profile> maps)
{
    // Dimensions and actual door locations from native assets; baseline allocates
    // exactly its production Door[,] shape, candidate the production sparse type.
    // The same Door references are reused outside the timed operations.
    var random = new Random(42);
    var probes = Enumerable.Range(0, 1_000_000).Select(i =>
    {
        int map = random.Next(maps.Count);
        if (i % 100 == 0 && maps[map].Cells.Count > 0)
        {
            var cell = maps[map].Cells[random.Next(maps[map].Cells.Count)].location;
            return (map, cell.X, cell.Y);
        }
        return (map, random.Next(maps[map].Width), random.Next(maps[map].Height));
    }).ToArray();

    (long allocation, long retained, double build, double scan, int hits) Dense()
    {
        Collect();
        long before = GC.GetTotalMemory(true), allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var grids = new Door[maps.Count][,];
        for (int i = 0; i < maps.Count; i++)
        {
            var m = maps[i];
            var grid = grids[i] = new Door[m.Width, m.Height];
            foreach (var pos in m.Cells) grid[pos.location.X, pos.location.Y] = pos.door;
        }
        double build = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        long retained = GC.GetTotalMemory(true) - before;
        int hits = 0;
        start = Stopwatch.GetTimestamp();
        foreach (var p in probes)
            if (grids[p.map][p.Item2, p.Item3] != null) hits++;
        double scan = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        GC.KeepAlive(grids);
        return (bytes, retained, build, scan, hits);
    }

    (long allocation, long retained, double build, double scan, int hits) Sparse()
    {
        Collect();
        long before = GC.GetTotalMemory(true), allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var grids = new DoorCellIndex[maps.Count];
        for (int i = 0; i < maps.Count; i++)
        {
            var m = maps[i];
            var grid = grids[i] = new DoorCellIndex(m.Width, m.Height);
            foreach (var pos in m.Cells) grid[pos.location.X, pos.location.Y] = pos.door;
        }
        double build = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        long retained = GC.GetTotalMemory(true) - before;
        int hits = 0;
        start = Stopwatch.GetTimestamp();
        foreach (var p in probes)
            if (grids[p.map][p.Item2, p.Item3] != null) hits++;
        double scan = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        GC.KeepAlive(grids);
        return (bytes, retained, build, scan, hits);
    }

    var old = Dense();
    var candidate = Sparse();
    Require(old.hits == candidate.hits, "Warm benchmark hit count differs");
    var baseline = new List<(long allocation, long retained, double build, double scan, int hits)>();
    var improved = new List<(long allocation, long retained, double build, double scan, int hits)>();
    for (int i = 0; i < 5; i++)
    {
        if (i % 2 == 0) { baseline.Add(Dense()); improved.Add(Sparse()); }
        else { improved.Add(Sparse()); baseline.Add(Dense()); }
        Require(baseline[i].hits == improved[i].hits, "Benchmark hit count differs");
    }
    double Median(IEnumerable<double> values) => values.Order().ElementAt(2);
    Console.WriteLine($"Native benchmark: {maps.Count:N0} maps, {maps.Sum(m => (long)m.Width * m.Height):N0} tiles, {maps.Sum(m => m.Cells.Count):N0} doors, 1,000,000 random probes, {old.hits:N0} hits; median of 5 alternating trials.");
    Console.WriteLine($"Allocated {Median(baseline.Select(s => (double)s.allocation)):N0} -> {Median(improved.Select(s => (double)s.allocation)):N0} bytes");
    Console.WriteLine($"Retained {Median(baseline.Select(s => (double)s.retained)):N0} -> {Median(improved.Select(s => (double)s.retained)):N0} bytes");
    Console.WriteLine($"Construct {Median(baseline.Select(s => s.build)):F2} -> {Median(improved.Select(s => s.build)):F2} ms; lookup {Median(baseline.Select(s => s.scan)):F2} -> {Median(improved.Select(s => s.scan)):F2} ms");

    // Hot-map counterpoint: no advantage from switching between huge arrays.
    // Probe one 33x33 neighborhood centered at a real door, including a direct
    // door probe every 20 calls (5%), for a more cache-friendly baseline.
    var active = maps.Where(m => m.Cells.Count > 0).OrderByDescending(m => m.Cells.Count).First();
    var center = active.Cells[0].location;
    var near = Enumerable.Range(0, 1_000_000).Select(i => i % 20 == 0 ? center :
        new Point(Math.Clamp(center.X + random.Next(-16, 17), 0, active.Width - 1),
                  Math.Clamp(center.Y + random.Next(-16, 17), 0, active.Height - 1))).ToArray();
    var dense = new Door[active.Width, active.Height];
    var sparse = new DoorCellIndex(active.Width, active.Height);
    foreach (var pos in active.Cells)
    {
        dense[pos.location.X, pos.location.Y] = pos.door;
        sparse[pos.location.X, pos.location.Y] = pos.door;
    }
    (double ms, int hits) HotDense()
    {
        int hits = 0;
        long start = Stopwatch.GetTimestamp();
        foreach (var p in near) if (dense[p.X, p.Y] != null) hits++;
        return (Stopwatch.GetElapsedTime(start).TotalMilliseconds, hits);
    }
    (double ms, int hits) HotSparse()
    {
        int hits = 0;
        long start = Stopwatch.GetTimestamp();
        foreach (var p in near) if (sparse[p.X, p.Y] != null) hits++;
        return (Stopwatch.GetElapsedTime(start).TotalMilliseconds, hits);
    }
    Require(HotDense().hits == HotSparse().hits, "Warm locality benchmark hit count differs");
    var hotOld = new List<double>();
    var hotNew = new List<double>();
    int hotHits = 0;
    for (int i = 0; i < 5; i++)
    {
        (double ms, int hits) a, b;
        if (i % 2 == 0) { a = HotDense(); b = HotSparse(); }
        else { b = HotSparse(); a = HotDense(); }
        Require(a.hits == b.hits, "Locality benchmark hit count differs");
        hotHits = a.hits;
        hotOld.Add(a.ms);
        hotNew.Add(b.ms);
    }
    Console.WriteLine($"Hot active map neighborhood: 1,000,000 probes, {hotHits:N0} hits, median 5, dense {Median(hotOld):F2} ms -> sparse {Median(hotNew):F2} ms.");
}

try
{
    Directory.SetCurrentDirectory(working.FullName);
    var grid = new DoorCellIndex(4, 4);
    Check(grid[0, 0] == null && grid[3, 3] == null, "Doorless lookup must be empty");
    var first = new Door();
    var second = new Door();
    grid[1, 2] = first;
    grid[1, 2] = second;
    Check(ReferenceEquals(grid[1, 2], second) && grid[1, 1] == null && grid[2, 2] == null, "Replacement or isolation failed");
    grid[1, 2] = null;
    Check(grid[1, 2] == null && grid.Count == 0, "Removal failed");
    foreach (var point in new[] { new Point(-1, 0), new Point(0, -1), new Point(4, 0), new Point(0, 4) })
    {
        bool threw = false;
        try { _ = grid[point.X, point.Y]; } catch (IndexOutOfRangeException) { threw = true; }
        Check(threw, "Getter must preserve bounds");
        threw = false;
        try { grid[point.X, point.Y] = first; } catch (IndexOutOfRangeException) { threw = true; }
        Check(threw, "Setter must preserve bounds");
    }
    foreach (int type in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 100 }) Compare(Fixture(type, false), $"fixture-{type}", type, false);
    Compare(Fixture(0, true), "fixture-original-town", 0, true);

    var findType = typeof(Map).GetMethod("FindType", Private)!;
    var typeCounts = new Dictionary<int, int>();
    foreach (var path in Directory.EnumerateFiles(Path.Combine(seed, "Maps"))
                 .Where(p => Path.GetExtension(p).Equals(".map", StringComparison.OrdinalIgnoreCase))
                 .OrderBy(p => p, StringComparer.Ordinal))
    {
        var bytes = File.ReadAllBytes(path);
        var name = Path.GetFileNameWithoutExtension(path);
        int type = (byte)findType.Invoke(new Map(new MapInfo { FileName = name }), new object[] { bytes })!;
        bool originalTown = name == "0" && type == 0 &&
            Convert.ToHexString(SHA256.HashData(bytes)).Equals("146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", StringComparison.OrdinalIgnoreCase);
        profiles.Add(Compare(bytes, name, type, originalTown));
        typeCounts[type] = typeCounts.GetValueOrDefault(type) + 1;
    }
    Check(profiles.Count > 0, "No real map fixtures");
    Console.WriteLine($"PASS: {checks:N0} door checks, native formats {string.Join(", ", typeCounts.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}:{kv.Value}"))} (all 9 parser formats covered synthetically).");
    Measure(profiles);
}
finally
{
    Directory.SetCurrentDirectory(original);
    working.Delete(true);
}
record Profile(int Width, int Height, List<(Point location, Door door)> Cells);
