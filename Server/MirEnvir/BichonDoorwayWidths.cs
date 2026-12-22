// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;

namespace Server.MirEnvir;

internal static partial class BichonPatches
{
    // New strips are on the existing threshold or staircase, not on its approach.
    // Keep the verified stock entrance, exit, collision, door state and safe landing.
    private static void ApplyVerifiedPharmacyWidth(Envir world)
    {
        var outside = UnmodifiedDoorMap(world, 440, "DogYoHyun", "DogYoHyun",
            "d34167876db45bcac3d879e3ca1e8909efc38fffedbfc1511cef4c4215c2f608");
        var inside = UnmodifiedDoorMap(world, 442, "DY_Pharmacy", "DY_Pharmacy",
            "ba92b391d7fd69139f1529bd10413a37e492ef6f6dc2db6d10c48877456e7f76");
        AddVerifiedDoorwayLane(world, outside, inside,
            new(442, 279), new(441, 279), new(13, 10), new(14, 11), new(442, 280));
    }

    // Apply only after checking the paired original Bichon layout and repairing
    // the Library's existing returns. Other town layouts do not inherit these lanes.
    private static void ApplyVerifiedTownWidths(Envir world, MapInfo town)
    {
        if (town.Title != "BichonProvince" || town.RequiredGroup ||
            world.MapInfoList.Count(map => map.Index == 1) != 1)
            return;

        void WidenExit(int id, string file, string title, string layout, Point lane,
            Point peer, Point streetLanding, Point streetEntry, Point roomLanding)
        {
            var room = UnmodifiedDoorMap(world, id, file, title, layout);
            AddVerifiedDoorwayLane(world, room, town, lane, peer, streetLanding, streetEntry, roomLanding);
        }

        WidenExit(28, "0136", "BorderRestaurant", "87b0636f0424c39f3719f982cdf24e64fd305403912354be94c5d9b2c56b5776",
            new(3, 20), new(2, 20), new(294, 650), new(295, 649), new(3, 19));
        WidenExit(33, "0115", "MageHouse", "d4f1f7aadd120ae3882c8e68c1a18b2972921924b5411ab7bed4a6b6aeab5445",
            new(16, 21), new(17, 21), new(315, 476), new(314, 474), new(17, 21));
        WidenExit(25, "0127", "Prison", "ec3ddbafb6d6b502478b2198b0cac0db2990bf4c6e9417c17f7bcdc85156baa5",
            new(13, 17), new(14, 17), new(311, 601), new(310, 600), new(14, 16));
        WidenExit(19, "0110", "Academy", "c4247aa33b98e2f66de1d0948995ed06db30ba591e031a048c5cff993829c508",
            new(12, 15), new(11, 16), new(397, 230), new(396, 230), new(11, 15));

        var library = UnmodifiedDoorMap(world, 29, "0132", "Library",
            "72410a15c4b27626a8aceee19748c8414daea6fde066c8368a9708c2e804279a");
        AddVerifiedDoorwayLane(world, town, library,
            new(283, 635), new(282, 636), new(14, 15), new(14, 16), new(284, 638));
    }

    private static void AddVerifiedDoorwayLane(Envir world, MapInfo source, MapInfo target, Point lane,
        Point stockLane, Point landing, Point reverse, Point reverseLanding)
    {
        if (source == null || target == null ||
            !ExactDoorLane(source, stockLane, target.Index, landing) ||
            !ExactDoorLane(target, reverse, source.Index, reverseLanding) ||
            world.MapInfoList.Any(map => map.Movements.Any(move =>
                move.MapIndex == source.Index && move.Destination == lane)))
            return;

        // The common helper leaves operator triggers, coordinate scripts and NPCs alone.
        AddDoorLanes(world, source, target, landing, lane);
    }
}
