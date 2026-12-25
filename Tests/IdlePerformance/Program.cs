// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server;
using Server.MirEnvir;
using Server.MirObjects;
using Server.MirDatabase;
using Server.MirNetwork;

if (args.Length > 3 ||
    (args.Length > 0 && (!int.TryParse(args[0], out var requestedCount) || requestedCount < 0 || requestedCount > 100000)) ||
    (args.Length > 1 && args[1] != "idle" && args[1] != "active") ||
    (args.Length > 2 && (!int.TryParse(args[2], out var requestedDuration) || requestedDuration < 500 || requestedDuration > 60000)))
{
    Console.Error.WriteLine("Usage: IdlePerformance [monsters per partition 0–100000] [idle|active] [duration ms 500–60000]");
    return 2;
}
int count = args.Length > 0 ? int.Parse(args[0]) : 10000;
bool active = args.Length > 1 && args[1] == "active";
int duration = args.Length > 2 ? int.Parse(args[2]) : 2000;

var originalDirectory = Directory.GetCurrentDirectory();
var disposableWorld = Directory.CreateTempSubdirectory("idle-scheduler-fixture-");
Directory.SetCurrentDirectory(disposableWorld.FullName);
try
{
    // No network listeners, map loading, account files or production data. Invoke
    // the real scheduler, real partition lists and real worker threads directly.
    Settings.ThreadLimit = 2;
    var e = Envir.Main;
    BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    var run = (Action<int>)typeof(Envir).GetMethod("RunMonsterCycle", flags).CreateDelegate(typeof(Action<int>), e);
    var loop = (Action<MobThread>)typeof(Envir).GetMethod("ThreadLoop", flags).CreateDelegate(typeof(Action<MobThread>), e);
    var stop = (Func<int, bool>)typeof(Envir).GetMethod("StopMonsterWorkers", flags).CreateDelegate(typeof(Func<int, bool>), e);
    var time = (Action<long>)typeof(Envir).GetProperty("Time").SetMethod.CreateDelegate(typeof(Action<long>), e);
    var running = (Action<bool>)typeof(Envir).GetProperty("Running").SetMethod.CreateDelegate(typeof(Action<bool>), e);
    var threads = (Thread[])typeof(Envir).GetField("MobThreading", flags).GetValue(e);
    if (active)
        e.Connections.Add((MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection)));

    var all = new List<FakeMonster>();
    for (int i = 0; i < e.MobThreads.Length; i++)
    {
        var partition = e.MobThreads[i] = new MobThread { Id = i };
        for (int j = 0; j < count; j++)
        {
            var mob = (FakeMonster)RuntimeHelpers.GetUninitializedObject(typeof(FakeMonster));
            mob.OperateTime = j % 100;
            partition.ObjectsList.AddLast(mob);
            all.Add(mob);
        }
    }
    running(true);
    try
    {
        for (int i = 1; i < threads.Length; i++)
        {
            var partition = e.MobThreads[i];
            threads[i] = new Thread(() => loop(partition)) { IsBackground = true };
            threads[i].Start();
        }
        void Slice()
        {
            time(e.Stopwatch.ElapsedMilliseconds);
            run(10000);
        }
        // Warm up JIT and remove initialization from measurement.
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 500) Slice();
        foreach (var mob in all) { mob.Count = 0; mob.MaxLateness = 0; }

        using var process = Process.GetCurrentProcess();
        var cpuStart = process.TotalProcessorTime;
        int cycles = 0;
        long longest = 0;
        watch.Restart();
        while (watch.ElapsedMilliseconds < duration)
        {
            long before = watch.ElapsedMilliseconds;
            Slice();
            cycles++;
            longest = Math.Max(longest, watch.ElapsedMilliseconds - before);
        }
        double cpuMs = (process.TotalProcessorTime - cpuStart).TotalMilliseconds;
        long elapsed = watch.ElapsedMilliseconds;
        Console.WriteLine($"mode={(active ? "active" : "idle")}, mobs={all.Count}, wall={elapsed}, cpu={cpuMs:F0}, cycles={cycles}, maxSliceMs={longest}, actions={all.Sum(m => (long)m.Count)}, maxLateness={all.DefaultIfEmpty().Max(m => m?.MaxLateness ?? 0)}");

        // Timing and CPU numbers are reported, not asserted against flaky host
        // scheduling thresholds. Every synthetic monster must actually be served.
        if (cycles == 0 || all.Any(m => m.Count == 0))
            throw new InvalidOperationException("Scheduler did not serve all synthetic monster objects.");
    }
    finally
    {
        if (!stop(10000)) throw new InvalidOperationException("Scheduler failed to join its background workers.");
    }
}
finally
{
    Directory.SetCurrentDirectory(originalDirectory);
    disposableWorld.Delete(recursive: true);
}
return 0;

class FakeMonster : MonsterObject
{
    public FakeMonster() : base(new MonsterInfo()) { }
    public int Count;
    public long MaxLateness;
    public override void Process()
    {
        Count++;
        MaxLateness = Math.Max(MaxLateness, Envir.Main.Time - OperateTime);
    }
    public override void SetOperateTime() => OperateTime = Envir.Main.Time + 50;
}
