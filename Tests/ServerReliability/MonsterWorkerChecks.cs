// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server.MirNetwork;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;

internal static class MonsterWorkerChecks
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly MethodInfo WorkerLoop = typeof(Envir).GetMethod("ThreadLoop", PrivateInstance);
    private static readonly MethodInfo RunCycle = typeof(Envir).GetMethod("RunMonsterCycle", PrivateInstance);
    private static readonly MethodInfo StopWorkers = typeof(Envir).GetMethod("StopMonsterWorkers", PrivateInstance);
    private static readonly FieldInfo Slots = typeof(Envir).GetField("MobThreading", PrivateInstance);
    private static readonly FieldInfo Failure = typeof(Envir).GetField("_monsterWorkerFailure", PrivateInstance);
    private static readonly FieldInfo UnsafeShutdown = typeof(Envir).GetField("_monsterWorkerShutdownFailed", PrivateInstance);

    private sealed class ProbeMonster : MonsterObject
    {
        private readonly Action action;
        public int Calls;
        internal ProbeMonster(Action action = null) : base(new MonsterInfo { Name = "Synthetic worker probe" })
        {
            this.action = action;
        }

        public override void Process()
        {
            Interlocked.Increment(ref Calls);
            action?.Invoke();
        }

        public override void SetOperateTime() => OperateTime = long.MaxValue;
    }

    private static (Envir, Thread) Fixture(ProbeMonster primary, ProbeMonster secondary)
    {
        var world = new Envir();
        typeof(Envir).GetProperty(nameof(Envir.Running)).SetValue(world, true);
        typeof(Envir).GetProperty(nameof(Envir.Time)).SetValue(world, Math.Max(1L, world.Stopwatch.ElapsedMilliseconds));
        world.MobThreads = new[] { new MobThread { Id = 0 }, new MobThread { Id = 1 } };
        if (primary != null) world.MobThreads[0].ObjectsList.AddLast(primary);
        if (secondary != null) world.MobThreads[1].ObjectsList.AddLast(secondary);
        var thread = new Thread(() => WorkerLoop.Invoke(world, new object[] { world.MobThreads[1] }))
        {
            IsBackground = true
        };
        ((Thread[])Slots.GetValue(world))[1] = thread;
        thread.Start();
        return (world, thread);
    }

    private static Exception Cycle(Envir world, int timeout)
    {
        try { RunCycle.Invoke(world, new object[] { timeout }); return null; }
        catch (TargetInvocationException ex) { return ex.InnerException; }
    }

    private static bool Stop(Envir world, int timeout = 2000) =>
        (bool)StopWorkers.Invoke(world, new object[] { timeout });

    internal static void Run(Action<bool, string> check)
    {
        int originalLimit = Settings.ThreadLimit;
        try
        {
            Settings.ThreadLimit = 2;

            // Actual background thread must park before dispatch, process both
            // partitions exactly once and cooperate with stop while waiting.
            var a = new ProbeMonster();
            var b = new ProbeMonster();
            var (normal, normalThread) = Fixture(a, b);
            try
            {
                check(a.Calls == 0 && b.Calls == 0, "Monster workers do not process before a dispatched slice");
                check(Cycle(normal, 2000) == null && a.Calls == 1 && b.Calls == 1,
                    "Healthy monster cycle services both partitions before returning");
                var idleMode = typeof(MobThread).GetField("ThrottleIdle", PrivateInstance);
                bool Throttled() => normal.MobThreads.All(p => (bool)idleMode.GetValue(p));
                check(Throttled(), "An empty world enables no-work monster pass yielding");

                a.OperateTime = b.OperateTime = 0;
                check(Cycle(normal, 2000) == null && a.Calls == 2 && b.Calls == 2,
                    "Next monster cycle does not lose the completion pulse");

                // A connected session (even before character login) must keep the
                // original full-speed scheduler. These are disposable sentinels;
                // no actual network or connection handler is used here.
                normal.Connections.Add((MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection)));
                a.OperateTime = b.OperateTime = 0;
                check(Cycle(normal, 2000) == null && !Throttled() && a.Calls == 3 && b.Calls == 3,
                    "A game connection restores the original unthrottled scheduler");
                normal.Connections.Clear();
                normal.StatusConnections.Add((MirStatusConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirStatusConnection)));
                check(Cycle(normal, 2000) == null && !Throttled(),
                    "A status connection also disables idle yielding");
                normal.StatusConnections.Clear();
                normal.Players.Add((PlayerObject)RuntimeHelpers.GetUninitializedObject(typeof(PlayerObject)));
                check(Cycle(normal, 2000) == null && !Throttled(),
                    "A player in the world also disables idle yielding");
                normal.Players.Clear();
                check(Cycle(normal, 2000) == null && Throttled(),
                    "Idle yielding resumes when all sessions and players have left");
            }
            finally
            {
                check(Stop(normal) && !normalThread.IsAlive,
                    "Stop wakes parked worker, joins before cleanup, and terminates");
            }

            // Inject an exception from actual MonsterObject.Process on worker 1.
            var boom = new ProbeMonster(() => throw new InvalidOperationException("Injected monster fault"));
            var (faulted, faultThread) = Fixture(null, boom);
            try
            {
                var failure = Cycle(faulted, 2000);
                check(failure is InvalidOperationException && failure.ToString().Contains("Injected monster fault") &&
                      Failure.GetValue(faulted) is Exception,
                    "Worker fault reaches main loop with original exception instead of hanging or silently disabling monsters");
            }
            finally
            {
                check(Stop(faulted) && !faultThread.IsAlive && faulted.MobThreads[1].Stop,
                    "Faulted worker publishes completion and is safely joined");
            }

            // A worker genuinely stuck in game logic cannot be killed safely.
            using var entered = new ManualResetEventSlim(false);
            using var release = new ManualResetEventSlim(false);
            var blocked = new ProbeMonster(() => { entered.Set(); release.Wait(); });
            var (wedged, wedgedThread) = Fixture(null, blocked);
            try
            {
                var elapsed = Stopwatch.StartNew();
                var timeout = Cycle(wedged, 250);
                check(entered.IsSet && timeout is TimeoutException && elapsed.ElapsedMilliseconds < 3000,
                    "Main monster barrier has a bounded wait even when a worker stays busy");
                check(!Stop(wedged, 50) && (bool)UnsafeShutdown.GetValue(wedged),
                    "Failed worker join latches a fail-closed restart guard rather than saving a mutating world");
                wedged.Start();
                check(!wedged.Running, "In-process Start refuses an unjoined worker");
            }
            finally
            {
                release.Set();
                check(wedgedThread.Join(2000), "Synthetic blocked worker can exit after release without hanging the test runner");
            }
        }
        finally
        {
            Settings.ThreadLimit = originalLimit;
        }
    }
}
