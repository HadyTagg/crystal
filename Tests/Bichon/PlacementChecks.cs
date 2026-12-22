// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Text.Json;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class PlacementChecks
{
    private static readonly int[] Maps = [1, 150, 203, 254, 278, 308, 309, 343, 427];

    private static byte[] Snapshot(Envir env)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        foreach (var map in env.MapInfoList)
            foreach (var spawn in map.Respawns)
                spawn.Save(writer);
        foreach (var npc in env.NPCInfoList)
            npc.Save(writer);
        return buffer.ToArray();
    }

    public static void Run(Envir world, string jev, Action<bool, string> check)
    {
        var oldSkull = world.NPCInfoList.Single(n => n.Index == 140);
        var guild = world.MapInfoList.Single(m => m.Index == 427);
        var guard = guild.Respawns.Single(r => r.RespawnIndex == 731);
        var old = new Point(12, 73);
        var target = new Point(12, 23);
        var royal = world.MapInfoList.Single(m => m.Index == 1).Respawns
            .Single(r => r.RespawnIndex == 3 && r.MonsterIndex == 502);
        check(royal.Count == 1 && royal.Location == new Point(331, 215), "Restore the zero-count Royal Guard");
        check(guard.Location == old && oldSkull.Location == new Point(97, 320),
            "Leave locations unchanged before their maps are installed");

        var files = Directory.EnumerateFiles(Path.Combine(jev, "Maps"))
            .ToDictionary(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
        foreach (var map in world.MapInfoList.Where(m => m.Index != 1 && Maps.Contains(m.Index)))
        {
            var name = map.FileName + ".map";
            var destination = Path.Combine("Maps", name);
            if (File.Exists(destination))
                check(File.ReadAllBytes(destination).SequenceEqual(File.ReadAllBytes(files[name])),
                    $"Reuse only exact previously staged fixture bytes for {name}");
            else
                File.Copy(files[name], destination);
        }

        // Even one unrelated byte disqualifies that layout. Keep edits on other maps too.
        File.AppendAllText("Maps/GA31.map", "x");
        oldSkull.Rate++;
        BichonPatches.ApplyWorld(world);
        check(guard.Location == old && oldSkull.Location == new Point(97, 320),
            "Reject modified map bytes and a customised NPC");
        File.Copy(files["GA31.map"], "Maps/GA31.map", true);
        oldSkull.Rate--;
        var blocker = new NPCInfo { Index = -1, MapIndex = guild.Index, Location = target };
        world.NPCInfoList.Add(blocker);
        BichonPatches.ApplyWorld(world);
        check(guard.Location == old && oldSkull.Location == new Point(96, 319),
            "Respect an occupied tile while correcting an independent map");
        world.NPCInfoList.Remove(blocker);
        guard.RandomDelay++;
        BichonPatches.ApplyWorld(world);
        check(guard.Location == old, "Preserve an operator's respawn timing");
        guard.RandomDelay--;
        var duplicate = new RespawnInfo { RespawnIndex = guard.RespawnIndex, MonsterIndex = guard.MonsterIndex };
        guild.Respawns.Add(duplicate);
        BichonPatches.ApplyWorld(world);
        check(guard.Location == old, "Skip ambiguous respawn identities");
        guild.Respawns.Remove(duplicate);
        var monster = world.MonsterInfoList.Single(m => m.Index == guard.MonsterIndex);
        monster.AI++;
        BichonPatches.ApplyWorld(world);
        check(guard.Location == old, "Preserve a replacement monster definition");
        monster.AI--;
        BichonPatches.ApplyWorld(world);
        check(guard.Location == target, "Match the guard position in the other nine 3F courts");
        var before = Snapshot(world);
        BichonPatches.ApplyWorld(world);
        check(before.SequenceEqual(Snapshot(world)), "Applying placements twice leaves all NPCs and respawns identical");
    }

    public static void Verify(Envir server, Action<bool, string> check)
    {
        // Use the real Map.Load candidate lists after saving and reopening the database.
        using var stream = typeof(Envir).Assembly.GetManifestResourceStream("Bichon.placements.json");
        using var data = JsonDocument.Parse(stream);
        int relocated = 0, restored = 0;
        foreach (var plan in data.RootElement.EnumerateArray())
        {
            var map = server.MapInfoList.Single(m => m.Index == plan.GetProperty("id").GetInt32());
            var spawns = plan.GetProperty("spawns").EnumerateArray().Select(f => (
                Fix: f, Row: map.Respawns.Single(r => r.RespawnIndex == f.GetProperty("id").GetInt32() &&
                    r.MonsterIndex == f.GetProperty("monster").GetInt32()))).ToList();
            var grid = new Map(new MapInfo { Index = map.Index, FileName = map.FileName,
                Respawns = spawns.Select(pair => pair.Row).ToList() });
            check(grid.Load() && grid.Respawns.Count == spawns.Count, $"Load all repaired rows on {map.FileName}");
            foreach (var (fix, row) in spawns)
            {
                var spawn = grid.Respawns.Single(r => r.Info == row);
                var old = new Point(fix.GetProperty("x").GetInt32(), fix.GetProperty("y").GetInt32());
                var tile = new Point(fix.GetProperty("to_x").GetInt32(), fix.GetProperty("to_y").GetInt32());
                check(row.Location == tile && row.Count > 0 && row.Count == fix.GetProperty("to_count").GetInt32() &&
                    spawn.WalkableCells.Contains(tile) && spawn.WalkableCells.Count >= row.Count &&
                    map.Respawns.Count(r => r.Location == tile) == 1 && grid.DoorIndex[tile.X, tile.Y] == null,
                    $"Distinct walkable centre {map.Index}/{row.RespawnIndex}");
                check(row.Spread == fix.GetProperty("spread").GetInt32() && row.Delay == fix.GetProperty("delay").GetInt32()
                    && row.Direction == fix.GetProperty("direction").GetInt32() && row.RandomDelay == 0 &&
                    row.RespawnTicks == 0 && !row.SaveRespawnTime && row.RoutePath == "",
                    $"Keep timing, spread and route for {map.Index}/{row.RespawnIndex}");
                if (old == tile)
                {
                    check(row.MonsterIndex == 502 && row.Count == 1 && fix.GetProperty("count").GetInt32() == 0,
                        "Only the disabled guard changes count");
                    restored++;
                }
                else
                {
                    check(row.Count == fix.GetProperty("count").GetInt32() &&
                        !grid.WalkableCells.Any(p => Functions.InRange(p, old, row.Spread)),
                        $"Only repair an empty source square for {map.Index}/{row.RespawnIndex}");
                    relocated++;
                }
            }
            if (map.Index == 150)
            {
                var npc = server.NPCInfoList.Single(n => n.Index == 140);
                check(npc.MapIndex == 150 && npc.Location == new Point(96, 319) &&
                      grid.ValidPoint(npc.Location) && !grid.ValidPoint(97, 320),
                    "OldSkull survives reload next to the original blocked tile");
            }
        }
        check(relocated == 48 && restored == 1, "Repair all 48 blocked rows and one disabled guard");
    }
}
