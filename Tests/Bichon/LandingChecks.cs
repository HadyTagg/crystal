// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;
using Server.MirEnvir;

internal static class LandingChecks
{
    private static readonly (int Source, Point Trigger, int Target, Point Blocked, Point Safe, int Icon)[] Routes =
    {
        (337, new Point(277,27), 338, new Point(55,33), new Point(54,32), 0),
        (337, new Point(275,26), 338, new Point(55,33), new Point(54,32), 0),
        (88, new Point(77,77), 87, new Point(30,92), new Point(30,81), 0),
        (91, new Point(95,23), 89, new Point(30,11), new Point(29,30), 0),
        (103, new Point(458,198), 64, new Point(155,402), new Point(157,402), 31),
        (172, new Point(305,368), 175, new Point(8,19), new Point(7,17), 0)
    };

    private static MovementInfo At(Envir world, int id, Point tile) =>
        world.MapInfoList.Single(map => map.Index == id).Movements.Single(move => move.Source == tile);

    internal static void Verify(Envir world, Action<bool, string> check)
    {
        foreach (var (id, trigger, target, _, safe, icon) in Routes)
        {
            var row = At(world, id, trigger);
            check(row.MapIndex == target && row.Destination == safe && !row.NeedMove && !row.NeedHole &&
                row.ConquestIndex == 0 && row.ShowOnBigMap == (icon != 0) && row.Icon == icon,
                $"Restore {id} {trigger} without changing its access or visibility");
        }
    }

    internal static void VerifyGeometry(Envir world, Action<bool, string> check)
    {
        foreach (var group in Routes.GroupBy(row => (row.Source, row.Target)))
        {
            var source = new Map(world.MapInfoList.Single(map => map.Index == group.Key.Source));
            var target = new Map(world.MapInfoList.Single(map => map.Index == group.Key.Target));
            check(source.Load() && target.Load(), $"Load exact native geometry for {group.Key}");
            foreach (var (_, trigger, _, blocked, safe, _) in group)
                check(source.ValidPoint(trigger) && !target.ValidPoint(blocked) && target.ValidPoint(safe) &&
                    target.Info.Movements.All(route => route.Source != safe),
                    $"Use a walkable sibling arrival off every trigger for {trigger}");
        }
    }

    internal static void StageOldRowsAndCheckGuards(Envir world, string jev, Action<bool, string> check)
    {
        foreach (var (id, trigger, _, blocked, _, _) in Routes) At(world, id, trigger).Destination = blocked;
        var firstHell = At(world, 337, new Point(277, 27));
        var secondHell = At(world, 337, new Point(275, 26));
        var hell = world.MapInfoList.Single(map => map.Index == 337);
        var castle = At(world, 88, new Point(77, 77));
        var seokcho = At(world, 103, new Point(458, 198));
        var inn = At(world, 172, new Point(305, 368));
        var hellSibling = At(world, 337, new Point(276, 26));
        var innMap = world.MapInfoList.Single(map => map.Index == 175);
        var oldHell = new Point(55, 33);

        hellSibling.NeedHole = true;
        var customLanding = new MovementInfo { MapIndex = 172, Source = new Point(7, 17), Destination = new Point(0, 0) };
        innMap.Movements.Add(customLanding);
        seokcho.Icon = 99;
        File.AppendAllText("Maps/D2003.map", "custom layout");
        BichonPatches.ApplyWorld(world);
        check(firstHell.Destination == oldHell && secondHell.Destination == oldHell && hellSibling.NeedHole,
            "Keep grouped Hell approaches if the existing landing sibling changed");
        check(inn.Destination == new Point(8, 19) && innMap.Movements.Contains(customLanding),
            "Do not redirect Inn into an operator transfer");
        check(seokcho.Destination == new Point(155,402) && seokcho.Icon == 99, "Protect an edited UMM marker");
        check(castle.Destination == new Point(30,92), "Protect alternate target-map bytes");
        hellSibling.NeedHole = false;
        innMap.Movements.Remove(customLanding);
        seokcho.Icon = 31;
        File.Copy(Path.Combine(jev, "Maps", "d2003.map"), "Maps/D2003.map", true);
        var duplicate = new MovementInfo { MapIndex = 338, Source = firstHell.Source, Destination = oldHell };
        hell.Movements.Add(duplicate);
        BichonPatches.ApplyWorld(world);
        check(hell.Movements.Contains(duplicate) && firstHell.Destination == oldHell && secondHell.Destination == oldHell,
            "Protect both Hell rows when one source has custom precedence");
        hell.Movements.Remove(duplicate);
        // Store old rows in the updated database format for the next real load.
        foreach (var (id, trigger, _, blocked, _, _) in Routes) At(world, id, trigger).Destination = blocked;
    }
}
