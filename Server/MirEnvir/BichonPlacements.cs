// SPDX-License-Identifier: GPL-3.0-only
using Server.MirDatabase;
using System.Drawing;
using System.Text.Json;

namespace Server.MirEnvir;

internal static partial class BichonPatches
{
    private sealed record PlacementMap(int Id, string File, string Title, string Sha256,
        SpawnFix[] Spawns, NpcFix Npc);

    private sealed record SpawnFix(int Id, int Monster, string Name, Monster Image, byte Ai,
        int X, int Y, ushort Count, ushort Spread, ushort Delay, byte Direction, int ToX, int ToY, ushort ToCount)
    {
        public RespawnInfo FindStock(Envir world, MapInfo map)
        {
            // The seed reuses respawn indices, even within a single map.
            var matches = map.Respawns.Where(r => r.RespawnIndex == Id && r.MonsterIndex == Monster).ToArray();
            if (matches.Length != 1) return null;
            var row = matches[0];
            if (row.Location != new Point(X, Y) || row.Count != Count || row.Spread != Spread ||
                row.Delay != Delay || row.Direction != Direction || row.RoutePath != "" || row.RandomDelay != 0 ||
                row.SaveRespawnTime || row.RespawnTicks != 0) return null;
            var definitions = world.MonsterInfoList.Where(m => m.Index == Monster).ToArray();
            if (definitions.Length != 1) return null;
            var definition = definitions[0];
            return definition.Name == Name && definition.Image == Image && definition.AI == Ai ? row : null;
        }
    }

    private sealed record NpcFix(int Id, string Name, string Script, ushort Image, int X, int Y, int ToX, int ToY)
    {
        public NPCInfo FindStock(Envir world, MapInfo map)
        {
            var matches = world.NPCInfoList.Where(n => n.Index == Id).ToArray();
            if (matches.Length != 1) return null;
            var npc = matches[0];
            return npc.MapIndex == map.Index && npc.Name == Name && npc.FileName == Script &&
                npc.Image == Image && npc.Location == new Point(X, Y) && npc.Rate == 100 &&
                !npc.TimeVisible && npc.HourStart == 0 && npc.MinuteStart == 0 && npc.HourEnd == 0 &&
                npc.MinuteEnd == 1 && npc.MinLev == 0 && npc.MaxLev == 0 && npc.DayofWeek == "" &&
                npc.ClassRequired == "" && npc.Conquest == 0 && npc.FlagNeeded == 0 && npc.ConquestVisible &&
                !npc.ShowOnBigMap && npc.BigMapIcon == 0 && !npc.CanTeleportTo &&
                npc.CollectQuestIndexes.Count == 0 && npc.FinishQuestIndexes.Count == 0 ? npc : null;
        }
    }

    private static readonly PlacementMap[] Placements = LoadPlacements();

    private static PlacementMap[] LoadPlacements()
    {
        using var stream = Resource("placements.json");
        return JsonSerializer.Deserialize<PlacementMap[]>(stream, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        });
    }

    private static void ApplyStockPlacements(Envir world)
    {
        foreach (var plan in Placements)
        {
            var maps = world.MapInfoList.Where(m => m.Index == plan.Id).ToArray();
            if (maps.Length != 1) continue;
            var map = maps[0];
            if (map.FileName != plan.File || map.Title != plan.Title) continue;

            var npc = plan.Npc?.FindStock(world, map);
            var pending = plan.Spawns.Select(f => (Fix: f, Row: f.FindStock(world, map)))
                .Where(pair => pair.Row != null).ToArray();
            if (npc == null && pending.Length == 0) continue;
            if (!MatchesLayout(map, plan.Sha256)) continue;

            // MapInfo.NPCs is populated later. Respect operator additions in the database list.
            bool Available(Point tile, RespawnInfo current = null) =>
                !map.Respawns.Any(r => r != current && r.Location == tile) &&
                !world.NPCInfoList.Any(n => n.MapIndex == map.Index && n.Location == tile) &&
                !map.SafeZones.Any(z => Functions.InRange(z.Location, tile, z.Size)) &&
                !map.Movements.Any(m => m.Source == tile) &&
                !world.MapInfoList.Any(m => m.Movements.Any(t => t.MapIndex == map.Index && t.Destination == tile));

            if (npc != null)
            {
                var destination = new Point(plan.Npc.ToX, plan.Npc.ToY);
                if (Available(destination))
                {
                    npc.Location = destination;
                    MessageQueue.Instance.Enqueue($"{map.FileName}: moved {npc.Name} to {destination}.");
                }
            }

            var changed = 0;
            foreach (var (fix, row) in pending)
            {
                var destination = new Point(fix.ToX, fix.ToY);
                if (!Available(destination, row)) continue;
                row.Location = destination;
                row.Count = fix.ToCount;
                changed++;
            }
            if (changed > 0)
                MessageQueue.Instance.Enqueue($"{map.FileName}: corrected {changed} stock respawn records.");
        }
    }
}
