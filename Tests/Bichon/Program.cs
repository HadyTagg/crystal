// SPDX-License-Identifier: GPL-3.0-only
// Exercise both the editor and the server with disposable copies of Jev data.
using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;
using Server;
using Server.MirEnvir;
using Server.MirDatabase;
using Server.MirObjects;
using S = ServerPackets;

var questsOnly = args.SequenceEqual(new[] { "--quests-only" });
if (questsOnly) args = Array.Empty<string>();
if (args.Length > 1) throw new ArgumentException("Run from the repository root with an optional external Jev directory.");
var jev = Path.GetFullPath(args.Length == 0 ? "Jev" : args[0]);
if (args.Length == 0) Seed.Verify(jev);
var root = Directory.GetCurrentDirectory();
var fixes = Path.Combine(root, "Bichon");
var temp = Directory.CreateTempSubdirectory("crystal-bichon-");
int checks = 0;
void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
    checks++;
}

Check(Globals.DataRange == 16 && ActorSight.Range == 24, "Visual reach must not alter gameplay range");
Check(ActorSight.Includes(ObjectType.Player) && ActorSight.Includes(ObjectType.Monster) &&
      ActorSight.Includes(ObjectType.Merchant) && !ActorSight.Includes(ObjectType.Hero) &&
      ActorSight.Includes(ObjectType.Item) && !ActorSight.Includes(ObjectType.Spell),
    "Only ordinary players, monsters, NPCs and ground drops can extend their presentation");
var viewOrigin = new Point(100, 100);
Check(!ActorSight.IsOuter(viewOrigin, new Point(116, 116)) &&
      ActorSight.IsOuter(viewOrigin, new Point(117, 116)) &&
      ActorSight.IsOuter(viewOrigin, new Point(124, 124)) &&
      !ActorSight.IsOuter(viewOrigin, new Point(125, 124)),
    "Stock inner area and widened outer square stay disjoint");
Check(ActorSight.IsPresentationPacket(ObjectType.Player, new S.ObjectRun()) &&
      ActorSight.IsPresentationPacket(ObjectType.Player, new S.ObjectRemove()) &&
      ActorSight.IsPresentationPacket(ObjectType.Merchant, new S.NPCImageUpdate()) &&
      !ActorSight.IsPresentationPacket(ObjectType.Player, new S.ObjectHealth()) &&
      !ActorSight.IsPresentationPacket(ObjectType.Player, new S.ObjectItem()) &&
      !ActorSight.IsPresentationPacket(ObjectType.Spell, new S.ObjectSpell()),
    "Outer actor broadcasts do not contain health, inventory or spell-world packets");
Check(ActorSight.IsPresentationPacket(ObjectType.Item, new S.ObjectItem()) &&
      ActorSight.IsPresentationPacket(ObjectType.Item, new S.ObjectGold()) &&
      ActorSight.IsPresentationPacket(ObjectType.Item, new S.ObjectRemove()) &&
      !ActorSight.IsPresentationPacket(ObjectType.Item, new S.ObjectWalk()) &&
      !ActorSight.IsPresentationPacket(ObjectType.Item, new S.ObjectHealth()) &&
      !ActorSight.IsPresentationPacket(ObjectType.Item, new S.GainedGold()),
    "Ground drops send only normal visual add/remove packets outside the stock band");

try
{
    Directory.SetCurrentDirectory(temp.FullName);
    File.Copy(Path.Combine(jev, "Server.MirDB"), "Server.MirDB");
    Directory.CreateDirectory("Maps");
    File.Copy(Path.Combine(jev, "Maps", "0.map"), "Maps/0.map");
    if (args.Length == 0)
    {
        foreach (var file in new[] { "4.map", "HF1.map", "HF2.map", "0100.map", "0101.map", "0104.map", "0105.map", "0111.map", "0112.map", "0132.map", "0110.map", "0115.map", "0127.map", "0136.map", "DY_Pharmacy.map", "1.map", "3.map", "UMM.map", "0145.map" })
            File.Copy(Path.Combine(jev, "Maps", file), Path.Combine("Maps", file));
        foreach (var file in new[] { "D2009.map", "D2010.map", "D2012.map", "D2013.map", "D2003.map", "D2004.map", "D2005.map", "D2007.map", "HELL03.map", "HELL201.map" })
            File.Copy(Path.Combine(jev, "Maps", file.ToLowerInvariant()), Path.Combine("Maps", file));
        PassageChecks.CopyMaps(jev);
        DoorwayWidthChecks.CopyWidthMaps(jev);
        SingleBuildingEntranceChecks.CopyMaps(jev);
    }
    Settings.Load();
    if (questsOnly)
    {
        QuestChecks.Run(jev, Check);
        Console.WriteLine($"Crystal quest checks passed ({checks})");
        return;
    }

    var world = Envir.Edit;
    Check(world.LoadDB(), "Read original Jev");
    var town = world.MapInfoList.Single(m => m.FileName == "0");

    void CheckRoutes(Envir env)
    {
        if (args.Length != 0) return;
        LandingChecks.Verify(env, Check);
        PassageChecks.Verify(env, Check);
        DoorwayWidthChecks.Verify(env, Check);
        TavernRouteChecks.Verify(env, Check);
        SingleBuildingEntranceChecks.Verify(env, Check);
        var castle = env.MapInfoList.Single(m => m.Index == 77);
        var down = env.MapInfoList.Single(m => m.Index == 344).Movements.Single();
        var up = env.MapInfoList.Single(m => m.Index == 345).Movements;
        Check(!castle.Movements.Any(m => m.MapIndex == 388) &&
              env.MapInfoList.Sum(m => m.Movements.Count) == 1979, "Keep the exact stock transfer count after the approved entrance reduction and repairs");
        Check(down.Source == new Point(284, 281) && down.MapIndex == 345 &&
              down.Destination == new Point(14, 386) && down.ShowOnBigMap && down.Icon == 34,
              "Restore the stock HellFire landing and keep the entrance icon");
        Check(up.Count(m => m.MapIndex == 344 && m.Destination == new Point(282, 279)) == 3 &&
              up.Any(m => m.MapIndex == 344 && m.Source == new Point(14, 387)),
              "Keep all three HellFire return triggers");
        var province = env.MapInfoList.Single(m => m.Index == 1);
        var library = env.MapInfoList.Single(m => m.Index == 29);
        Check(library.Movements.Select(route => route.Source).SequenceEqual(new[] {
                new Point(14, 16), new Point(15, 15), new Point(16, 14) }) &&
            library.Movements.All(route => route.MapIndex == 1 && route.Destination == new Point(284, 638) &&
                !route.NeedMove && !route.NeedHole && route.ConquestIndex == 0 && !route.ShowOnBigMap && route.Icon == 0),
            "All three Library staircase strips land on the stock exterior apron");
        Check(province.Movements.Where(route => route.MapIndex == 29).Select(route => (route.Source, route.Destination))
            .SequenceEqual(new[] { (new Point(283, 636), new Point(13, 15)) }),
            "Keep one verified exterior Library stair trigger and preserve all returns");
        foreach (var (id, x, y) in new[] { (20, 399, 225), (21, 403, 221) })
        {
            Check(province.Movements.Count(m => m.MapIndex == id) == 1 &&
                  !province.Movements.Any(m => m.Source == new Point(x, y)) &&
                  province.Movements.Count(m => m.Source == new Point(x + 2, y) && m.MapIndex == id &&
                      m.Destination == new Point(10, 16) && !m.NeedHole && !m.NeedMove &&
                      m.ConquestIndex == 0 && !m.ShowOnBigMap && m.Icon == 0) == 1 &&
                  !province.Movements.Any(m => m.Source == new Point(x + 1, y)),
                  $"Move just the secondary Academy {id} route");
        }
    }

    var wideEntrances = new[]
    {
        (From: 93, Source: new Point(18, 21), To: 94, Landing: new Point(287, 279), Group: 2),
        (From: 93, Source: new Point(17, 22), To: 94, Landing: new Point(287, 279), Group: 2),
        (From: 96, Source: new Point(17, 22), To: 97, Landing: new Point(81, 84), Group: 2),
    };
    void CheckWideEntrances(Envir env, bool geometry = false)
    {
        if (args.Length != 0) return;
        foreach (var (from, source, to, landing, group) in wideEntrances)
        {
            var fromInfo = env.MapInfoList.Single(map => map.Index == from);
            var toInfo = env.MapInfoList.Single(map => map.Index == to);
            var lane = fromInfo.Movements.Single(move => move.Source == source);
            Check(lane.MapIndex == to && lane.Destination == landing && !lane.NeedHole && !lane.NeedMove &&
                  lane.ConquestIndex == 0 && !lane.ShowOnBigMap && lane.Icon == 0 &&
                  !toInfo.Movements.Any(move => move.Source == landing),
                $"Add exactly one ordinary, iconless, non-bouncing lane at {from}:{source}");
            if (!geometry) continue;
            var map = new Map(fromInfo);
            var target = new Map(toInfo);
            Check(map.Load() && map.ValidPoint(source) && (map.DoorIndex[source.X, source.Y]?.index ?? 0) == group &&
                  target.Load() && target.ValidPoint(landing), "Walkable threshold and safe paired landing");
        }

        var original = env.MapInfoList.Single(map => map.Index == 1).Movements.Single(move => move.Source == new Point(322, 247));
        Check(original.MapIndex == 6 && original.Destination == new Point(4, 10), "Preserve the original Bookshop left strip");
        foreach (var (id, other, x, y, dx, dy) in new[] {
            (6, 1, 4, 11, 322, 248), (94, 93, 287, 280, 19, 21), (94, 93, 286, 281, 18, 22),
            (97, 96, 82, 83, 18, 21), (97, 96, 83, 82, 19, 20)
        })
            Check(env.MapInfoList.Single(map => map.Index == id).Movements.Any(move =>
                move.Source == new Point(x, y) && move.MapIndex == other && move.Destination == new Point(dx, dy)),
                "Preserve the existing return strip");

        var province = env.MapInfoList.Single(map => map.Index == 1);
        var accessory = env.MapInfoList.Single(map => map.Index == 11);
        Check(province.Movements.Where(route => route.MapIndex == 11)
            .Select(route => (route.Source, route.Destination)).SequenceEqual(new[] {
                (new Point(295,285), new Point(8,23)), (new Point(305,276), new Point(20,11))
            }), "Each actual stair has one trigger; returns and floor remain unchanged");
        Check(accessory.Movements.Select(route => (route.Source, route.Destination)).SequenceEqual(new[] {
                (new Point(9,25), new Point(295,286)), (new Point(9,24), new Point(296,286)),
                (new Point(21,12), new Point(306,276)), (new Point(21,13), new Point(306,277))
            }) && accessory.Movements.All(route => route.MapIndex == 1 && !route.NeedHole && !route.NeedMove &&
                route.ConquestIndex == 0 && !route.ShowOnBigMap && route.Icon == 0),
            "Preserve both existing east and west return strips and their flags");
        if (geometry)
        {
            var outside = new Map(province);
            var inside = new Map(accessory);
            Check(outside.Load() && outside.ValidPoint(305,275) && outside.ValidPoint(305,276) &&
                !outside.ValidPoint(305,274) && !outside.ValidPoint(306,275),
                "Preserve both open treads and blocked top/jamb in the native layout");
            Check(inside.Load() && new[] { new Point(9,24), new Point(9,25), new Point(21,12), new Point(21,13) }
                .All(point => inside.ValidPoint(point)), "Both stair exits retain their full walkable native width");
        }
    }

    CheckRoutes(world);
    CheckWideEntrances(world, true);
    if (args.Length == 0)
    {
        var hf2 = new Map(world.MapInfoList.Single(m => m.Index == 345));
        Check(hf2.Load() && !hf2.ValidPoint(25, 43) && hf2.ValidPoint(14, 386) && hf2.ValidPoint(14, 387),
            "Use a walkable second floor landing next to the return trigger");
        var library = new Map(world.MapInfoList.Single(m => m.Index == 29));
        var province = new Map(town);
        Check(library.Load() && province.Load() && library.ValidPoint(14, 16) && library.ValidPoint(15, 15) &&
              library.ValidPoint(16, 14) && !province.ValidPoint(283, 638) && province.ValidPoint(284, 638),
              "Both formerly broken return strips are walkable and target the verified apron, not the blocked rim");
        BichonPatches.ApplyWorld(world);
        CheckRoutes(world);
        CheckWideEntrances(world);
        LandingChecks.VerifyGeometry(world, Check);
        PassageChecks.Verify(world, Check, true);
        DoorwayWidthChecks.Verify(world, Check, true);
        SingleBuildingEntranceChecks.Verify(world, Check, true);
        SingleBuildingEntranceChecks.VerifyNativeMovement(world, Check);
        SingleBuildingEntranceChecks.UpgradeAndGuards(world, Check);
        TavernRouteChecks.Verify(world, Check, true);
        PlacementChecks.Run(world, jev, Check);
    }

    var canonicalTownBytes = File.ReadAllBytes("Maps/0.map");
    var isOriginalTown = BichonPatches.UsesOriginalTownDoors(town, canonicalTownBytes);
    Check(args.Length == 1 || isOriginalTown, "Bundled Bichon must match the canonical original");
    if (isOriginalTown)
    {
        Check(BichonPatches.UsesOriginalTownDoors(town, canonicalTownBytes), "Exact original Bichon uses native door field");
        Check(!BichonPatches.UsesOriginalTownDoors(new MapInfo { Index = 2, FileName = "0" }, canonicalTownBytes),
            "Unrelated map identities do not opt into the native door field");
        Check(!BichonPatches.UsesOriginalTownDoors(town, canonicalTownBytes[..^1]),
            "Changed map bytes do not opt into the canonical decoder");

        var originalTown = new Map(new MapInfo { Index = town.Index, FileName = town.FileName });
        Check(originalTown.Load() && originalTown.Width == 700 && originalTown.Height == 700,
            "Crystal's runtime decoder opens the original Bichon map");
        foreach (var door in new[] {
            (new Point(326, 288), (byte)3), (new Point(354, 319), (byte)4),
            (new Point(271, 256), (byte)7), (new Point(283, 268), (byte)9),
            (new Point(278, 239), (byte)22), (new Point(285, 237), (byte)23),
            (new Point(414, 243), (byte)45),
            (new Point(295, 251), (byte)55), (new Point(396, 230), (byte)58),
            (new Point(400, 225), (byte)59), (new Point(404, 221), (byte)60)
        })
        {
            Check(originalTown.ValidPoint(door.Item1) &&
                originalTown.DoorIndex[door.Item1.X, door.Item1.Y]?.index == door.Item2,
                $"Native Bichon door at {door.Item1}");
            Check(!originalTown.CheckDoorOpen(door.Item1) && originalTown.OpenDoor(door.Item2) &&
                originalTown.CheckDoorOpen(door.Item1), $"Crystal opens native Bichon door {door.Item2}");
        }
        Check(originalTown.DoorIndex[328, 267] == null, "Decorative animation does not create a door");

        // Map.Process uses the same stopped test clock throughout these ticks.
        // Exercise the real close dispatch, including overlapping cell ranges.
        void CheckClose(Map map, byte id, Point second, Point edge, bool shared)
        {
            var group = map.Doors.Single(d => d.index == id);
            RecordingSightPlayer Watch(Point tile)
            {
                var player = new RecordingSightPlayer { Info = new CharacterInfo(), CurrentMap = map, CurrentLocation = tile };
                map.Players.Add(player);
                return player;
            }
            var first = Watch(group.Location);
            var nearby = Watch(second);
            var boundary = Watch(edge);
            var outside = Watch(new Point(edge.X + 1, edge.Y));
            Check(map.OpenDoor(id), $"Open group {id} before testing close");
            group.LastTick = Envir.Main.Time - 5000;
            map.Process();
            Check(group.DoorState == DoorState.Open && new[] { first, nearby, boundary, outside }.All(p => p.Packets.Count == 0),
                $"No early close for group {id}");
            group.LastTick--;
            map.Process();
            map.Process();
            bool ClosedOnce(RecordingSightPlayer player) =>
                player.Packets.Count == 1 && player.Packets[0] is S.Opendoor { Close: true } packet && packet.DoorIndex == id;
            Check(group.DoorState != DoorState.Open && ClosedOnce(first) && outside.Packets.Count == 0 &&
                (shared ? ClosedOnce(nearby) && ClosedOnce(boundary) : nearby.Packets.Count == 0 && boundary.Packets.Count == 0),
                $"Close group {id} once per viewer within stock range at eligible sites");
            map.Players.Clear();
        }

        CheckClose(originalTown, 22, new Point(307, 627), new Point(324, 628), true);
        CheckClose(originalTown, 55, new Point(295, 251), new Point(312, 256), true);
        CheckClose(originalTown, 60, new Point(404, 221), new Point(421, 222), true);
        CheckClose(originalTown, 61, new Point(307, 614), new Point(326, 616), true);
        // A single entrance retains the stock first-cell radius even on this map.
        CheckClose(originalTown, 45, new Point(433, 242), new Point(433, 243), false);
        var customMap = new Map(new MapInfo { Index = 2, FileName = "0" });
        customMap.AddDoor(55, new Point(106, 315));
        customMap.AddDoor(55, new Point(295, 251));
        CheckClose(customMap, 55, new Point(295, 251), new Point(311, 251), false);

        Check(originalTown.ValidPoint(new Point(328, 264)) &&
            originalTown.ValidPoint(new Point(288, 616)) &&
            originalTown.ValidPoint(new Point(339, 186)), "Recognized starts and moved James are walkable");

        var blockedExits = new HashSet<Point> { new(399, 225), new(403, 221) };
        foreach (var movement in town.Movements)
            Check(originalTown.ValidPoint(movement.Source) ==
                  (args.Length == 0 || !blockedExits.Contains(movement.Source)),
                $"Preserve the stock Bichon exit collision at {movement.Source}");
        if (args.Length == 0)
            foreach (var (id, x, y, group) in new[] { (20, 399, 225, 59), (21, 403, 221, 60) })
            {
                var room = new Map(world.MapInfoList.Single(m => m.Index == id));
                Check(room.Load() && room.ValidPoint(10, 16) &&
                      room.Info.Movements.Any(m => m.MapIndex == 1 && m.Source == new Point(11, 16)), "Use the original walkable landing and adjacent exit");
                Check(!originalTown.ValidPoint(x, y) && originalTown.ValidPoint(x + 2, y) &&
                      originalTown.DoorIndex[x + 2, y]?.index == group,
                    "The new threshold uses the same native door without changing collision");
            }
        foreach (var movement in world.MapInfoList.Where(m => m.Index != town.Index)
            .SelectMany(m => m.Movements).Where(m => m.MapIndex == town.Index))
            Check(originalTown.ValidPoint(movement.Destination) == (movement.Destination != new Point(283, 638)),
                $"Preserve the stock Bichon arrival collision at {movement.Destination}");
        Check(originalTown.ValidPoint(new Point(100, 408)), "New Cloud tile is walkable");
    }

    // Exercise real ground appearance and removal dispatch with synthetic
    // connections. No listener, movement or pickup requests run in this test.
    var sightMap = new Map(town);
    RecordingSightPlayer viewerAt(int x, int y)
    {
        var viewer = new RecordingSightPlayer { Info = new CharacterInfo() };
        viewer.CurrentMap = sightMap;
        viewer.CurrentLocation = new Point(x, y);
        sightMap.Players.Add(viewer);
        return viewer;
    }

    var owner = viewerAt(116, 116);
    var outer = viewerAt(124, 124);
    var outside = viewerAt(125, 124);
    var drops = new List<ItemObject>();
    for (int i = 0; i < 256; i++)
    {
        var position = new Point(100, 100);
        var gold = new ItemObject(owner, 123u, position) { Owner = owner };
        var item = new ItemObject(owner, new UserItem(new ItemInfo { Name = "Sight fixture", Image = 1 }), position) { Owner = owner };
        gold.Spawned();
        item.Spawned();
        drops.Add(gold);
        drops.Add(item);
    }

    Check(owner.Packets.OfType<S.ObjectGold>().Count() == 256 &&
          owner.Packets.OfType<S.ObjectItem>().Count() == 256 &&
          outer.Packets.OfType<S.ObjectGold>().Count() == 256 &&
          outer.Packets.OfType<S.ObjectItem>().Count() == 256 &&
          outside.Packets.Count == 0 && drops.All(drop => drop.Owner == owner),
        "Crowded appearance dispatch is bounded and does not change ownership");
    var ownSight = outer.Packets.Select(packet => packet is S.ObjectGold goldPacket
        ? goldPacket.ObjectID : ((S.ObjectItem)packet).ObjectID).ToHashSet();
    foreach (var drop in drops)
        drop.Despawn();
    Check(ownSight.Count == drops.Count &&
          outer.Packets.OfType<S.ObjectRemove>().Select(packet => packet.ObjectID).ToHashSet().SetEquals(ownSight) &&
          owner.Packets.OfType<S.ObjectRemove>().Count() == drops.Count &&
          outside.Packets.Count == 0,
        "Real ground despawn dispatch removes every visible ground object and nothing beyond 24 tiles");

    // The supported Windows runtime resolves map names case-insensitively.
    var maps = Directory.EnumerateFiles(Path.Combine(jev, "Maps"))
        .Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
    var missing = world.MapInfoList.Select(m => m.FileName + ".map").Where(name => !maps.Contains(name)).ToList();
    Check(missing.Count == 0, $"Missing maps in the seed: {string.Join(", ", missing)}");
    Console.WriteLine($"Resolved {world.MapInfoList.Count} database map records using Windows filename rules.");
    var border = town.SafeZones.Single(s => s.Location == new Point(288, 616));
    var townStart = town.SafeZones.Single(s => s.Location == new Point(328, 264));
    Check(world.MapInfoList.SelectMany(m => m.SafeZones).Single(s => s.StartPoint) == townStart,
        "Bichon town must be the only start");
    Check(!border.StartPoint && border.Size == 10 && townStart.Size == 10, "Keep both safe zones");
    var james = world.NPCInfoList.Single(n => n.Index == 54);
    Check(james.Location == new Point(339, 186), "James must stand on the new tile");
    var cloud = world.NPCInfoList.Single(n => n.Index == 19);
    Check(cloud.Location == (isOriginalTown ? new Point(100, 408) : new Point(101, 411)),
        "Only the original town layout moves the stock Cloud record");
    world.SaveDB();
    Check(Envir.Main.LoadDB(), "Read saved world");
    if (args.Length == 0) HelmetChecks.Run(Check);
    MeleeProtocolChecks.Run(Check);
    if (args.Length == 0) GmLoginPersistenceChecks.Run(jev, Check);
    CheckRoutes(Envir.Main);
    CheckWideEntrances(Envir.Main);
    if (args.Length == 0) PlacementChecks.Verify(Envir.Main, Check);
    Check(Envir.Main.MapInfoList.SelectMany(m => m.SafeZones).Single(s => s.StartPoint).Location == townStart.Location,
        "Spawn survived database upgrade");
    Check(Envir.Main.NPCInfoList.Single(n => n.Index == 54).Location == james.Location, "James survived reload");
    Check(Envir.Main.NPCInfoList.Single(n => n.Index == 19).Location == cloud.Location, "Cloud survived reload");

    // Simulate an existing world prepared by the Python tool and upgraded by Crystal.
    if (args.Length == 0)
    {
        var castle = world.MapInfoList.Single(m => m.Index == 77);
        var down = world.MapInfoList.Single(m => m.Index == 344).Movements.Single();
        var customTarget = new MapInfo { Index = 388, FileName = "Custom" };
        var first = new MovementInfo { Source = new Point(70, 191), Destination = new Point(77, 74),
            MapIndex = 388, ShowOnBigMap = true, Icon = 33 };
        var second = new MovementInfo { Source = new Point(71, 190), Destination = new Point(77, 74),
            MapIndex = 388 };
        castle.Movements.AddRange(new[] { first, second });
        world.MapInfoList.Add(customTarget);
        down.Destination = new Point(16, 382);
        BichonPatches.ApplyWorld(world);
        Check(castle.Movements.Contains(first) && castle.Movements.Contains(second) &&
            down.Destination == new Point(16, 382), "Keep an operator map 388 and custom landing");
        world.MapInfoList.Remove(customTarget);
        first.NeedHole = true;
        second.Icon = 1;
        down.Destination = new Point(25, 43);
        down.NeedMove = true;
        BichonPatches.ApplyWorld(world);
        Check(castle.Movements.Contains(first) && castle.Movements.Contains(second) &&
            down.Destination == new Point(25, 43), "Respect custom gates and icons");
        first.NeedHole = down.NeedMove = false;
        second.Icon = 0;
        File.WriteAllText("Maps/4.map", "custom castle");
        File.WriteAllText("Maps/HF2.map", "custom second floor");
        BichonPatches.ApplyWorld(world);
        Check(castle.Movements.Contains(first) && castle.Movements.Contains(second) &&
            down.Destination == new Point(25, 43), "Do not change routes on other layouts");
        foreach (var file in new[] { "4.map", "HF2.map" })
            File.Copy(Path.Combine(jev, "Maps", file), Path.Combine("Maps", file), true);
        var academySource = new Point(399, 225);
        var academyOpen = new Point(401, 225);
        var academy = town.Movements.Single(m => m.Source == academyOpen);
        academy.Source = academySource;
        var conflicting = new MovementInfo { Source = academyOpen, MapIndex = 20, Destination = new Point(12, 16) };
        town.Movements.Add(conflicting);
        BichonPatches.ApplyWorld(world);
        Check(academy.Source == academySource && conflicting.Destination == new Point(12, 16),
            "Keep an operator transfer already occupying the walkable Academy column");
        town.Movements.Remove(conflicting);
        academy.NeedHole = true;
        BichonPatches.ApplyWorld(world);
        Check(academy.Source == academySource, "Do not move a customized secondary Academy gate");
        academy.NeedHole = false;
        File.AppendAllText("Maps/0111.map", "custom academy");
        BichonPatches.ApplyWorld(world);
        Check(academy.Source == academySource, "Do not move the stock trigger with different room bytes");
        File.Copy(Path.Combine(jev, "Maps", "0111.map"), "Maps/0111.map", true);
        SingleBuildingEntranceChecks.RestoreFormerLanes(world, 1, 29, new Point(283, 635));
        var library = world.MapInfoList.Single(m => m.Index == 29);
        var south = library.Movements.Single(route => route.Source == new Point(14, 16));
        var centre = library.Movements.Single(route => route.Source == new Point(15, 15));
        var landing = new Point(283, 638);
        south.Destination = centre.Destination = landing;
        centre.NeedHole = true;
        BichonPatches.ApplyWorld(world);
        Check(south.Destination == landing && centre.Destination == landing && centre.NeedHole,
            "Keep the complete staircase profile if one Library row is operator-edited");
        centre.NeedHole = false;
        var occupancy = new MovementInfo { Source = new Point(284, 638), MapIndex = 29, Destination = new Point(13, 15) };
        town.Movements.Add(occupancy);
        BichonPatches.ApplyWorld(world);
        Check(south.Destination == landing && centre.Destination == landing,
            "Do not land characters on a customized destination trigger");
        town.Movements.Remove(occupancy);
        var entry = town.Movements.Single(route => route.Source == new Point(282, 635));
        entry.Destination = new Point(16, 13);
        BichonPatches.ApplyWorld(world);
        Check(south.Destination == landing && centre.Destination == landing,
            "Require each of the three unchanged exterior entries");
        entry.Destination = new Point(15, 14);
        File.AppendAllText("Maps/0132.map", "custom library");
        BichonPatches.ApplyWorld(world);
        Check(south.Destination == landing && centre.Destination == landing,
            "Do not repair Library returns with different room bytes");
        File.Copy(Path.Combine(jev, "Maps", "0132.map"), "Maps/0132.map", true);
        // Only a complete stock gate profile permits adding new lanes.
        foreach (var (from, source, _, _, _) in wideEntrances)
            world.MapInfoList.Single(map => map.Index == from).Movements.RemoveAll(move => move.Source == source);
        var hall = world.MapInfoList.Single(map => map.Index == 93);
        var forest = world.MapInfoList.Single(map => map.Index == 94);
        var laneOverride = new MovementInfo { Source = new Point(18, 21), MapIndex = 92, Destination = new Point(26, 24) };
        hall.Movements.Add(laneOverride);
        BichonPatches.ApplyWorld(world);
        Check(hall.Movements.Contains(laneOverride) && !hall.Movements.Any(move => move.Source == new Point(17, 22)),
            "An operator-occupied lane blocks the whole two-column gate update");
        hall.Movements.Remove(laneOverride);
        var back = forest.Movements.Single(move => move.Source == new Point(287, 280));
        back.NeedHole = true;
        BichonPatches.ApplyWorld(world);
        Check(!hall.Movements.Any(move => move.Source == new Point(17, 22)), "A custom reciprocal gate keeps its profile");
        back.NeedHole = false;
        File.AppendAllText("Maps/D2010.map", "operator terrain");
        BichonPatches.ApplyWorld(world);
        Check(!hall.Movements.Any(move => move.Source == new Point(18, 21)), "A different paired landing layout prevents the addition");
        File.Copy(Path.Combine(jev, "Maps", "d2010.map"), "Maps/D2010.map", true);

        var eastPoint = new Point(305, 275);
        town.Movements.RemoveAll(move => move.Source == eastPoint);
        var shop = world.MapInfoList.Single(map => map.Index == 11);
        var eastReturn = shop.Movements.Single(move => move.Source == new Point(21, 12));
        eastReturn.NeedMove = true;
        BichonPatches.ApplyWorld(world);
        Check(!town.Movements.Any(move => move.Source == eastPoint), "Require the ordinary reciprocal Accessories East profile");
        eastReturn.NeedMove = false;
        var eastOverride = new MovementInfo { Source = eastPoint, MapIndex = 11, Destination = new Point(21, 12), Icon = 9 };
        town.Movements.Add(eastOverride);
        BichonPatches.ApplyWorld(world);
        Check(town.Movements.Count(move => move.Source == eastPoint) == 1 && town.Movements.Contains(eastOverride) &&
              eastOverride.Destination == new Point(21, 12) && eastOverride.Icon == 9,
              "Leave a pre-existing operator route on the east tread alone");
        town.Movements.Remove(eastOverride);
        File.AppendAllText("Maps/0105.map", "operator accessories layout");
        BichonPatches.ApplyWorld(world);
        Check(!town.Movements.Any(move => move.Source == eastPoint), "Require exact paired Accessories Store layout bytes");
        File.Copy(Path.Combine(jev, "Maps", "0105.map"), "Maps/0105.map", true);

        foreach (var (from, source, _, _, _) in wideEntrances)
            world.MapInfoList.Single(map => map.Index == from).Movements.RemoveAll(move => move.Source == source);
        SingleBuildingEntranceChecks.RestoreFormerLanes(world, 172, 175);
        LandingChecks.StageOldRowsAndCheckGuards(world, jev, Check);
        PassageChecks.CheckCustomGuards(world, jev, Check);
        DoorwayWidthChecks.CheckCustomGuards(world, Check);
        TavernRouteChecks.StageOldRowsAndCheckGuards(world, jev, Check);
        SingleBuildingEntranceChecks.RestoreFormerLanes(world, 172, 175);
        // Save the old rows in the current database format before the runtime loads them.
    }
    border.StartPoint = true;
    townStart.StartPoint = false;
    world.SaveDB();
    Check(Envir.Main.LoadDB(), "Read earlier installation");
    CheckRoutes(Envir.Main);
    CheckWideEntrances(Envir.Main);
    Check(Envir.Main.MapInfoList.SelectMany(m => m.SafeZones).Single(s => s.StartPoint).Location == townStart.Location,
        "Move stock start even when James has already moved");
    Check(Envir.Main.NPCInfoList.Single(n => n.Index == 54).Location == james.Location, "Keep prepared James");

    var other = town.SafeZones.First(s => s != border && s != townStart);
    other.StartPoint = true;
    james.Location = new Point(330, 260);
    cloud.Location = new Point(99, 408);
    BichonPatches.ApplyWorld(world);
    Check(other.StartPoint && !townStart.StartPoint && border.StartPoint, "Keep multiple starts");
    border.StartPoint = false;
    BichonPatches.ApplyWorld(world);
    Check(other.StartPoint && !townStart.StartPoint && !border.StartPoint, "Keep custom starts");
    Check(james.Location == new Point(330, 260), "Keep custom James");
    Check(cloud.Location == new Point(99, 408), "Keep custom Cloud placement");
    cloud.Location = new Point(101, 411);
    other.StartPoint = false;
    border.StartPoint = true;
    File.WriteAllText("Maps/0.map", "unrecognised map");
    BichonPatches.ApplyWorld(world);
    Check(border.StartPoint && !townStart.StartPoint, "Skip a different map");
    Check(cloud.Location == new Point(101, 411), "Do not move Cloud on unrecognised maps");

    using var prose = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "world-prose.json")));
    var checkedProse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    void CheckScript(string name, string replacement)
    {
        var path = Path.Combine("Envir", "NPCs", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var source = Path.Combine(jev, path);
        File.Copy(source, path, true);
        var effective = replacement == null ? source : Path.Combine(fixes, "NPCs", replacement);
        var listedProse = prose.RootElement.TryGetProperty(name, out var proseEntry);
        var hasProse = args.Length == 0 && listedProse;
        var expected = effective;
        if (hasProse)
        {
            checkedProse.Add(name);
            expected = Path.Combine(fixes, "NPCs", proseEntry.GetProperty("resource").GetString());
            Check(Hash(effective).Equals(proseEntry.GetProperty("source").GetString(), StringComparison.OrdinalIgnoreCase),
                $"Prose source differs from the existing effective script {name}");
            Check(Hash(expected).Equals(proseEntry.GetProperty("updated").GetString(), StringComparison.OrdinalIgnoreCase),
                $"Prose resource digest differs {name}");
        }
        else if (args.Length != 0 && prose.RootElement.TryGetProperty(name, out var externalProse))
        {
            // The optional external input may contain an exact reviewed file
            // or unmodified stock, but not every bundled Jev NPC is present.
            if (Hash(effective).Equals(externalProse.GetProperty("source").GetString(), StringComparison.OrdinalIgnoreCase))
                expected = Path.Combine(fixes, "NPCs", externalProse.GetProperty("resource").GetString());
        }
        Check(BichonPatches.ReadNpc(path).SequenceEqual(File.ReadAllLines(expected)), $"Incorrect NPC {name}");
        Check(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(source)), $"Source changed {name}");
        if (replacement == null && !hasProse) return;
        File.Copy(effective, path, true);
        Check(BichonPatches.ReadNpc(path).SequenceEqual(File.ReadAllLines(expected)), $"Prepared effective script {name}");
        if (hasProse)
        {
            File.Copy(expected, path, true);
            Check(BichonPatches.ReadNpc(path).SequenceEqual(File.ReadAllLines(expected)), $"Prepared prose {name}");
            Check(File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(expected)), $"Prepared prose changed {name}");
        }
        File.AppendAllText(path, Environment.NewLine + "; Operator customisation");
        Check(BichonPatches.ReadNpc(path).SequenceEqual(File.ReadAllLines(path)), $"Preserve near-match custom {name}");
        File.WriteAllText(path, "Custom script");
        Check(BichonPatches.ReadNpc(path).SequenceEqual(new[] { "Custom script" }), $"Custom {name}");
    }

    using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "scripts.json")));
    var entries = manifest.RootElement.EnumerateObject().ToArray();
    Check(entries.Length == 46 && entries.Count(e => e.Value.TryGetProperty("updated", out _)) == 44,
        "Expected 46 scripts with 44 Bichon dialogue replacements");
    foreach (var entry in entries)
        CheckScript(entry.Name, entry.Value.TryGetProperty("updated", out _) ? entry.Name : null);
    for (int i = 0; i < 10; i++)
        CheckScript($"GuildTerritory/GA{i}/GTTeleporter-GA{i}.txt", "GTTeleporter.txt");

    // Check the normal parser as well as stock, pre-installed and custom copies.
    // An external Jev installation may predate these five script paths.
    if (args.Length == 0)
    {
        using var repairs = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "world-scripts.json")));
        var names = new[] {
            "MongchonProvince/SabukWall/Potion.txt", "BichonProvince/OmaCave/Grim.txt",
            "SerpentValley/Village/MirGuide.txt", "MongchonProvince/MudWall/MirGuide.txt", "PrajnaIsland/MirGuide.txt"
        };
        Check(repairs.RootElement.EnumerateObject().Count() == names.Length + 5, "Unexpected world dialogue repair");
        foreach (var name in names)
        {
            var relative = repairs.RootElement.GetProperty(name).GetProperty("resource").GetString();
            CheckScript(name, relative);
            var path = Path.Combine(Settings.NPCPath, name);
            var source = Path.Combine(jev, "Envir", "NPCs", name);
            File.Copy(source, path, true);
            var stock = File.ReadAllBytes(source);
            var updated = File.ReadAllBytes(Path.Combine(fixes, "NPCs", relative));
            var script = NPCScript.GetOrAdd(0, name[..^4], NPCScriptType.Normal);
            script.LoadInfo();
            var pages = script.NPCPages.ToDictionary(page => page.Key, StringComparer.OrdinalIgnoreCase);
            Check(pages[NPCScript.MainKey].SegmentList.Count > 0, $"Opening missing for {name}");
            if (name.EndsWith("/Potion.txt"))
            {
                Check(stock[0] == '1' && stock.Skip(1).SequenceEqual(updated), "Only fix Harry's opening");
                Check(pages.ContainsKey(NPCScript.BuySellKey) && pages.ContainsKey(NPCScript.BuyBackKey)
                    && script.Types.SequenceEqual(new[] { ItemType.Potion }) && script.Goods.Count == 18,
                    "Harry must keep the Jev potion counter");
                continue;
            }

            var grim = name.EndsWith("/Grim.txt");
            // ParseGoods takes shop UIDs from line indices. Append Grim's topic after Trade.
            var offset = grim ? stock.Length : stock.AsSpan().IndexOf("[Quests]"u8);
            Check(offset >= 0 && updated.Take(offset).SequenceEqual(stock.Take(offset))
                && updated.TakeLast(stock.Length - offset).SequenceEqual(stock.Skip(offset)),
                $"Keep original dialogue, stock and quest records for {name}");
            var topics = grim ? new[] { "talk" }
                : new[] { "combattech", "34678", "37894", "37682", "54678", "46783", "54768" };
            foreach (var topic in topics)
            {
                var segment = pages[$"[@{topic}]"].SegmentList.Single();
                Check(segment.Say.Count > 1 && segment.CheckList.Count == 0
                    && segment.ActList.Count == 0 && segment.ElseActList.Count == 0
                    && segment.Buttons.Count == 2 && segment.Buttons[1] == "[@exit]"
                    && pages.ContainsKey(segment.Buttons[0]), $"Expected help only at {name} {topic}");
            }
        }
    }

    if (args.Length == 0)
    {
        // Keep the ten original world-repair assertions above authoritative.
        // Their resources are still pinned even when runtime serves new prose.
        using var worldRepairs = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "world-scripts.json")));
        var alreadyChecked = manifest.RootElement.EnumerateObject().Select(e => e.Name)
            .Concat(worldRepairs.RootElement.EnumerateObject().Select(e => e.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in prose.RootElement.EnumerateObject())
        {
            if (checkedProse.Contains(entry.Name)) continue;
            string repair = null;
            if (worldRepairs.RootElement.TryGetProperty(entry.Name, out var worldRepair))
                repair = worldRepair.GetProperty("resource").GetString();
            else if (alreadyChecked.Contains(entry.Name))
                throw new InvalidOperationException($"Unverified existing dialogue baseline for {entry.Name}");
            CheckScript(entry.Name, repair);
        }
        Check(checkedProse.Count == prose.RootElement.EnumerateObject().Count(), "Every prose overlay was verified");
        // Reload clean metadata for the exhaustive placement/quest review.
        File.Copy(Path.Combine(jev, "Server.MirDB"), "Server.MirDB", true);
        Check(world.LoadDB(), "Load stock identities for comprehensive prose coverage");
        NpcProseChecks.Run(jev, fixes, world, Check);
        ServiceChecks.Run(jev, fixes, Check);
        QuestChecks.Run(jev, Check);
    }
    Console.WriteLine($"Bichon checks passed ({checks})");
}
finally
{
    Directory.SetCurrentDirectory(root);
    temp.Delete(true);
}

sealed class RecordingSightPlayer : PlayerObject
{
    public readonly List<Packet> Packets = new();

    public override void Enqueue(Packet packet)
    {
        if (packet != null)
            Packets.Add(packet);
    }
}
