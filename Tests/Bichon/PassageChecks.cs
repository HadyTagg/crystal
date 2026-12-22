// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Security.Cryptography;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class PassageChecks
{
    private static readonly string[] Files = [
        "LABY02", "LABY03", "D71604", "D5062", "D5064", "D5065", "D5067",
        "611", "612", "62", "621", "622", "63", "DogYoHyun", "DY_Smithy"
    ];

    internal static void CopyMaps(string jev)
    {
        var files = Directory.EnumerateFiles(Path.Combine(jev, "Maps"))
            .ToDictionary(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
        foreach (var file in Files) File.Copy(files[file + ".map"], Path.Combine("Maps", file + ".map"));
    }

    internal static void Verify(Envir env, Action<bool, string> check, bool geometry = false)
    {
        var maps = env.MapInfoList.ToDictionary(m => m.Index);
        // Includes unaffected siblings, order, native flags and the previously empty 612.
        foreach (var (id, expectedCount, expectedHash) in new (int, int, string)[] {

            (319, 12, "e11fdc0e0974a407690d07c47e24cd040ad718dd2b5ca02ded74390a12c955ca"),
            (320, 10, "f1e00f72d58454688f2dcbe131a6f1ca628076ceae94f60d67bce64788c41229"),
            (322, 14, "ddb15b616f1134d894388e465dd1f79ee52ee5cda982d42fb1e5657b5e1cee85"),
            (323, 11, "0056987702b1b8cb524db25fde8c140a58bd40906a153fa6e3171eda15269261"),
            (324, 15, "4ac073b881710a8b4642edd5c2b9cd88218342d03b835b8154da881fb0822b22"),
            (325, 18, "9f63fcc8b24a6c88476d9eb52e7cc42941f112900566a4b4d6fbc4af66cc53cf"),
            (153, 9, "d71bb66768389d19c82af1626caedbb665e18c6bd05eb178967d9e7cf2e6cd23"),
            (154, 9, "9273ecc8303396f165d6b0006afe952450ff2f1eb9561b70fd00753a0d454574"),
            (210, 4, "1b8419e685afbd495ea5a3d6ab2d9d1b3f438afd7016274ec386f214956baf16"),
            (260, 48, "d06b9e75715424f51cae7dd6890c358ca1af54857d067dd98a3ebd07d8f28929"),
            (262, 48, "3de1f0cc34452d651bb942513a3500f03f43508c484ca1c2c0401b24a73f6fad"),
            (263, 48, "5da8592807b022c570dbd3965ee6c4bff093790a578ba9440e43a4dce1842695"),
            (265, 48, "e8574f8abe7f7e001935dc2a5277bebf2fe233f49e955b469875b02ea0ad0142"),
            (440, 20, "e2c8c43ed70a788732220c1d7ec419647a5856088325edcbcf67b62117468f06"),
            (448, 3, "f1c4fa5e63b706ae0c9ae35bc86874a2d0c01b26dbc2fba9e0a0508fce42ea74"),
        })
        {
            var map = maps[id];
            using var input = new MemoryStream();
            using var writer = new BinaryWriter(input);
            // The Pharmacy's later, independent width addition has its own exact checks.
            var passageRows = map.Movements.Where(row => id != 440 || row.Source != new Point(442, 279)).ToArray();
            foreach (var row in passageRows) row.Save(writer);
            check(passageRows.Length == expectedCount &&
                Convert.ToHexString(SHA256.HashData(input.ToArray())).Equals(expectedHash, StringComparison.OrdinalIgnoreCase),
                $"Preserve complete ordered passage roster {map.FileName}, including flags and operator-independent siblings");
        }

        if (!geometry) return;
        var native = new Dictionary<int, Map>();
        Map Native(int id)
        {
            if (native.TryGetValue(id, out var cached)) return cached;
            var map = new Map(maps[id]);
            check(map.Load(), $"Load actual native map {map.Info.FileName}");
            return native[id] = map;
        }
        bool ClearNeighbour(Map map, Point p) => new Point[] { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) }
            .Any(d => map.ValidPoint(p.X + d.X, p.Y + d.Y) &&
                !map.Info.Movements.Any(r => r.Source == new Point(p.X + d.X, p.Y + d.Y)));

        foreach (var (from, x, y, to, tx, ty) in new (int, int, int, int, int, int)[] {
            (320, 62, 466, 319, 174, 147),
            (320, 61, 466, 319, 173, 148),
            (320, 60, 467, 319, 172, 149),
            (320, 59, 468, 319, 171, 150),
            (320, 58, 469, 319, 170, 151),
            (320, 56, 471, 319, 168, 153),
            (319, 169, 153, 320, 57, 472),
            (322, 348, 52, 320, 134, 423),
            (320, 135, 429, 322, 349, 53),
            (322, 347, 53, 320, 133, 429),
            (320, 134, 430, 322, 348, 54),
            (322, 346, 54, 320, 132, 430),
            (320, 133, 431, 322, 347, 55),
            (322, 345, 55, 320, 131, 431),
            (320, 132, 432, 322, 346, 56),
            (322, 350, 167, 323, 31, 118),
            (324, 35, 262, 323, 365, 142),
            (324, 34, 263, 323, 366, 141),
            (324, 33, 264, 323, 367, 140),
            (324, 32, 265, 323, 368, 139),
            (324, 31, 266, 323, 369, 138),
            (324, 30, 267, 323, 370, 137),
            (324, 265, 36, 325, 257, 365),
            (325, 255, 369, 324, 262, 41),
            (325, 254, 370, 324, 261, 42),
            (153, 71, 64, 154, 21, 142),
            (260, 14, 16, 262, 34, 39),
            (263, 7, 10, 265, 89, 75),
            (448, 8, 19, 440, 574, 296),
            (448, 9, 20, 440, 574, 296),
            (448, 8, 18, 440, 574, 296),
        })
        {
            var origin = Native(from);
            var target = Native(to);
            var source = new Point(x, y);
            var arrival = new Point(tx, ty);
            check(origin.Info.Movements.Count(r => r.Source == source && r.MapIndex == to && r.Destination == arrival) == 1 &&
                origin.ValidPoint(source) && target.ValidPoint(arrival) &&
                ClearNeighbour(origin, source) && ClearNeighbour(target, arrival),
                $"Walkable passage and clear cardinal approach/exit {origin.Info.FileName} {source} → {target.Info.FileName} {arrival}");
            var exits = target.Info.Movements.Where(r => r.Source == arrival).ToArray();
            check(from == 153 && to == 154
                    ? exits.Length == 1 && exits[0].MapIndex == from && exits[0].Destination == source
                    : exits.Length == 0,
                "Only the paired Viper hatch lands on an existing reciprocal trigger");
        }
    }

    internal static void CheckCustomGuards(Envir env, string jev, Action<bool, string> check)
    {
        var maps = env.MapInfoList.ToDictionary(m => m.Index);
        var viper = maps[153].Movements.Single(r => r.Source == new Point(71, 64));
        viper.Destination = new Point(41, 142);
        var hatch = maps[154].Movements.Single(r => r.Source == new Point(21, 142));
        hatch.NeedMove = true;
        BichonPatches.ApplyWorld(env);
        check(viper.Destination == new Point(41, 142), "Edited Viper return prevents changing the entrance");
        hatch.NeedMove = false;
        var altered = Path.Combine("Maps", "LABY03.map");
        var original = File.ReadAllBytes(altered);
        var modified = original.ToArray();
        modified[^1] ^= 1;
        File.WriteAllBytes(altered, modified);
        try
        {
            BichonPatches.ApplyWorld(env);
            check(viper.Destination == new Point(41, 142), "Edited Viper map bytes prevent changing the entrance");
        }
        finally { File.WriteAllBytes(altered, original); }
        var npc = new NPCInfo { MapIndex = 154, Location = new Point(21, 142) };
        env.NPCInfoList.Add(npc);
        BichonPatches.ApplyWorld(env);
        check(viper.Destination == new Point(41, 142), "Operator NPC on the aperture/landing is left alone");
        env.NPCInfoList.Remove(npc);
        BichonPatches.ApplyWorld(env);
        check(viper.Destination == new Point(21, 142), "Repair is active when the original data is restored");
        Verify(env, check);
    }
}
