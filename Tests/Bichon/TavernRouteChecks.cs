// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class TavernRouteChecks
{
    private static readonly Point Upper = new(289, 292), Lower = new(286, 296);
    private static readonly Point UpperLanding = new(17, 13), LowerLanding = new(9, 22);

    private static bool Ordinary(MovementInfo move, int target, Point landing) =>
        move.MapIndex == target && move.Destination == landing && !move.NeedHole &&
        !move.NeedMove && move.ConquestIndex == 0 && !move.ShowOnBigMap && move.Icon == 0;

    internal static void Verify(Envir world, Action<bool, string> check, bool geometry = false)
    {
        var town = world.MapInfoList.Single(map => map.Index == 1);
        var tavern = world.MapInfoList.Single(map => map.Index == 13);
        var kitchen = world.MapInfoList.Single(map => map.Index == 14);
        var upper = town.Movements.Where(move => move.Source == Upper).ToArray();
        var lower = town.Movements.Where(move => move.Source == Lower).ToArray();
        check(upper.Length == 1 && Ordinary(upper[0], 13, UpperLanding) &&
            lower.Length == 2 && lower.All(move => Ordinary(move, 13, LowerLanding)) &&
            town.Movements.Count(move => move.MapIndex == 13) == 3,
            "Both Tavern entrances resolve to their own interior stair, preserving the stock duplicate");
        check(tavern.Movements.Count == 3 &&
            Ordinary(tavern.Movements.Single(move => move.Source == new Point(18, 14)), 1, new Point(290, 294)) &&
            Ordinary(tavern.Movements.Single(move => move.Source == new Point(10, 22)), 1, new Point(286, 297)) &&
            Ordinary(tavern.Movements.Single(move => move.Source == new Point(3, 19)), 14, new Point(11, 13)) &&
            Ordinary(kitchen.Movements.Single(move => move.Source == new Point(11, 14)), 13, new Point(3, 20)),
            "Leave both exterior return routes and both Kitchen directions untouched");
        if (!geometry) return;
        var external = new Map(town);
        var interior = new Map(tavern);
        var service = new Map(kitchen);
        check(external.Load() && interior.Load() && service.Load(), "Read native Tavern, town and Kitchen grids");
        check(new[] { Upper, Lower, new Point(290, 294), new Point(286, 297) }.All(tile => external.ValidPoint(tile)) &&
            new[] { UpperLanding, LowerLanding, new Point(18, 14), new Point(10, 22), new Point(3, 19), new Point(3, 20) }.All(tile => interior.ValidPoint(tile)) &&
            new[] { new Point(11, 13), new Point(11, 14) }.All(tile => service.ValidPoint(tile)) &&
            external.DoorIndex[Upper.X, Upper.Y] == null && external.DoorIndex[Lower.X, Lower.Y] == null,
            "All paired stair and service tiles are valid ordinary native walkable positions");
    }

    internal static void StageOldRowsAndCheckGuards(Envir world, string jev, Action<bool, string> check)
    {
        var town = world.MapInfoList.Single(map => map.Index == 1);
        var tavern = world.MapInfoList.Single(map => map.Index == 13);
        var upper = town.Movements.Single(move => move.Source == Upper);
        var lower = town.Movements.Where(move => move.Source == Lower).ToArray();
        var back = tavern.Movements.Single(move => move.Source == new Point(18, 14));
        void Old() { upper.Destination = LowerLanding; lower[0].Destination = UpperLanding; }
        void StillOld(string message) => check(upper.Destination == LowerLanding && lower[0].Destination == UpperLanding, message);
        Old();
        lower[1].NeedMove = true;
        BichonPatches.ApplyWorld(world);
        StillOld("Keep operator-edited duplicate rules intact");
        lower[1].NeedMove = false;
        back.Destination = new Point(291, 294);
        BichonPatches.ApplyWorld(world);
        StillOld("Keep operator-edited return pair intact");
        back.Destination = new Point(290, 294);
        File.AppendAllText("Maps/0101.map", "operator Tavern layout");
        BichonPatches.ApplyWorld(world);
        StillOld("Require exact native Tavern layout");
        File.Copy(Path.Combine(jev, "Maps", "0101.map"), "Maps/0101.map", true);
        BichonPatches.ApplyWorld(world);
        Verify(world, check);
        BichonPatches.ApplyWorld(world);
        Verify(world, check);
        Old(); // The normal saved-database upgrade checks exercise these old rows again.
    }
}
