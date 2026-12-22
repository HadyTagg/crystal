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

    // These four stairs share the same native stone cuts and each has a
    // regular return from the existing landing. Leave other links and the Ancient variant alone.
    private static void ApplyVerifiedStoneTombWidths(Envir world)
    {
        var b1 = UnmodifiedDoorMap(world, 200, "D711", "B1_AngledStoneTomb",
            "38cb431894b7bb1218f447464831b4275407732c6fe4ba7593526a419ce1074b");
        var b2 = UnmodifiedDoorMap(world, 201, "D712", "B2_AngledStoneTomb",
            "c093476c7e650dfef61fcd288b0bdb94b923a3e2cd2ee864744a29668b604337");
        var b3 = UnmodifiedDoorMap(world, 202, "D713", "B3_AngledStoneTomb",
            "40992445a1d0e652fa2bf0ca9c3a1d985b4c98fadd6f0d49e3a04a4951675d51");
        AddVerifiedDoorwayLane(world, b1, b2,
            new(363, 229), new(364, 229), new(364, 226), new(363, 227), new(363, 230), 34, 34);
        AddVerifiedDoorwayLane(world, b2, b3,
            new(30, 193), new(31, 193), new(31, 191), new(30, 192), new(30, 194), 34, 34);

        var b4 = UnmodifiedDoorMap(world, 203, "D714", "B4_AngledStoneTomb",
            "deb553cb790c76f53cfcdf7a3490f7b729dd3e14c1c623f8cda002a3b70b8992");
        var b5 = UnmodifiedDoorMap(world, 204, "D715", "B5_AngledStoneTomb",
            "86d029bfdfddbf39f86885646c185ff00f590b9835cae1cdd780eaa467709f34");
        AddVerifiedDoorwayLane(world, b4, b5,
            new(15, 200), new(16, 200), new(29, 344), new(28, 345), new(16, 201), 34, 34);

        var b6 = UnmodifiedDoorMap(world, 205, "D716", "B6_AngledStoneTomb",
            "debb5704260dd232c53ff6890aa0f54002964a61cf2d6a6c76675cb0780bd8f8");
        var b7 = UnmodifiedDoorMap(world, 206, "D717", "B7_AngledStoneTomb",
            "b080ad9d5c756af3a4582ef4864c5da21afbf28742936496da8a497d83edeedd");
        AddVerifiedDoorwayLane(world, b6, b7,
            new(24, 26), new(25, 26), new(26, 74), new(25, 75), new(24, 27), 33, 34);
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
        Point stockLane, Point landing, Point reverse, Point reverseLanding, int stockIcon = 0, int reverseIcon = 0)
    {
        if (source == null || target == null ||
            !ExactDoorLane(source, stockLane, target.Index, landing, stockIcon) ||
            !ExactDoorLane(target, reverse, source.Index, reverseLanding, reverseIcon) ||
            world.MapInfoList.Any(map => map.Movements.Any(move =>
                move.MapIndex == source.Index && move.Destination == lane)))
            return;

        // The common helper leaves operator triggers, coordinate scripts and NPCs alone.
        AddDoorLanes(world, source, target, landing, lane);
    }
}
