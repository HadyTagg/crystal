// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;

namespace Server.MirEnvir;

internal static partial class BichonPatches
{
    // Reviewed physical exterior entrances, not generic adjacency-based deletion.
    // A source/destination map identity, byte hash, complete reciprocal profile,
    // and every currently present forward lane must match before any row is removed.
    private readonly record struct EntranceLane(Point Source, Point Destination)
    {
        public EntranceLane(int x, int y, int dx, int dy) : this(new(x, y), new(dx, dy)) { }
    }

    private sealed record BuildingEntrance(int SourceId, string SourceFile, string SourceTitle, string SourceHash,
        int TargetId, string TargetFile, string TargetTitle, string TargetHash,
        EntranceLane[] Before, Point[] Keep, EntranceLane[] Returns);

    private static readonly BuildingEntrance[] BuildingEntrances =
    [
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 29, "0132", "Library", "72410a15c4b27626a8aceee19748c8414daea6fde066c8368a9708c2e804279a",
            [new(283, 636, 13, 15), new(282, 636, 14, 15), new(282, 635, 15, 14), new(283, 635, 14, 15)], [new(283, 636)],
            [new(14, 16, 284, 638), new(15, 15, 284, 638), new(16, 14, 284, 638)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 8, "0125", "Inn", "648b29ba88794f119e0caddcc7f1dd0eff7f943f30485316020613daf74b2df4",
            [new(295, 251, 8, 16), new(295, 250, 8, 16)], [new(295, 251)],
            [new(7, 17, 294, 253), new(7, 16, 294, 253), new(6, 9, 328, 264)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 11, "0105", "AccessoryStore", "4f3107bea826525877f232accf477a1aac79830d338370abd3cc4a77a9df6191",
            [new(295, 284, 8, 23), new(295, 285, 8, 23), new(305, 276, 20, 11), new(305, 275, 20, 11)], [new(295, 285), new(305, 276)],
            [new(9, 25, 295, 286), new(9, 24, 296, 286), new(21, 12, 306, 276), new(21, 13, 306, 277)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 12, "0106", "DrapersStore", "ccfedb124f7ba897b5f30a8a57f6fa2b8ce0a592844d5b3d3741bd4036d5f475",
            [new(307, 311, 8, 24), new(307, 310, 9, 23), new(317, 302, 21, 11), new(317, 301, 20, 12)], [new(307, 311), new(317, 302)],
            [new(9, 25, 307, 312), new(9, 24, 308, 312), new(21, 13, 318, 303), new(21, 12, 318, 303)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 6, "0104", "Library", "9ac8d4763481c5abf9d1b36b9c20e3cb3260da77b6e9b4f7f44783e7c856dabc",
            [new(322, 247, 4, 10), new(323, 247, 4, 10)], [new(322, 247)],
            [new(4, 11, 322, 248)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 10, "0103", "WeaponStore", "f11e1872622e07ec1504799177c17215ab26dc22dd1532480332d3a36909a5b1",
            [new(335, 299, 5, 12), new(335, 300, 6, 12), new(344, 308, 17, 24), new(345, 308, 18, 24)], [new(335, 300), new(345, 308)],
            [new(4, 13, 334, 300), new(5, 13, 334, 300), new(16, 25, 343, 310), new(17, 24, 343, 310), new(4, 13, 334, 300), new(16, 25, 343, 310)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 2, "0122", "Palace", "1811554c647cc178f7145c82b1070dd1f8c633ca71b183b3728524f932eff051",
            [new(347, 188, 13, 40), new(347, 189, 13, 40)], [new(347, 189)],
            [new(11, 42, 346, 190), new(12, 43, 346, 190), new(13, 44, 346, 190)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 19, "0110", "Academy", "c4247aa33b98e2f66de1d0948995ed06db30ba591e031a048c5cff993829c508",
            [new(396, 230, 11, 15), new(396, 229, 11, 15)], [new(396, 229)],
            [new(11, 15, 396, 230), new(11, 16, 397, 230), new(12, 15, 397, 230)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 20, "0111", "Academy", "f4f5c0ba115d60f64f6ac48741ac990aaedd49af7bd01f8732d1112db66d3309",
            [new(400, 225, 11, 15), new(401, 225, 10, 16)], [new(401, 225)],
            [new(11, 15, 400, 226), new(11, 16, 401, 226)]),
        new(1, "0", "BichonProvince", "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d", 21, "0112", "Academy", "93e7d3158840a79a58b6a4f2a9e2744ddf87f1e29d8e05fdd823e2dc7515891c",
            [new(404, 221, 11, 15), new(405, 221, 10, 16)], [new(405, 221)],
            [new(11, 16, 404, 222), new(11, 15, 404, 222)]),
        new(77, "4", "CastleGi-Ryoong", "2762e2f373480235f1d39ce08516ba6a395d67b86843d9559373673ac2d5d055", 83, "B346", "Prison", "71c0ba9340c157601eff0236e5b3d43fd8ee555673a38610e42371ff1c288b75",
            [new(192, 218, 5, 17), new(192, 219, 5, 17)], [new(192, 218)],
            [new(5, 18, 192, 219), new(6, 18, 192, 220)]),
        new(77, "4", "CastleGi-Ryoong", "2762e2f373480235f1d39ce08516ba6a395d67b86843d9559373673ac2d5d055", 81, "B344", "AccessoryStore", "0b618efc4f259fb4aed209eb4e15bfc3821172b8035d7e6f088cf018e1309f2f",
            [new(233, 234, 7, 11), new(233, 235, 8, 11), new(238, 238, 14, 17), new(238, 239, 15, 17)], [new(233, 235), new(238, 239)],
            [new(6, 11, 232, 234), new(7, 11, 232, 235), new(13, 18, 237, 239), new(14, 18, 238, 240)]),
        new(77, "4", "CastleGi-Ryoong", "2762e2f373480235f1d39ce08516ba6a395d67b86843d9559373673ac2d5d055", 82, "B345", "DraperyStore", "c418cdb6c05a479917b2ab815228aff3f585b4c257ac3dce2bbd608081957fa9",
            [new(251, 199, 6, 10), new(251, 200, 7, 10), new(258, 204, 14, 17), new(258, 205, 14, 18)], [new(251, 200), new(258, 205)],
            [new(5, 11, 250, 200), new(6, 11, 250, 201), new(13, 18, 257, 205), new(13, 19, 258, 206)]),
        new(144, "2", "SerpentValley", "171f4127a594afd1813dd821c77155a60fc1a7d44927c9a27265a3296825615f", 145, "0116", "S_ValleyTavern", "3b5889aa3ff56fa60d056843631c4668cc268962f5d3ff9e9694c8ee624b2b2b",
            [new(523, 473, 10, 23), new(523, 474, 11, 24)], [new(523, 474)],
            [new(9, 23, 522, 474), new(10, 24, 522, 475)]),
        new(172, "3", "MongchonProvince", "d22ee456e9cff79ff199a0f8e9351a435b832347d5bb4e801337ad7e9c072211", 175, "0145", "Inn", "a44af8b38e990c947d3d701a723567b9a39c1b15444fc962980788cdfb713bd9",
            [new(305, 368, 7, 17), new(306, 369, 7, 17), new(306, 368, 6, 16)], [new(305, 368)],
            [new(5, 16, 304, 369), new(6, 17, 305, 370)]),
        new(172, "3", "MongchonProvince", "d22ee456e9cff79ff199a0f8e9351a435b832347d5bb4e801337ad7e9c072211", 249, "0154", "ReagentStore", "66519fb0c6fbb07df393691d1bbfbe0008747d471ea2c6d62c85567b6f7de832",
            [new(676, 293, 5, 21), new(683, 285, 16, 10), new(676, 292, 5, 21), new(683, 286, 16, 10)], [new(676, 293), new(683, 286)],
            [new(6, 22, 677, 294), new(17, 11, 684, 286)]),
        new(289, "5", "PrajnaIsland", "e2f2d57c559eb81bbd4f4256bd5aec210602fa29a90ee41eb9fbafd829896914", 293, "B354", "VillageChiefHouse", "6e70045cf170bfed37bf52c309d575c40935eaed9b4812c6b69f2b86f85d0114",
            [new(125, 324, 11, 18), new(126, 324, 12, 18)], [new(126, 324)],
            [new(11, 19, 125, 325), new(12, 19, 126, 325)]),
        new(440, "DogYoHyun", "DogYoHyun", "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608", 442, "DY_Pharmacy", "DY_Pharmacy", "ba92b391d7fd69139f1529bd10413a37e492ef6f6dc2db6d10c48877456e7f76",
            [new(441, 279, 13, 10), new(442, 279, 13, 10)], [new(441, 279)],
            [new(14, 11, 442, 280)]),
        new(440, "DogYoHyun", "DogYoHyun", "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608", 450, "DY_Wearhouse", "DY_Wearhouse", "4dc39e3ead5a2449b4f808d8a7b710b09e0ef8629340f2bb3df4dc3ede742e3d",
            [new(455, 265, 10, 18), new(454, 264, 10, 18), new(456, 266, 10, 18)], [new(455, 265)],
            [new(9, 19, 454, 266)]),
        new(77, "4", "CastleGi-Ryoong", "2762e2f373480235f1d39ce08516ba6a395d67b86843d9559373673ac2d5d055", 84, "B347", "ItemDepository", "f306bdbf2db40db5fb47b2bb7b87beb5d87114d68230e82b8dbdeaee67d71c77",
            [new(236, 181, 13, 15), new(235, 182, 13, 14)], [new(236, 181)],
            [new(14, 14, 236, 182), new(14, 15, 237, 181)]),
        new(440, "DogYoHyun", "DogYoHyun", "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608", 445, "DY_Head1", "DY_Head", "5c18db7f426f344cff724f7966437a080dc837758ad0ee2133b430819494235b",
            [new(487, 296, 11, 18), new(486, 296, 11, 18)], [new(487, 296)],
            [new(10, 19, 486, 297), new(10, 20, 486, 297), new(11, 21, 486, 297), new(9, 18, 486, 297)]),
        new(440, "DogYoHyun", "DogYoHyun", "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608", 447, "DY_MedStorage", "DY_MedStorage", "7cc224a8bf737b702f8ea0f485aaad2c38ab3de7a63676f73b1dfa56246eec45",
            [new(497, 326, 10, 18), new(496, 325, 10, 18), new(498, 327, 10, 18)], [new(497, 326)],
            [new(9, 19, 496, 327)]),
        new(440, "DogYoHyun", "DogYoHyun", "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608", 449, "DY_Weapon", "DY_Weapon", "bd7bd033b8459083e5b7ff423504f2a56cda92c85874aea41d37ce67d6d5165a",
            [new(520, 298, 14, 17), new(531, 297, 14, 17), new(520, 299, 14, 17)], [new(520, 299), new(531, 297)],
            [new(14, 18, 521, 300), new(15, 17, 521, 300), new(16, 16, 521, 300), new(13, 18, 521, 300)]),
        new(440, "DogYoHyun", "DogYoHyun", "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608", 443, "DY_Craft1", "DY_Craft", "e5f4efe7a9038e09e63669ffbdf326f02502abdc496795b918283b42773970c2",
            [new(550, 252, 6, 17), new(550, 253, 6, 17)], [new(550, 253)],
            [new(4, 18, 549, 254), new(5, 19, 549, 254)]),
        new(440, "DogYoHyun", "DogYoHyun", "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608", 448, "DY_Smithy", "DY_Smithy", "82be34c7fd3b71352519be356a58f84eed263176584ae87c4796aa691bce0816",
            [new(574, 295, 9, 18), new(573, 295, 9, 18)], [new(574, 295)],
            [new(8, 19, 574, 296), new(9, 20, 574, 296), new(8, 18, 574, 296)]),
    ];

    private static void ApplySingleBuildingEntrances(Envir world)
    {
        var checkedMaps = new Dictionary<int, MapInfo>();
        MapInfo CheckedMap(int id, string file, string title, string hash)
        {
            if (!checkedMaps.TryGetValue(id, out var result))
                checkedMaps[id] = result = UnmodifiedDoorMap(world, id, file, title, hash);
            return result;
        }

        static bool Ordinary(MovementInfo lane) => !lane.NeedHole && !lane.NeedMove &&
            lane.ConquestIndex == 0 && !lane.ShowOnBigMap && lane.Icon == 0;
        static EntranceLane Coordinates(MovementInfo lane) => new(lane.Source, lane.Destination);
        static IEnumerable<EntranceLane> Ordered(IEnumerable<EntranceLane> lanes) =>
            lanes.OrderBy(lane => lane.Source.X).ThenBy(lane => lane.Source.Y)
                .ThenBy(lane => lane.Destination.X).ThenBy(lane => lane.Destination.Y);

        foreach (var building in BuildingEntrances)
        {
            var source = CheckedMap(building.SourceId, building.SourceFile, building.SourceTitle, building.SourceHash);
            var target = CheckedMap(building.TargetId, building.TargetFile, building.TargetTitle, building.TargetHash);
            if (source == null || target == null) continue;

            var forward = source.Movements.Where(lane => lane.MapIndex == target.Index).ToArray();
            var returns = target.Movements.Where(lane => lane.MapIndex == source.Index).ToArray();
            if (forward.Any(lane => !Ordinary(lane) ||
                    !building.Before.Contains(Coordinates(lane)) ||
                    source.Movements.Count(other => other.Source == lane.Source) != 1) ||
                !building.Keep.All(point => forward.Any(lane => lane.Source == point)) ||
                returns.Any(lane => !Ordinary(lane)) ||
                !Ordered(returns.Select(Coordinates)).SequenceEqual(Ordered(building.Returns)))
                continue;

            // A custom route on a former lane, script coordinate, NPC or unrelated
            // landing is evidence of an operator-defined use. Leave the whole pair alone.
            var removed = forward.Where(lane => !building.Keep.Contains(lane.Source)).ToArray();
            if (removed.Length == 0) continue;
            var candidatePoints = building.Before.Select(lane => lane.Source).ToHashSet();
            if (source.Movements.Any(lane => candidatePoints.Contains(lane.Source) && lane.MapIndex != target.Index) ||
                removed.Any(lane => source.ActiveCoords.Contains(lane.Source) ||
                    world.NPCInfoList.Any(npc => npc.MapIndex == source.Index && npc.Location == lane.Source) ||
                    world.MapInfoList.Any(map => map.Index != target.Index && map.Movements.Any(other =>
                        other.MapIndex == source.Index && other.Destination == lane.Source))))
                continue;

            foreach (var lane in removed) source.Movements.Remove(lane);
            MessageQueue.Instance.Enqueue($"{source.FileName}: retained one stock arrival trigger per reviewed {target.FileName} doorway; removed {removed.Length} sibling lane(s).");
        }
    }
}
