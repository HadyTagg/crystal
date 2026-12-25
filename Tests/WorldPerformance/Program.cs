// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using Server;
using Server.MirEnvir;

// The caller must supply a fresh, disposable copy of Jev, never Jev itself.
int seconds = 0;
bool prepare = args.Length == 2 && args[1] == "--prepare";
if (args.Length != 2 || (!prepare && (!int.TryParse(args[1], out seconds) || seconds < 5 || seconds > 120)))
    throw new ArgumentException("Usage: WorldPerformance <disposable seed copy> <--prepare | idle sample seconds (5–120)>");
string world = Path.GetFullPath(args[0]);
if (Path.GetFileName(world).Equals("Jev", StringComparison.OrdinalIgnoreCase) ||
    !File.Exists(Path.Combine(world, "Server.MirDB")) || !File.Exists(Path.Combine(world, ".disposable-perf-world")) ||
    File.Exists(Path.Combine(world, "Server.MirADB")))
    throw new InvalidOperationException("A fresh disposable seed copy with .disposable-perf-world marker is required; no account database permitted.");
Directory.SetCurrentDirectory(world);
Packet.IsServer = true;
Settings.Load();
Settings.IPAddress = "127.0.0.1";
Settings.Port = 0; // OS-assigned ephemeral loopback port, no exposure or conflict.
Settings.StartHTTPService = false;
Settings.CheckVersion = false;
if (prepare)
{
    // Windows already resolves names case-insensitively; Linux needs aliases only
    // inside this disposable copy. Load metadata in this separate process.
    if (!Envir.Edit.LoadDB()) throw new InvalidOperationException("Seed metadata could not be read.");
    var maps = Directory.GetFiles("Maps")
        .Where(p => Path.GetExtension(p).Equals(".map", StringComparison.OrdinalIgnoreCase))
        .GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    int aliases = 0;
    foreach (var map in Envir.Edit.MapInfoList)
    {
        string name = map.FileName + ".map", target = Path.Combine("Maps", name);
        if (File.Exists(target)) continue;
        if (!maps.TryGetValue(name, out string original)) throw new FileNotFoundException(name);
        File.Copy(original, target);
        aliases++;
    }
    Console.WriteLine($"Prepared {Envir.Edit.MapInfoList.Count} maps, case aliases: {aliases}");
    return;
}
var envir = Envir.Main;
typeof(Envir).GetField("StatusPortEnabled", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(envir, false);
var listenerField = typeof(Envir).GetField("_listener", BindingFlags.Instance | BindingFlags.NonPublic)!;
using var process = Process.GetCurrentProcess();
var timer = Stopwatch.StartNew();
var cpuStart = process.TotalProcessorTime;
long allocStart = GC.GetTotalAllocatedBytes(true);
var sample = new List<string>();
void Drain() { while (MessageQueue.Instance.MessageLog.TryDequeue(out var line)) { sample.Add(line); if (line.Contains("Exception") || line.Contains("Failed to load", StringComparison.OrdinalIgnoreCase)) Console.Error.Write(line); } }
try
{
    envir.Start();
    while (envir.Running && timer.Elapsed < TimeSpan.FromMinutes(5))
    {
        Drain();
        if (listenerField.GetValue(envir) is TcpListener listener && listener.Server.IsBound) break;
        Thread.Sleep(25);
    }
    Drain();
    if (!envir.Running || listenerField.GetValue(envir) is not TcpListener ready || !ready.Server.IsBound || envir.MapList.Count != envir.MapInfoList.Count || envir.StartPoints.Count == 0)
        throw new InvalidOperationException($"World startup incomplete: {envir.MapList.Count}/{envir.MapInfoList.Count} maps; {envir.StartPoints.Count} starts. {string.Join("", sample.TakeLast(10))}");
    double startupMs = timer.Elapsed.TotalMilliseconds;
    double startupCpuMs = (process.TotalProcessorTime - cpuStart).TotalMilliseconds;
    long startupAllocated = GC.GetTotalAllocatedBytes(true) - allocStart;
    // Allow initial respawn work to settle, then sample stable no-client gameplay loop.
    Thread.Sleep(5000);
    Drain();
    long memoryBefore = GC.GetTotalMemory(false);
    process.Refresh();
    long rssBefore = process.WorkingSet64;
    long cpuIdleStart = process.TotalProcessorTime.Ticks;
    long idleAllocationStart = GC.GetTotalAllocatedBytes(true);
    timer.Restart();
    Thread.Sleep(TimeSpan.FromSeconds(seconds));
    double idleMs = timer.Elapsed.TotalMilliseconds;
    process.Refresh();
    double idleCpuMs = TimeSpan.FromTicks(process.TotalProcessorTime.Ticks - cpuIdleStart).TotalMilliseconds;
    long idleAlloc = GC.GetTotalAllocatedBytes(true) - idleAllocationStart;
    Drain();
    if (!envir.Running || envir.PlayerCount != 0) throw new InvalidOperationException("Idle workload interrupted.");
    // Record map-cache storage separately after timing so diagnostics do not
    // alter the startup or idle sample. Reflection also works when this harness
    // is copied to a pre-compact-storage baseline checkout.
    long respawnCandidateCount = 0, spawnSlicePayloadBytes = 0, spawnPointArrayCapacityBytes = 0, columnIndexPayloadBytes = 0, indexedDoorCells = 0, denseDoorReferenceSlots = 0;
    foreach (var map in envir.MapList)
    {
        if (typeof(Map).GetField("_walkableColumnStarts", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(map) is int[] columns)
            columnIndexPayloadBytes += sizeof(int) * (long)columns.Length;
        object doors = map.DoorIndex;
        if (doors is Array dense)
        {
            denseDoorReferenceSlots += dense.LongLength;
            foreach (object door in dense)
                if (door != null) indexedDoorCells++;
        }
        else if (doors?.GetType().GetProperty("Count", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(doors) is int count)
            indexedDoorCells += count;
        foreach (var respawn in map.Respawns)
        {
            var candidates = respawn.WalkableCells;
            if (candidates == null) continue;
            respawnCandidateCount += candidates.Count;
            if (candidates is List<System.Drawing.Point> points)
                spawnPointArrayCapacityBytes += 8L * points.Capacity;
            if (candidates.GetType().GetProperty("SliceCount", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(candidates) is int slices)
                spawnSlicePayloadBytes += 8L * slices;
        }
    }
    Console.WriteLine(JsonSerializer.Serialize(new { respawnCandidateCount, spawnPointArrayCapacityBytes, spawnSlicePayloadBytes, columnIndexPayloadBytes, indexedDoorCells, denseDoorReferenceSlots }));
    Console.WriteLine(JsonSerializer.Serialize(new { maps = envir.MapList.Count, tiles = envir.MapList.Sum(m => (long)m.Width * m.Height), respawns = envir.MapList.Sum(m => m.Respawns.Count), monsters = envir.MonsterCount, startupMs, startupCpuMs, startupAllocated, memoryBefore, rssBefore, idleMs, idleCpuMs, idleAlloc, logicalCores = Environment.ProcessorCount }));
}
finally { envir.Stop(); }
