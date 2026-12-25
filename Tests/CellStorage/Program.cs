// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using Server.MirEnvir;
using Server.MirObjects;


var originalDirectory = Directory.GetCurrentDirectory();
var disposableWorld = Directory.CreateTempSubdirectory("crystal-cellstorage-");
Directory.SetCurrentDirectory(disposableWorld.FullName);
AppDomain.CurrentDomain.ProcessExit += (_, _) =>
{
    Directory.SetCurrentDirectory(originalDirectory);
    disposableWorld.Delete(recursive: true);
};

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void Collect()
{
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
}

static void Measure(int occupancyStep, int repeat = 5)
{
    const int width = 1000, height = 800;
    var marker = new SpellObject();
    var allocated = new long[repeat];
    var retained = new long[repeat];
    var constructionMs = new double[repeat];
    var scanMs = new double[repeat];

    for (int run = 0; run < repeat; run++)
    {
        Collect();
        long heapBefore = GC.GetTotalMemory(true);
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        var cells = new Cell[width, height];
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                var cell = new Cell { Attribute = CellAttribute.Walk };
                if (occupancyStep != 0 && (x * height + y) % occupancyStep == 0)
                    cell.Add(marker);
                cells[x, y] = cell;
            }
        constructionMs[run] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        allocated[run] = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        retained[run] = GC.GetTotalMemory(true) - heapBefore;

        start = Stopwatch.GetTimestamp();
        int observed = 0;
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                var objects = cells[x, y].Objects;
                if (objects.Count != 0 && ReferenceEquals(objects[0], marker))
                    observed++;
            }
        scanMs[run] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Check(observed == (occupancyStep == 0 ? 0 : width * height / occupancyStep), "Incorrect occupancy in benchmark");
        GC.KeepAlive(cells);
    }
    Array.Sort(allocated);
    Array.Sort(retained);
    Array.Sort(constructionMs);
    Array.Sort(scanMs);
    int middle = repeat / 2;
    Console.WriteLine($"Occupancy={ (occupancyStep == 0 ? "0%" : "1%") }; {width * height} cells; median of {repeat} trials: allocated={allocated[middle]} B; retained={retained[middle]} B; construction={constructionMs[middle]:F2} ms; scan={scanMs[middle]:F2} ms");
}

if (args.SequenceEqual(new[] { "--benchmark" }))
{
    Measure(0);
    Measure(100);
    return;
}

var first = new Cell { Attribute = CellAttribute.Walk };
var second = new Cell { Attribute = CellAttribute.Walk };
var one = new SpellObject();
var two = new SpellObject();
Check(first.Objects.Count == 0 && second.Objects.Count == 0, "New cells must be empty and non-null");
Check(ReferenceEquals(first.Objects, second.Objects), "Never-occupied cells must share an immutable empty view");
Check((object)first.Objects is not ICollection<MapObject> empty || empty.IsReadOnly, "Empty view must reject mutation");
first.Add(one);
first.Add(two);
first.Add(one);
Check(first.Objects.Count == 2 && ReferenceEquals(first.Objects[0], one) && ReferenceEquals(first.Objects[1], two), "Adds must preserve order and reject duplicates");
Check(second.Objects.Count == 0, "Occupancy must be isolated per cell");
first.Remove(one);
Check(first.Objects.Count == 1 && ReferenceEquals(first.Objects[0], two), "Remove must preserve remaining item order");
first.Remove(one);
first.Remove(two);
Check(first.Objects.Count == 0, "Removing an absent or last object must preserve an empty collection");
var retained = first.Objects;
first.Add(two);
Check(ReferenceEquals(first.Objects, retained) && first.Objects.Count == 1, "Previously occupied cells must retain and reuse their list");
Check(Cell.HighWall.Objects.Count == 0 && Cell.LowWall.Objects.Count == 0, "Wall cells must remain safely empty");
Console.WriteLine("PASS: Cell storage semantics.");
