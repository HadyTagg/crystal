// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using System.Runtime.CompilerServices;
using S = ServerPackets;

internal static class SingleBuildingEntranceChecks
{
    private sealed record Entry(int Source, int Target, Point Kept, Point Landing,
        (Point Tile, Point Landing)[] Removed);
    private static readonly Entry[] Entries =
    [
        new(1, 29, new(283, 636), new(13, 15), [(new Point(282, 635), new Point(15, 14)), (new Point(282, 636), new Point(14, 15)), (new Point(283, 635), new Point(14, 15))]),
        new(1, 8, new(295, 251), new(8, 16), [(new Point(295, 250), new Point(8, 16))]),
        new(1, 11, new(295, 285), new(8, 23), [(new Point(295, 284), new Point(8, 23))]),
        new(1, 11, new(305, 276), new(20, 11), [(new Point(305, 275), new Point(20, 11))]),
        new(1, 12, new(307, 311), new(8, 24), [(new Point(307, 310), new Point(9, 23))]),
        new(1, 12, new(317, 302), new(21, 11), [(new Point(317, 301), new Point(20, 12))]),
        new(1, 6, new(322, 247), new(4, 10), [(new Point(323, 247), new Point(4, 10))]),
        new(1, 10, new(335, 300), new(6, 12), [(new Point(335, 299), new Point(5, 12))]),
        new(1, 10, new(345, 308), new(18, 24), [(new Point(344, 308), new Point(17, 24))]),
        new(1, 2, new(347, 189), new(13, 40), [(new Point(347, 188), new Point(13, 40))]),
        new(1, 19, new(396, 229), new(11, 15), [(new Point(396, 230), new Point(11, 15))]),
        new(1, 20, new(401, 225), new(10, 16), [(new Point(400, 225), new Point(11, 15))]),
        new(1, 21, new(405, 221), new(10, 16), [(new Point(404, 221), new Point(11, 15))]),
        new(77, 83, new(192, 218), new(5, 17), [(new Point(192, 219), new Point(5, 17))]),
        new(77, 81, new(233, 235), new(8, 11), [(new Point(233, 234), new Point(7, 11))]),
        new(77, 81, new(238, 239), new(15, 17), [(new Point(238, 238), new Point(14, 17))]),
        new(77, 82, new(251, 200), new(7, 10), [(new Point(251, 199), new Point(6, 10))]),
        new(77, 82, new(258, 205), new(14, 18), [(new Point(258, 204), new Point(14, 17))]),
        new(144, 145, new(523, 474), new(11, 24), [(new Point(523, 473), new Point(10, 23))]),
        new(172, 175, new(305, 368), new(7, 17), [(new Point(306, 368), new Point(6, 16)), (new Point(306, 369), new Point(7, 17))]),
        new(172, 249, new(676, 293), new(5, 21), [(new Point(676, 292), new Point(5, 21))]),
        new(172, 249, new(683, 286), new(16, 10), [(new Point(683, 285), new Point(16, 10))]),
        new(289, 293, new(126, 324), new(12, 18), [(new Point(125, 324), new Point(11, 18))]),
        new(440, 442, new(441, 279), new(13, 10), [(new Point(442, 279), new Point(13, 10))]),
        new(440, 450, new(455, 265), new(10, 18), [(new Point(454, 264), new Point(10, 18)), (new Point(456, 266), new Point(10, 18))]),
        new(77, 84, new(236, 181), new(13, 15), [(new Point(235, 182), new Point(13, 14))]),
        new(440, 445, new(487, 296), new(11, 18), [(new Point(486, 296), new Point(11, 18))]),
        new(440, 447, new(497, 326), new(10, 18), [(new Point(496, 325), new Point(10, 18)), (new Point(498, 327), new Point(10, 18))]),
        new(440, 449, new(520, 299), new(14, 17), [(new Point(520, 298), new Point(14, 17))]),
        new(440, 443, new(550, 253), new(6, 17), [(new Point(550, 252), new Point(6, 17))]),
        new(440, 448, new(574, 295), new(9, 18), [(new Point(573, 295), new Point(9, 18))]),
    ];

    internal static void CopyMaps(string jev)
    {
        var files = Directory.EnumerateFiles(Path.Combine(jev, "Maps"))
            .ToDictionary(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
        foreach (string file in new[] { "0.map", "0132.map", "0125.map", "0105.map", "0106.map", "0104.map", "0103.map", "0122.map", "0110.map", "0111.map", "0112.map", "4.map", "B346.map", "B344.map", "B345.map", "2.map", "0116.map", "3.map", "0145.map", "0154.map", "5.map", "B354.map", "DogYoHyun.map", "DY_Pharmacy.map", "DY_Wearhouse.map", "B347.map", "DY_Head1.map", "DY_MedStorage.map", "DY_Weapon.map", "DY_Craft1.map", "DY_Smithy.map" })
        {
            var dest = Path.Combine("Maps", file);
            if (!File.Exists(dest)) File.Copy(files[file], dest);
        }
    }

    internal static void RestoreFormerLanes(Envir world, int source, int target, params Point[] skip)
    {
        var map = world.MapInfoList.Single(m => m.Index == source);
        foreach (var entry in Entries.Where(e => e.Source == source && e.Target == target))
            foreach (var (tile, landing) in entry.Removed)
                if (!skip.Contains(tile) && !map.Movements.Any(m => m.Source == tile))
                    map.Movements.Add(new MovementInfo { Source = tile, Destination = landing, MapIndex = target });
    }

    internal static void Verify(Envir world, Action<bool, string> check, bool geometry = false)
    {
        var maps = world.MapInfoList.ToDictionary(m => m.Index);
        var cache = new Dictionary<int, Map>();
        Map Native(int id)
        {
            if (cache.TryGetValue(id, out var map)) return map;
            map = new Map(maps[id]);
            check(map.Load(), $"Read exact building layout {id}");
            return cache[id] = map;
        }

        foreach (var entry in Entries)
        {
            var source = maps[entry.Source];
            var target = maps[entry.Target];
            var kept = source.Movements.Where(m => m.Source == entry.Kept).ToArray();
            check(kept.Length == 1 && kept[0].MapIndex == entry.Target && kept[0].Destination == entry.Landing &&
                !kept[0].NeedMove && !kept[0].NeedHole && kept[0].ConquestIndex == 0 &&
                !kept[0].ShowOnBigMap && kept[0].Icon == 0,
                $"One unchanged native entrance {entry.Source}:{entry.Kept} -> {entry.Target}");
            check(entry.Removed.All(old => !source.Movements.Any(m => m.Source == old.Tile)),
                $"Former adjacent lanes are now ordinary floor at {entry.Source}:{entry.Kept}");
            check(target.Movements.Any(m => m.MapIndex == entry.Source), "A reciprocal exit remains available");

            if (!geometry) continue;
            var from = Native(entry.Source);
            var to = Native(entry.Target);
            check(from.ValidPoint(entry.Kept) && to.ValidPoint(entry.Landing) &&
                entry.Removed.All(old => from.ValidPoint(old.Tile)),
                $"Retain native passability, including former sibling lanes at {entry.Kept}");
            check((from.DoorIndex[entry.Kept.X, entry.Kept.Y]?.index ?? 0) ==
                (from.DoorIndex[entry.Removed[0].Tile.X, entry.Removed[0].Tile.Y]?.index ?? 0),
                "Retained and removed tiles share their original native doorway group");
            check(new[] { new Point(-1,0), new Point(1,0), new Point(0,-1), new Point(0,1) }
                .Select(p => new Point(entry.Kept.X+p.X,entry.Kept.Y+p.Y))
                .Any(p => from.ValidPoint(p) && !source.Movements.Any(m => m.Source == p)),
                "Retained trigger still has a walkable adjacent approach");
        }
    }

    // Exercise the same native post-Walk transfer decision, without opening a
    // network listener or loading any player account. Only packet delivery is stubbed.
    private sealed class TransferProbe : PlayerObject
    {
        internal S.MapChanged Changed;
        public override void Broadcast(Packet packet) { }
        public override void Enqueue(Packet packet)
        {
            if (packet is S.MapChanged change) Changed = change;
        }
    }

    internal static void VerifyNativeMovement(Envir world, Action<bool,string> check)
    {
        var native = new Dictionary<int, Map>();
        foreach (int id in Entries.SelectMany(e => new[] { e.Source, e.Target }).Distinct())
        {
            var map = new Map(world.MapInfoList.Single(m => m.Index == id));
            check(map.Load(), $"Load real map for native transfer {id}");
            native[id] = map;
        }
        var main = Envir.Main;
        var previousMaps = main.MapList;
        var previousNpc = main.DefaultNPC;
        try
        {
            main.MapList = native.Values.ToList();
            main.DefaultNPC = (NPCScript)RuntimeHelpers.GetUninitializedObject(typeof(NPCScript));
            void Cross(int from, Point tile, int? to, Point landing)
            {
                var probe = new TransferProbe { Info = new CharacterInfo { Name = "DisposableDoorProbe" } };
                probe.CurrentMap = native[from];
                probe.CurrentLocation = tile;
                probe.CurrentMap.AddObject(probe);
                try
                {
                    bool moved = probe.CheckMovement(tile);
                    check(moved == to.HasValue, $"Native CheckMovement result at {from}:{tile}");
                    check(to.HasValue
                        ? probe.CurrentMapIndex == to.Value && probe.CurrentLocation == landing &&
                          probe.Changed != null && probe.Changed.MapIndex == to.Value && probe.Changed.Location == landing
                        : probe.CurrentMapIndex == from && probe.CurrentLocation == tile && probe.Changed == null,
                        $"Native transfer state and MapChanged match the approved trigger at {from}:{tile}");
                }
                finally { probe.CurrentMap.RemoveObject(probe); }
            }
            foreach (var entry in Entries)
            {
                Cross(entry.Source, entry.Kept, entry.Target, entry.Landing);
                foreach (var old in entry.Removed) Cross(entry.Source, old.Tile, null, old.Tile);
            }
            foreach (var pair in Entries.Select(e => (e.Source,e.Target)).Distinct())
                foreach (var exit in native[pair.Target].Info.Movements
                    .Where(m => m.MapIndex == pair.Source && !m.NeedMove && !m.NeedHole && m.ConquestIndex == 0)
                    .DistinctBy(m => m.Source))
                    Cross(pair.Target, exit.Source, pair.Source, exit.Destination);
        }
        finally
        {
            main.DefaultNPC = previousNpc;
            main.MapList = previousMaps;
        }
    }

    internal static void UpgradeAndGuards(Envir world, Action<bool,string> check)
    {
        var town = world.MapInfoList.Single(m => m.Index == 1);
        var book = world.MapInfoList.Single(m => m.Index == 6);
        var alternate = new Point(323,247);
        RestoreFormerLanes(world,1,6);
        var row = town.Movements.Single(m => m.Source == alternate);
        row.NeedHole = true;
        BichonPatches.ApplyWorld(world);
        check(town.Movements.Contains(row) && row.NeedHole, "A custom conditional entrance survives");
        row.NeedHole = false;
        var exit = book.Movements.Single(m => m.Source == new Point(4,11));
        exit.NeedMove = true;
        BichonPatches.ApplyWorld(world);
        check(town.Movements.Contains(row), "A custom reciprocal exit leaves its pair unchanged");
        exit.NeedMove = false;
        var path = Path.Combine("Maps", "0104.map");
        byte[] bytes = File.ReadAllBytes(path);
        try
        {
            File.AppendAllText(path, "operator map");
            BichonPatches.ApplyWorld(world);
            check(town.Movements.Contains(row), "A different paired layout keeps the original custom routes");
        }
        finally { File.WriteAllBytes(path, bytes); }
        foreach (var pair in Entries.Select(e => (e.Source,e.Target)).Distinct())
            RestoreFormerLanes(world,pair.Source,pair.Target);
        BichonPatches.ApplyWorld(world);
        Verify(world,check);
        BichonPatches.ApplyWorld(world);
        Verify(world,check);
    }
}
