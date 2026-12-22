using Server.MirDatabase;
using System.Drawing;
using System.Security.Cryptography;

namespace Server.MirEnvir;

// Exact Jev doorway rows, approved as a stock-only correction. Guard an entire
// related passage before touching any row; partly customized routes stay intact.
internal static partial class BichonPatches
{
    private readonly record struct PassageGuard(int Id, string File, string Title, string Layout, int Count, string Rows);
    private readonly record struct PassageEdit(int Map, int Slot, Point Source, int Target, Point Arrival,
        int NewMap, Point NewSource, int NewTarget, Point NewArrival);
    private static PassageEdit Passage(int map, int slot, int x, int y, int target, int tx, int ty,
        int newMap, int nx, int ny, int newTarget, int ntx, int nty) =>
        new(map, slot, new(x, y), target, new(tx, ty), newMap, new(nx, ny), newTarget, new(ntx, nty));

    private static void ApplyVerifiedPassages(Envir world)
    {
        ApplyPassageGroup(world, "Oma passages",
        [
            new(319, "611", "WestOmaPass", "456aa8cf09207da860baf591153120752afb43d7d0cbea0ee0b5a47be5c1beeb", 12,
                "6160656d96a0865053d91a84a92921dce643169870379ad91b1df94abb338f7d"),
            new(320, "612", "OmaGorge", "5ea53b4ce4fcc2d507bfda49dd048f72cfe7062dead757f8e2bfe38674f9d287", 0,
                "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"),
            new(322, "62", "WestOmaValley", "b43a194a7154c5c37dd666f7bc78de27383531d87601310a36a9e443315cb3c7", 14,
                "c6c4bc025e1c01b73bc03f9c4cf3ef5726256232446701d2ee6ebb68722b8147"),
            new(323, "621", "OmaValley", "69070b74128f9adba8dc75ba20c64588459cd4e6deb5802321bea6dbf27832ae", 11,
                "0056987702b1b8cb524db25fde8c140a58bd40906a153fa6e3171eda15269261"),
            new(324, "622", "EastOmaValley", "295b115dc6ef68f9c107ab7944f28eddbb0e73cb3fe55ca85d41c51f7997f6bc", 25,
                "620457d43e725bbc9ba6ec7881245ddb73b9f6eadcb730ef1ed1c15c202384a2"),
            new(325, "63", "EastOmaGorge", "454eb17045879f5eedcb32979625f7c2b15fa933a189eb9e84786a5991279fe3", 18,
                "56fcc80793bf12f3326f265a240ebfda71d456d44f3e8691fba3ac71b92a0cea"),
        ],
        [
            Passage(324, 0, 62, 466, 319, 174, 147, 320, 62, 466, 319, 174, 147),
            Passage(324, 1, 61, 466, 319, 173, 148, 320, 61, 466, 319, 173, 148),
            Passage(324, 2, 60, 467, 319, 172, 149, 320, 60, 467, 319, 172, 149),
            Passage(324, 3, 59, 468, 319, 171, 150, 320, 59, 468, 319, 171, 150),
            Passage(324, 4, 58, 469, 319, 170, 151, 320, 58, 469, 319, 170, 151),
            Passage(324, 5, 56, 471, 319, 168, 153, 320, 56, 471, 319, 168, 153),
            Passage(319, 11, 169, 153, 320, 56, 471, 319, 169, 153, 320, 57, 472),
            Passage(322, 0, 348, 52, 324, 134, 423, 322, 348, 52, 320, 134, 423),
            Passage(324, 6, 135, 429, 322, 349, 53, 320, 135, 429, 322, 349, 53),
            Passage(322, 1, 347, 53, 324, 133, 429, 322, 347, 53, 320, 133, 429),
            Passage(324, 7, 134, 430, 322, 348, 54, 320, 134, 430, 322, 348, 54),
            Passage(322, 2, 346, 54, 324, 132, 430, 322, 346, 54, 320, 132, 430),
            Passage(324, 8, 133, 431, 322, 347, 55, 320, 133, 431, 322, 347, 55),
            Passage(322, 3, 345, 55, 324, 131, 431, 322, 345, 55, 320, 131, 431),
            Passage(324, 9, 132, 432, 322, 346, 56, 320, 132, 432, 322, 346, 56),
            Passage(322, 7, 350, 169, 323, 31, 118, 322, 350, 167, 323, 31, 118),
            Passage(324, 15, 35, 262, 325, 365, 142, 324, 35, 262, 323, 365, 142),
            Passage(324, 16, 34, 263, 325, 366, 141, 324, 34, 263, 323, 366, 141),
            Passage(324, 17, 33, 264, 325, 367, 140, 324, 33, 264, 323, 367, 140),
            Passage(324, 18, 32, 265, 325, 368, 139, 324, 32, 265, 323, 368, 139),
            Passage(324, 19, 31, 266, 325, 369, 138, 324, 31, 266, 323, 369, 138),
            Passage(324, 20, 30, 269, 325, 370, 137, 324, 30, 267, 323, 370, 137),
            Passage(324, 21, 265, 36, 325, 357, 365, 324, 265, 36, 325, 257, 365),
            Passage(325, 16, 255, 369, 324, 262, 31, 325, 255, 369, 324, 262, 41),
            Passage(325, 17, 254, 370, 324, 261, 32, 325, 254, 370, 324, 261, 42),
        ]);
        ApplyPassageGroup(world, "Viper Maze hatch",
        [
            new(153, "LABY02", "ViperMaze", "da732cfb27ac2157cf8ed761d57aa457843d7645f10cb55ab7a17d9c774354bc", 9,
                "524373bcb985153333bb80b28ff808b28c3be6f2b4727a060a4069b69bf34d70"),
            new(154, "LABY03", "ViperMaze", "05a31f7941bea84eb142281edf76fb856a585efb70a54b37de636d1053e44773", 9,
                "9273ecc8303396f165d6b0006afe952450ff2f1eb9561b70fd00753a0d454574"),
        ],
        [
            Passage(153, 5, 71, 64, 154, 41, 142, 153, 71, 64, 154, 21, 142),
        ]);
        ApplyPassageGroup(world, "Zuma Maze destination",
        [
            new(210, "D71604", "TacticalMaze", "3ca030dfcf42c4d2c831498a308dd82452e43da8589e9ff25bae12be1f40fc42", 4,
                "1b8419e685afbd495ea5a3d6ab2d9d1b3f438afd7016274ec386f214956baf16"),
            new(260, "D5062", "ZumaMaze", "3aa4b544c138a5b373d619d90859ad650c2351a623b818113415471b897b1741", 48,
                "093eefa6c70d3514dded18a5e229d77017b0c95d77675672947db99a35772622"),
            new(262, "D5064", "ZumaMaze", "f29d0e7b09816d9243770fd1db14c3f3ba6987e6cfc3b9692f35cb13ca5ccbed", 48,
                "3de1f0cc34452d651bb942513a3500f03f43508c484ca1c2c0401b24a73f6fad"),
        ],
        [
            Passage(260, 1, 14, 16, 210, 34, 39, 260, 14, 16, 262, 34, 39),
        ]);
        ApplyPassageGroup(world, "Zuma Maze entrance",
        [
            new(263, "D5065", "ZumaMaze", "710721949f1ceac56f315810af909bc43a4c97451b63beb0b26b9a31921bb352", 48,
                "03ed26151951d6d2fbbd6b58ad544fd670be867365277a161f4516007815d2ae"),
            new(265, "D5067", "ZumaMaze", "5df8868e584b264d744901b5096d0eb46997d5e15bbb8586702c52abc7a8e7fe", 48,
                "e8574f8abe7f7e001935dc2a5277bebf2fe233f49e955b469875b02ea0ad0142"),
        ],
        [
            Passage(263, 0, 70, 10, 265, 89, 75, 263, 7, 10, 265, 89, 75),
        ]);
        ApplyPassageGroup(world, "DogYo Smithy exits",
        [
            new(440, "DogYoHyun", "DogYoHyun", "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608", 20,
                "e2c8c43ed70a788732220c1d7ec419647a5856088325edcbcf67b62117468f06"),
            new(448, "DY_Smithy", "DY_Smithy", "82be34c7fd3b71352519be356a58f84eed263176584ae87c4796aa691bce0816", 3,
                "f514dc21fa3d091ec674ee575ccaf4327eaf2890809bb5c443cbee918186c940"),
        ],
        [
            Passage(448, 0, 8, 19, 440, 0, 0, 448, 8, 19, 440, 574, 296),
            Passage(448, 1, 9, 20, 440, 0, 0, 448, 9, 20, 440, 574, 296),
            Passage(448, 2, 8, 18, 440, 0, 0, 448, 8, 18, 440, 574, 296),
        ]);
    }

    private static void ApplyPassageGroup(Envir world, string label, PassageGuard[] guards, PassageEdit[] changes)
    {
        var maps = new Dictionary<int, MapInfo>();
        foreach (var guard in guards)
        {
            var map = UnmodifiedDoorMap(world, guard.Id, guard.File, guard.Title, guard.Layout);
            if (map == null || map.Movements.Count != guard.Count) return;
            using var snapshot = new MemoryStream();
            using var writer = new BinaryWriter(snapshot);
            foreach (var row in map.Movements) row.Save(writer);
            if (!Matches(SHA256.HashData(snapshot.GetBuffer().AsSpan(0, (int)snapshot.Length)), guard.Rows)) return;
            maps.Add(guard.Id, map);
        }

        // Capture all validated row references before changing any list. Slots are
        // only used against the complete, order-sensitive stock route fingerprint.
        var rows = new List<(PassageEdit Edit, MovementInfo Row)>();
        foreach (var edit in changes)
        {
            var originalMap = maps[edit.Map];
            var newMap = maps[edit.NewMap];
            var landing = maps[edit.NewTarget];
            var row = originalMap.Movements[edit.Slot];
            if (row.Source != edit.Source || row.MapIndex != edit.Target || row.Destination != edit.Arrival ||
                row.NeedHole || row.NeedMove || row.ConquestIndex != 0 ||
                newMap.Movements.Any(existing => existing != row && existing.Source == edit.NewSource) ||
                newMap.ActiveCoords.Contains(edit.NewSource) || landing.ActiveCoords.Contains(edit.NewArrival) ||
                world.NPCInfoList.Any(npc => (npc.MapIndex == edit.NewMap && npc.Location == edit.NewSource) ||
                    (npc.MapIndex == edit.NewTarget && npc.Location == edit.NewArrival)))
                return;
            rows.Add((edit, row));
        }

        foreach (var (edit, row) in rows)
        {
            if (edit.Map != edit.NewMap)
            {
                maps[edit.Map].Movements.Remove(row);
                maps[edit.NewMap].Movements.Add(row);
            }
            row.Source = edit.NewSource;
            row.MapIndex = edit.NewTarget;
            row.Destination = edit.NewArrival;
        }
        MessageQueue.Instance.Enqueue($"{label}: corrected {rows.Count} verified stock movement rows.");
    }
}
