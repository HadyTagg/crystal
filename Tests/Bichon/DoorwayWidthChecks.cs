// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class DoorwayWidthChecks
{
    private static readonly (int Id, Point Lane, Point Approach, int Target, Point Landing, int Group,
        Point OldLane, Point Reverse, Point ReverseLanding)[] Strips = [
        (440, new(442, 279), new(443, 280), 442, new(13, 10), 12, new(441, 279), new(14, 11), new(442, 280)),
        (28, new(3, 20), new(3, 19), 1, new(294, 650), 0, new(2, 20), new(295, 649), new(3, 19)),
        (33, new(16, 21), new(16, 20), 1, new(315, 476), 0, new(17, 21), new(314, 474), new(17, 21)),
        (25, new(13, 17), new(13, 16), 1, new(311, 601), 0, new(14, 17), new(310, 600), new(14, 16)),
        (19, new(12, 15), new(11, 14), 1, new(397, 230), 0, new(11, 16), new(396, 230), new(11, 15)),
        (1, new(283, 635), new(284, 636), 29, new(14, 15), 32, new(282, 636), new(14, 16), new(284, 638)),
        (200, new(363, 229), new(363, 230), 201, new(364, 226), 0, new(364, 229), new(363, 227), new(363, 230)),
        (201, new(30, 193), new(30, 194), 202, new(31, 191), 0, new(31, 193), new(30, 192), new(30, 194)),
        (203, new(15, 200), new(15, 201), 204, new(29, 344), 0, new(16, 200), new(28, 345), new(16, 201)),
        (205, new(24, 26), new(24, 27), 206, new(26, 74), 0, new(25, 26), new(25, 75), new(24, 27)),
    ];

    internal static void CopyTombMaps(string jev)
    {
        var files = Directory.EnumerateFiles(Path.Combine(jev, "Maps"))
            .ToDictionary(Path.GetFileName, StringComparer.OrdinalIgnoreCase);
        foreach (var map in new[] { "D711", "D712", "D713", "D714", "D715", "D716", "D717" })
            File.Copy(files[map + ".map"], Path.Combine("Maps", map + ".map"));
    }

    internal static void Verify(Envir world, Action<bool, string> check, bool geometry = false)
    {
        var info = world.MapInfoList.ToDictionary(map => map.Index);
        check(!info[202].Movements.Any(move => move.Source == new Point(349, 244)) &&
              !info[239].Movements.Any(move => move.Source == new Point(30, 193)),
            "Preserve the disconnected D713 return and leave the Ancient variant untouched");
        var cache = new Dictionary<int, Map>();
        Map Native(int id)
        {
            if (cache.TryGetValue(id, out var found)) return found;
            var map = new Map(info[id]);
            check(map.Load(), $"Read exact doorway layout {info[id].FileName}");
            return cache[id] = map;
        }

        foreach (var (id, lane, approach, target, landing, group, oldLane, reverse, reverseLanding) in Strips)
        {
            var source = info[id];
            var destination = info[target];
            var added = source.Movements.Single(move => move.Source == lane);
            check(added.MapIndex == target && added.Destination == landing &&
                !added.NeedMove && !added.NeedHole && added.ConquestIndex == 0 && !added.ShowOnBigMap && added.Icon == 0 &&
                !world.MapInfoList.Any(map => map.Movements.Any(move => move.MapIndex == id && move.Destination == lane)) &&
                !source.Movements.Any(move => move.Source == approach) &&
                !destination.Movements.Any(move => move.Source == landing),
                $"Add one ordinary, non-bouncing strip from a clear approach {source.FileName}:{lane}");
            bool tomb = id >= 200 && id <= 205;
            int stockIcon = id == 205 ? 33 : tomb ? 34 : 0;
            int reverseIcon = tomb ? 34 : 0;
            check(source.Movements.Count(move => move.Source == oldLane && move.MapIndex == target && move.Destination == landing &&
                    move.Icon == stockIcon && move.ShowOnBigMap == tomb) == 1 &&
                destination.Movements.Count(move => move.Source == reverse && move.MapIndex == id && move.Destination == reverseLanding &&
                    move.Icon == reverseIcon && move.ShowOnBigMap == tomb) == 1,
                "Preserve the established entrance and exit");
            if (!geometry) continue;
            var origin = Native(id);
            var end = Native(target);
            check(origin.ValidPoint(lane) && origin.ValidPoint(approach) && origin.ValidPoint(oldLane) &&
                (origin.DoorIndex[lane.X, lane.Y]?.index ?? 0) == group &&
                (origin.DoorIndex[oldLane.X, oldLane.Y]?.index ?? 0) == group &&
                end.ValidPoint(landing) && end.ValidPoint(reverse) && origin.ValidPoint(reverseLanding),
                "The tested native aperture, approach, and both landings remain walkable");
        }
    }

    internal static void CheckCustomGuards(Envir world, Action<bool, string> check)
    {
        var info = world.MapInfoList.ToDictionary(map => map.Index);
        void RemoveNew()
        {
            foreach (var item in Strips)
                info[item.Id].Movements.RemoveAll(move => move.Source == item.Lane);
        }

        RemoveNew();
        var route = Strips[0];
        var origin = info[route.Id];
        var target = info[route.Target];
        var back = target.Movements.Single(move => move.Source == route.Reverse);
        back.NeedMove = true;
        BichonPatches.ApplyWorld(world);
        check(!origin.Movements.Any(move => move.Source == route.Lane), "Require the existing ordinary reciprocal");
        back.NeedMove = false;

        var other = new MovementInfo { Source = new(1, 1), MapIndex = route.Id, Destination = route.Lane };
        target.Movements.Add(other);
        BichonPatches.ApplyWorld(world);
        check(!origin.Movements.Any(move => move.Source == route.Lane) && target.Movements.Contains(other),
            "Do not add a trigger on a customized landing");
        target.Movements.Remove(other);

        string path = Path.Combine("Maps", target.FileName + ".map");
        byte[] original = File.ReadAllBytes(path);
        try
        {
            File.AppendAllText(path, "operator terrain");
            BichonPatches.ApplyWorld(world);
            check(!origin.Movements.Any(move => move.Source == route.Lane), "Require the exact paired landing map");
        }
        finally { File.WriteAllBytes(path, original); }

        RemoveNew(); // Save without the new lanes, then test ordinary runtime upgrade.
    }
}
