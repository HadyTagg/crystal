using Server.MirDatabase;
using System.Drawing;
using System.Security.Cryptography;
using System.Text.Json;

namespace Server.MirEnvir;

// Ship fixes with Server.Library so the editor, game server and reloads agree.
// Apply only recognised inputs. Crystal's normal save path owns the database.
internal static partial class BichonPatches
{
    private const string TownMap = "ed4783215ffa989658f79892c2dd6720753fb111e1102cb14da8e6182d88d7f6";
    private const string OriginalTownMap = "146a7e0af3e8990c2e36324a026a117bf1625b2a502d4e937edd5f090819103d";
    private static readonly Point OldStart = new(288, 616);
    private static readonly Point TownStart = new(328, 264);

    internal static void ApplyWorld(Envir world)
    {
        ApplyStockRoutes(world);
        ApplyVerifiedPassages(world);
        ApplyVerifiedPharmacyWidth(world);
        ApplyVerifiedStoneTombWidths(world);
        ApplyVerifiedFinalWidths(world);
        ApplyDungeonEntranceWidth(world);
        ApplyStockDoorwayLandings(world);
        ApplyStockPlacements(world);
        BichonHeroStock.ApplyItems(world);
        world.QuestRepairs = BichonQuests.Prepare(world);

        var town = world.MapInfoList.Find(m => m.Index == 1 && m.FileName == "0");
        var path = Path.Combine(Settings.MapPath, "0.map");
        if (town == null || !File.Exists(path)) return;
        using var map = File.OpenRead(path);
        var mapHash = SHA256.HashData(map);
        var isOriginalTown = Matches(mapHash, OriginalTownMap);
        if (!Matches(mapHash, TownMap) && !isOriginalTown) return;

        // Only relocate the stock Cloud record on the matching original town layout.
        // Custom NPC records and the previous bundled town retain their positions.
        if (isOriginalTown)
        {
            ApplyTavernRoutes(world, town);
            ApplyAcademyRoutes(world, town);
            ApplyLibraryRoutes(world, town);
            ApplyBookshopEntranceWidth(world, town);
            ApplyAccessoryEastEntranceWidth(world, town);
            ApplyVerifiedTownWidths(world, town);
            var cloud = world.NPCInfoList.Find(n => n.Index == 19 && n.MapIndex == town.Index
                && n.FileName == "BichonProvince/SinCloud" && n.Name == "HighAssassin_Cloud"
                && n.Location == new Point(101, 411));
            if (cloud != null)
            {
                cloud.Location = new Point(100, 408);
                MessageQueue.Instance.Enqueue("Bichon: moved High Assassin Cloud to (100, 408).");
            }
        }

        var james = world.NPCInfoList.Find(n => n.Index == 54 && n.MapIndex == town.Index
            && n.FileName == "BichonProvince/BichonWall/SubjagationManager"
            && n.Name == "SubjagationManager_James" && n.Location == new Point(343, 182));
        if (james != null)
        {
            james.Location = new Point(339, 186);
            MessageQueue.Instance.Enqueue("Bichon: moved Subjugation Manager James to (339, 186).");
        }

        // A custom start anywhere in the database takes precedence.
        var starts = world.MapInfoList.SelectMany(m => m.SafeZones).Where(z => z.StartPoint).Take(2).ToArray();
        var old = town.SafeZones.Find(z => z.Location == OldStart && z.Size == 10);
        var target = town.SafeZones.Find(z => z.Location == TownStart && z.Size == 10);
        if (old == null || target == null || starts.Length != 1 || starts[0] != old) return;

        old.StartPoint = false;
        target.StartPoint = true;
        MessageQueue.Instance.Enqueue("Bichon: new characters start at (328, 264).");
    }

    // These corrections have no dependency on the installed Bichon layout.
    // Match the complete stock row before reading a map, including its big-map icon.
    private static void ApplyStockRoutes(Envir world)
    {
        const string castleHash = "2762E2F373480235F1D39CE08516BA6A395D67B86843D9559373673AC2D5D055";
        const string hf1Hash = "02272E8B1CD70AD77D8BBC16C42B82639B94377CB46EF66A57B7A9BD1633D8B1";
        const string hf2Hash = "3574D1B1A5E61D104AD0598B78B66225EDBB1E331F55C468395ABF0CDA0C746B";

        MapInfo StockMap(int index, string file, string title)
        {
            var maps = world.MapInfoList.Where(m => m.Index == index).ToArray();
            return maps.Length == 1 && maps[0].FileName == file && maps[0].Title == title ? maps[0] : null;
        }

        static MovementInfo StockExit(MapInfo map, Point source, int target, Point destination, int icon)
        {
            var rows = map.Movements.Where(m => m.Source == source).ToArray();
            if (rows.Length != 1) return null;
            var row = rows[0];
            return row.MapIndex == target && row.Destination == destination && !row.NeedHole && !row.NeedMove &&
                row.ConquestIndex == 0 && row.ShowOnBigMap == (icon != 0) && row.Icon == icon ? row : null;
        }

        var castle = StockMap(77, "4", "CastleGi-Ryoong");
        if (castle != null && !world.MapInfoList.Any(m => m.Index == 388))
        {
            var first = StockExit(castle, new Point(70, 191), 388, new Point(77, 74), 33);
            var second = StockExit(castle, new Point(71, 190), 388, new Point(77, 74), 0);
            if ((first != null || second != null) && MatchesLayout(castle, castleHash))
            {
                if (first != null) castle.Movements.Remove(first);
                if (second != null) castle.Movements.Remove(second);
                MessageQueue.Instance.Enqueue("CastleGi-Ryoong: removed obsolete exits to missing map 388.");
            }
        }

        var hf1 = StockMap(344, "HF1", "HellFire_1F");
        var hf2 = StockMap(345, "HF2", "HellFire_2F");
        if (hf1 == null || hf2 == null) return;
        var entrance = StockExit(hf1, new Point(284, 281), 345, new Point(25, 43), 34);
        var landing = new Point(14, 386);
        if (entrance == null || hf2.Movements.Any(m => m.Source == landing) ||
            !MatchesLayout(hf1, hf1Hash) || !MatchesLayout(hf2, hf2Hash)) return;
        entrance.Destination = landing;
        MessageQueue.Instance.Enqueue("HellFire: restored the second floor landing at (14, 386).");
    }

    // The two stock Tavern entrances were paired with the opposite interior
    // stair. The lower threshold also has a later, already-correct duplicate.
    // Correct only the two wrong landings on the exact stock map and row profile.
    private static void ApplyTavernRoutes(Envir world, MapInfo town)
    {
        if (town.Title != "BichonProvince" || town.RequiredGroup ||
            world.MapInfoList.Count(map => map.Index == 1) != 1)
            return;

        var room = UnmodifiedDoorMap(world, 13, "0101", "Tavern",
            "24aed46f71f631c5312c9f096ccc8b58292605e8243b4aa8270378ecf440a707");
        if (room == null || room.Movements.Count != 3 ||
            !ExactDoorLane(room, new Point(10, 22), 1, new Point(286, 297)) ||
            !ExactDoorLane(room, new Point(18, 14), 1, new Point(290, 294)) ||
            !ExactDoorLane(room, new Point(3, 19), 14, new Point(11, 13)) ||
            town.Movements.Count(move => move.MapIndex == 13) != 3)
            return;

        var upper = new Point(289, 292);
        var lower = new Point(286, 296);
        var upperLanding = new Point(17, 13);
        var lowerLanding = new Point(9, 22);
        var upperRows = town.Movements.Where(move => move.Source == upper).ToArray();
        var lowerRows = town.Movements.Where(move => move.Source == lower).ToArray();

        static bool Stock(MovementInfo move, Point landing) =>
            move.MapIndex == 13 && move.Destination == landing &&
            !move.NeedHole && !move.NeedMove && move.ConquestIndex == 0 &&
            !move.ShowOnBigMap && move.Icon == 0;

        if (upperRows.Length != 1 || lowerRows.Length != 2 ||
            !Stock(upperRows[0], lowerLanding) || !Stock(lowerRows[0], upperLanding) ||
            !Stock(lowerRows[1], lowerLanding) ||
            room.Movements.Any(move => move.Source == upperLanding || move.Source == lowerLanding) ||
            room.ActiveCoords.Contains(upperLanding) || room.ActiveCoords.Contains(lowerLanding) ||
            town.ActiveCoords.Contains(upper) || town.ActiveCoords.Contains(lower) ||
            world.NPCInfoList.Any(npc => npc.MapIndex == room.Index &&
                (npc.Location == upperLanding || npc.Location == lowerLanding) ||
                npc.MapIndex == town.Index && (npc.Location == upper || npc.Location == lower)))
            return;

        upperRows[0].Destination = upperLanding;
        lowerRows[0].Destination = lowerLanding;
        MessageQueue.Instance.Enqueue("Bichon: paired the two Tavern entrances with their corresponding interior stairs.");
    }

    // Both original secondary sources are solid. Move only the untouched
    // stock record to the adjacent walkable column of the same native door.
    // The recognized room assets guarantee that its original landing fits.
    private static void ApplyAcademyRoutes(Envir world, MapInfo town)
    {
        if (town.Title != "BichonProvince" || world.MapInfoList.Count(map => map.Index == town.Index) != 1)
            return;

        void Shift(Point blocked, Point open, int id, string file, string hash)
        {
            var matches = town.Movements.Where(move => move.Source == blocked).ToArray();
            if (matches.Length != 1 || town.Movements.Any(move => move.Source == open))
                return;

            var route = matches[0];
            if (route.MapIndex != id || route.Destination != new Point(10, 16) || route.NeedMove ||
                route.NeedHole || route.ConquestIndex != 0 || route.ShowOnBigMap || route.Icon != 0)
                return;

            var rooms = world.MapInfoList.Where(map => map.Index == id).ToArray();
            if (rooms.Length != 1 || rooms[0].FileName != file || rooms[0].Title != "Academy" ||
                rooms[0].RequiredGroup || !MatchesLayout(rooms[0], hash))
                return;

            route.Source = open;
            MessageQueue.Instance.Enqueue($"Bichon: moved the blocked Academy {file} entrance {blocked} to {open}.");
        }

        Shift(new Point(399, 225), new Point(401, 225), 20, "0111",
            "f4f5c0ba115d60f64f6ac48741ac990aaedd49af7bd01f8732d1112db66d3309");
        Shift(new Point(403, 221), new Point(405, 221), 21, "0112",
            "93e7d3158840a79a58b6a4f2a9e2744ddf87f1e29d8e05fdd823e2dc7515891c");
    }

    // Two strips of the same staircase target a stock solid rim tile.
    // The third strip supplies the verified safe destination and remains unchanged.
    private static void ApplyLibraryRoutes(Envir world, MapInfo town)
    {
        if (town.Title != "BichonProvince" || town.RequiredGroup ||
            world.MapInfoList.Count(map => map.Index == 1) != 1)
            return;

        var rooms = world.MapInfoList.Where(map => map.Index == 29).ToArray();
        if (rooms.Length != 1 || rooms[0].FileName != "0132" || rooms[0].Title != "Library" ||
            rooms[0].RequiredGroup || rooms[0].Movements.Count != 3 ||
            !MatchesLayout(rooms[0], "72410a15c4b27626a8aceee19748c8414daea6fde066c8368a9708c2e804279a"))
            return;

        static MovementInfo Exact(MapInfo map, Point source, int target, Point destination)
        {
            var rows = map.Movements.Where(route => route.Source == source).ToArray();
            if (rows.Length != 1) return null;
            var route = rows[0];
            return route.MapIndex == target && route.Destination == destination && !route.NeedMove &&
                !route.NeedHole && route.ConquestIndex == 0 && !route.ShowOnBigMap && route.Icon == 0
                ? route : null;
        }

        if (town.Movements.Count(route => route.MapIndex == 29) != 3 ||
            Exact(town, new Point(283, 636), 29, new Point(13, 15)) == null ||
            Exact(town, new Point(282, 636), 29, new Point(14, 15)) == null ||
            Exact(town, new Point(282, 635), 29, new Point(15, 14)) == null ||
            town.Movements.Any(route => route.Source == new Point(284, 638)))
            return;

        var room = rooms[0];
        var blocked = new Point(283, 638);
        var safe = new Point(284, 638);
        var south = Exact(room, new Point(14, 16), 1, blocked);
        var centre = Exact(room, new Point(15, 15), 1, blocked);
        if (south == null || centre == null || Exact(room, new Point(16, 14), 1, safe) == null)
            return;

        south.Destination = centre.Destination = safe;
        MessageQueue.Instance.Enqueue("Bichon: restored the two Library staircase returns to the existing safe landing (284, 638).");
    }

    // Additional lanes are part of the existing physical openings, not apron
    // tiles. The precise stock layout hashes cover their walkability and gate IDs.
    private static void ApplyBookshopEntranceWidth(Envir world, MapInfo town)
    {
        if (town.Title != "BichonProvince" || town.RequiredGroup ||
            world.MapInfoList.Count(map => map.Index == 1) != 1)
            return;

        var room = UnmodifiedDoorMap(world, 6, "0104", "Library",
            "9ac8d4763481c5abf9d1b36b9c20e3cb3260da77b6e9b4f7f44783e7c856dabc");
        if (room == null || town.Movements.Count(move => move.MapIndex == 6) != 1 ||
            !ExactDoorLane(town, new Point(322, 247), 6, new Point(4, 10)) ||
            !ExactDoorLane(room, new Point(4, 11), 1, new Point(322, 248)))
            return;

        AddDoorLanes(world, town, room, new Point(4, 10), new Point(323, 247));
    }

    private static void ApplyAccessoryEastEntranceWidth(Envir world, MapInfo town)
    {
        if (town.Title != "BichonProvince" || town.RequiredGroup ||
            world.MapInfoList.Count(map => map.Index == 1) != 1)
            return;

        var shop = UnmodifiedDoorMap(world, 11, "0105", "AccessoryStore",
            "4f3107bea826525877f232accf477a1aac79830d338370abd3cc4a77a9df6191");
        if (shop == null || town.Movements.Count(move => move.MapIndex == 11) != 3 ||
            shop.Movements.Count(move => move.MapIndex == 1) != 4 ||
            !ExactDoorLane(town, new Point(295, 284), 11, new Point(8, 23)) ||
            !ExactDoorLane(town, new Point(295, 285), 11, new Point(8, 23)) ||
            !ExactDoorLane(town, new Point(305, 276), 11, new Point(20, 11)) ||
            !ExactDoorLane(shop, new Point(9, 24), 1, new Point(296, 286)) ||
            !ExactDoorLane(shop, new Point(9, 25), 1, new Point(295, 286)) ||
            !ExactDoorLane(shop, new Point(21, 12), 1, new Point(306, 276)) ||
            !ExactDoorLane(shop, new Point(21, 13), 1, new Point(306, 277)))
            return;

        // The second tread is already floor. The jamb immediately north is not.
        AddDoorLanes(world, town, shop, new Point(20, 11), new Point(305, 275));
    }

    private static void ApplyDungeonEntranceWidth(Envir world)
    {
        var hall = UnmodifiedDoorMap(world, 93, "D2009", "SoleSpiritHall",
            "e8d718664f16204d1a7d3c95760c0df4d9a5ac459dc801bb59c139237a839693");
        var death = UnmodifiedDoorMap(world, 94, "D2010", "HwanMaJin",
            "d3f3ba15849d823043f2111d359f592a15ddd8b8a2a533c244b92644f9bd2a73");
        if (hall != null && death != null && hall.Movements.Count(move => move.MapIndex == 94) == 2 &&
            ExactDoorLane(hall, new Point(19, 20), 94, new Point(287, 280), 34) &&
            ExactDoorLane(hall, new Point(20, 19), 94, new Point(287, 279)) &&
            ExactDoorLane(death, new Point(287, 280), 93, new Point(19, 21)) &&
            ExactDoorLane(death, new Point(286, 281), 93, new Point(18, 22)))
            AddDoorLanes(world, hall, death, new Point(287, 279), new Point(18, 21), new Point(17, 22));

        var prison = UnmodifiedDoorMap(world, 96, "D2012", "PrisonHall",
            "2f995dd71c3681e36f9fa2951c377f63d6a09fd793d593a3a9ef05eda5536427");
        var next = UnmodifiedDoorMap(world, 97, "D2013", "DarkDevilPalace",
            "b9b2a3828a0f5f1e4320767958c1eab947cb8e2e35b1a4156226b70950077fb0");
        if (prison != null && next != null && prison.Movements.Count(move => move.MapIndex == 97) == 2 &&
            ExactDoorLane(prison, new Point(18, 21), 97, new Point(82, 83), 34) &&
            ExactDoorLane(prison, new Point(19, 20), 97, new Point(83, 82)) &&
            ExactDoorLane(next, new Point(82, 83), 96, new Point(18, 21), 34) &&
            ExactDoorLane(next, new Point(83, 82), 96, new Point(19, 20)))
            AddDoorLanes(world, prison, next, new Point(81, 84), new Point(17, 22));
    }

    // Preserve the exact opening width; use only its verified existing landing.
    private static void ApplyStockDoorwayLandings(Envir world)
    {
        void Redirect(MapInfo source, MapInfo target, Point blocked, Point safe,
            (Point Tile, int Icon)[] siblings, params (Point Tile, int Icon)[] repairs)
        {
            if (source == null || target == null ||
                target.Movements.Any(move => move.Source == safe) || target.ActiveCoords.Contains(safe) ||
                world.NPCInfoList.Any(npc => npc.MapIndex == target.Index && npc.Location == safe) ||
                siblings.Any(row => !ExactDoorLane(source, row.Tile, target.Index, safe, row.Icon)) ||
                repairs.Any(row => source.ActiveCoords.Contains(row.Tile) ||
                    world.NPCInfoList.Any(npc => npc.MapIndex == source.Index && npc.Location == row.Tile) ||
                    !ExactDoorLane(source, row.Tile, target.Index, blocked, row.Icon)))
                return;

            foreach (var row in repairs)
                source.Movements.Single(move => move.Source == row.Tile).Destination = safe;
            MessageQueue.Instance.Enqueue($"{source.FileName}: restored {repairs.Length} blocked landing(s) into {target.FileName}.");
        }

        var overpass = UnmodifiedDoorMap(world, 337, "HELL03", "HellOverpass",
            "88bdcb1d0100a3365e47ff1dafaebdb38f300031632a0022454c7d4ab7d0bbd7");
        var ice = UnmodifiedDoorMap(world, 338, "HELL201", "IceHellCavern",
            "79437d6f4a039c83c45de8abfbee6b718340af6e7787beb229a3839059e9489a");
        Redirect(overpass, ice, new Point(55, 33), new Point(54, 32), new[] { (new Point(276, 26), 34) },
            (new Point(277, 27), 0), (new Point(275, 26), 0));

        var second = UnmodifiedDoorMap(world, 88, "D2004", "BlackDragonDungeon_2F",
            "da3318e138597f975d87667793dcaf86c005bff2362e44a4be07e700f34bde39");
        var first = UnmodifiedDoorMap(world, 87, "D2003", "BlackDragonDungeon_1F",
            "9544c9a78645e7d7f05df70c13be12dfb284002af6e3cffa61c3d03dff2d3729");
        Redirect(second, first, new Point(30, 92), new Point(30, 81), new[] { (new Point(77, 76), 34) },
            (new Point(77, 77), 0));

        var hwan = UnmodifiedDoorMap(world, 91, "D2007", "HwanMaJin",
            "50ce172526a98c25d274c548968505f8ee3b6ce2f068ed9199477ac9afc465b2");
        var purgatory = UnmodifiedDoorMap(world, 89, "D2005", "PurgatoryHall",
            "568b5b092c2001cc15191799298098345753bc8664270cf9e87bf297e2e58464");
        Redirect(hwan, purgatory, new Point(30, 11), new Point(29, 30),
            new[] { (new Point(96, 23), 0), (new Point(36, 59), 0) }, (new Point(95, 23), 0));

        var valley = UnmodifiedDoorMap(world, 103, "UMM", "SeokchoValley",
            "a5060a3c5ba7086cb243aa137ee0ff35644bc40b3000ebcb28cd810868190596");
        var woods = UnmodifiedDoorMap(world, 64, "1", "WoomyonWoods(S)",
            "35a503121e815118ba3a8a0c8f9a621c19a878667366743753a070b17071317c");
        if (valley != null && ExactDoorLane(valley, new Point(459, 199), 64, new Point(156, 402)) &&
            ExactDoorLane(valley, new Point(461, 201), 64, new Point(158, 402)))
            Redirect(valley, woods, new Point(155, 402), new Point(157, 402),
                new[] { (new Point(460, 200), 0) }, (new Point(458, 198), 31));

        var mongchon = UnmodifiedDoorMap(world, 172, "3", "MongchonProvince",
            "d22ee456e9cff79ff199a0f8e9351a435b832347d5bb4e801337ad7e9c072211");
        var inn = UnmodifiedDoorMap(world, 175, "0145", "Inn",
            "a44af8b38e990c947d3d701a723567b9a39c1b15444fc962980788cdfb713bd9");
        if (mongchon != null && ExactDoorLane(mongchon, new Point(306, 368), 175, new Point(6, 16)))
            Redirect(mongchon, inn, new Point(8, 19), new Point(7, 17),
                new[] { (new Point(306, 369), 0) }, (new Point(305, 368), 0));
    }

    private static MapInfo UnmodifiedDoorMap(Envir world, int id, string file, string title, string hash)
    {
        var maps = world.MapInfoList.Where(map => map.Index == id).ToArray();
        return maps.Length == 1 && maps[0].FileName == file && maps[0].Title == title &&
            !maps[0].RequiredGroup && MatchesLayout(maps[0], hash) ? maps[0] : null;
    }

    private static bool ExactDoorLane(MapInfo map, Point source, int target, Point destination, int icon = 0)
    {
        var rows = map.Movements.Where(move => move.Source == source).ToArray();
        return rows.Length == 1 && rows[0].MapIndex == target && rows[0].Destination == destination &&
            !rows[0].NeedHole && !rows[0].NeedMove && rows[0].ConquestIndex == 0 &&
            rows[0].ShowOnBigMap == (icon != 0) && rows[0].Icon == icon;
    }

    private static void AddDoorLanes(Envir world, MapInfo source, MapInfo target, Point landing, params Point[] lanes)
    {
        if (target.Movements.Any(move => move.Source == landing) || target.ActiveCoords.Contains(landing) ||
            world.NPCInfoList.Any(npc => npc.MapIndex == target.Index && npc.Location == landing) ||
            lanes.Any(lane => source.Movements.Any(move => move.Source == lane) ||
                source.ActiveCoords.Contains(lane) ||
                world.NPCInfoList.Any(npc => npc.MapIndex == source.Index && npc.Location == lane)))
            return;

        foreach (var lane in lanes)
            source.Movements.Add(new MovementInfo { Source = lane, MapIndex = target.Index, Destination = landing });
        MessageQueue.Instance.Enqueue($"{source.FileName}: restored {lanes.Length} stock doorway lane(s) into {target.FileName}.");
    }

    private static bool MatchesLayout(MapInfo map, string expected)
    {
        var path = Path.Combine(Settings.MapPath, map.FileName + ".map");
        if (!File.Exists(path)) return false;
        try
        {
            using var file = File.OpenRead(path);
            return Matches(SHA256.HashData(file), expected);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageQueue.Instance.Enqueue($"Skipped world correction for {map.FileName}: {error.Message}");
            return false;
        }
    }

    // The original source uses v0's native door field, not its animation byte.
    // Keep all other v0 sites and customized map copies on the existing decoder.
    internal static bool UsesOriginalTownDoors(MapInfo info, byte[] bytes) =>
        info.Index == 1 && info.FileName == "0" &&
        Matches(SHA256.HashData(bytes), OriginalTownMap);

    private record Script(string Source, string Updated, string Resource, string[] Previous = null)
    {
        internal bool RecognizesPrevious(byte[] hash) =>
            Previous != null && Previous.Any(previous => Matches(hash, previous));
    }
    private static readonly Dictionary<string, Script> Scripts = LoadScripts();
    private static readonly Dictionary<string, Script> ProseScripts = LoadProseScripts("world-prose.json", "Dialogue/", false);
    private static readonly Dictionary<string, Script> SystemProse = LoadProseScripts("world-system-prose.json", "Dialogue/", true);
    private static readonly Dictionary<string, Script> QuestProse = LoadProseScripts("world-quest-prose.json", "", false, quest: true);

    private static Stream Resource(string name) =>
        typeof(BichonPatches).Assembly.GetManifestResourceStream("Bichon." + name)
        ?? throw new InvalidDataException($"Missing embedded Bichon resource {name}");

    private static Dictionary<string, Script> LoadScripts()
    {
        var scripts = new Dictionary<string, Script>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { "scripts.json", "world-scripts.json" })
        {
            using var manifest = Resource(name);
            using var document = JsonDocument.Parse(manifest);
            foreach (var entry in document.RootElement.EnumerateObject())
            {
                if (!entry.Value.TryGetProperty("updated", out var updated)) continue;
                // Several maps use the same script filename with different content.
                var resource = entry.Value.TryGetProperty("resource", out var file) ? file.GetString() : entry.Name;
                scripts.Add(entry.Name, new Script(entry.Value.GetProperty("source").GetString(),
                    updated.GetString(), Path.GetFileName(resource)));
            }
        }

        var transporter = new Script(
            "4e866f96b0f876b8808430ae31f86760f26aa353f8e60ee4aab138ca200fff23",
            "e8423dee6f606bbe1d352e8115f2a542f5c7e4e0881ea301874d2755614ffc74",
            "GTTeleporter.txt");
        for (int i = 0; i < 10; i++)
            scripts.Add($"GuildTerritory/GA{i}/GTTeleporter-GA{i}.txt", transporter);
        return scripts;
    }

    private static Dictionary<string, Script> LoadProseScripts(string manifestName, string resourcePrefix, bool system, bool quest = false)
    {
        var scripts = new Dictionary<string, Script>(StringComparer.OrdinalIgnoreCase);
        var resources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var manifest = Resource(manifestName);
        using var document = JsonDocument.Parse(manifest);
        foreach (var entry in document.RootElement.EnumerateObject())
        {
            var source = entry.Value.GetProperty("source").GetString();
            var updated = entry.Value.GetProperty("updated").GetString();
            var relative = entry.Value.GetProperty("resource").GetString();
            var resource = Path.GetFileName(relative);
            var previous = entry.Value.TryGetProperty("previous", out var prior)
                ? prior.EnumerateArray().Select(value => value.GetString()).ToArray() : Array.Empty<string>();
            // Existing repairs compose with the prose overlay. A wording
            // revision cannot declare stock to be the repaired baseline.
            if (relative != resourcePrefix + resource || !resource.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                || !resources.Add(resource)
                || (quest && !resource.StartsWith("quest-prose-", StringComparison.Ordinal))
                || Scripts.Values.Any(existing => string.Equals(existing.Resource, resource, StringComparison.OrdinalIgnoreCase))
                || entry.Name.Contains("..", StringComparison.Ordinal)
                || (system != entry.Name.StartsWith("Envir/SystemScripts/", StringComparison.OrdinalIgnoreCase))
                || entry.Name.EndsWith("/IcemanStatue.txt", StringComparison.OrdinalIgnoreCase)
                || entry.Name.EndsWith("/LukeStatue.txt", StringComparison.OrdinalIgnoreCase)
                || !ValidSha(source) || !ValidSha(updated) || previous.Any(value => !ValidSha(value))
                || previous.Distinct(StringComparer.OrdinalIgnoreCase).Count() != previous.Length
                || previous.Any(value => value.Equals(source, StringComparison.OrdinalIgnoreCase) ||
                    value.Equals(updated, StringComparison.OrdinalIgnoreCase))
                || (!quest && Scripts.TryGetValue(entry.Name, out var repair)
                    && !string.Equals(source, repair.Updated, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException($"Invalid embedded NPC prose entry {entry.Name}");
            }

            scripts.Add(entry.Name, new Script(source, updated, resource, previous));
        }
        return scripts;
    }

    private static bool ValidSha(string value) => value?.Length == 64 && value.All(Uri.IsHexDigit);

    private static bool Matches(byte[] digest, string expected) =>
        Convert.ToHexString(digest).Equals(expected, StringComparison.OrdinalIgnoreCase);

    internal static bool IsRecognizedQuestNpc(string path, string stockHash)
    {
        if (!File.Exists(path)) return false;
        var name = Path.GetRelativePath(Settings.NPCPath, path).Replace('\\', '/');
        var hash = SHA256.HashData(File.ReadAllBytes(path));
        return Matches(hash, stockHash) || BichonNpcRoutes.IsKnownOpening(path, hash)
            || (Scripts.TryGetValue(name, out var repair) && (Matches(hash, repair.Source) || Matches(hash, repair.Updated)))
            || (ProseScripts.TryGetValue(name, out var prose) && (Matches(hash, prose.Source) || Matches(hash, prose.Updated) || prose.RecognizesPrevious(hash)));
    }

    internal static List<string> ReadNpc(string path, NPCInfo identity = null)
    {
        if (BichonNpcRoutes.TryReadOpening(path, identity, out var opening)) return opening;
        var name = Path.GetRelativePath(Settings.NPCPath, path).Replace('\\', '/');
        var hasRepair = Scripts.TryGetValue(name, out var repair);
        var hasProse = ProseScripts.TryGetValue(name, out var prose);
        if (!hasRepair && !hasProse) return File.ReadAllLines(path).ToList();

        using var file = File.OpenRead(path);
        var hash = SHA256.HashData(file);
        if (hasProse && Matches(hash, prose.Updated))
            return ReadLines(file); // Exact, already prepared prose.

        if (hasRepair && Matches(hash, repair.Source))
        {
            using var originalRepair = Resource(repair.Resource);
            var checkedHash = SHA256.HashData(originalRepair);
            if (!Matches(checkedHash, repair.Updated))
                throw new InvalidDataException($"Incorrect embedded Bichon script {name}");
            return hasProse && Matches(checkedHash, prose.Source)
                ? ReadProse(name, prose)
                : ReadLines(originalRepair);
        }

        if (hasProse && (Matches(hash, prose.Source) || prose.RecognizesPrevious(hash)))
            return ReadProse(name, prose);
        if (!hasRepair || !Matches(hash, repair.Updated))
            MessageQueue.Instance.Enqueue($"Bichon: keeping custom NPC script {name}.");
        return ReadLines(file);
    }

    // The shared include/insert is a separate source file. Apply its copy
    // review only to exact approved bytes; an operator's custom file wins.
    internal static List<string> ReadNpcDependency(string path)
    {
        var name = "Envir/" + Path.GetRelativePath(Settings.EnvirPath, path).Replace('\\', '/');
        if (!SystemProse.TryGetValue(name, out var prose)) return File.ReadAllLines(path).ToList();
        using var file = File.OpenRead(path);
        var hash = SHA256.HashData(file);
        if (Matches(hash, prose.Updated)) return ReadLines(file);
        if (Matches(hash, prose.Source) || prose.RecognizesPrevious(hash)) return ReadProse(name, prose);
        return ReadLines(file);
    }

    internal static List<string> ReadQuestProse(string path)
    {
        var name = Path.GetRelativePath(Settings.QuestPath, path).Replace('\\', '/');
        if (!QuestProse.TryGetValue(name, out var prose)) return File.ReadAllLines(path).ToList();
        using var file = File.OpenRead(path);
        var hash = SHA256.HashData(file);
        if (Matches(hash, prose.Updated)) return ReadLines(file);
        if (Matches(hash, prose.Source) || prose.RecognizesPrevious(hash)) return ReadProse(name, prose);
        return ReadLines(file);
    }

    // An exact installed prose copy remains the same stock quest for the
    // existing route-identity guards; a custom quest is never recognised.
    internal static bool IsRecognizedQuestProse(string path, string stockHash)
    {
        if (!File.Exists(path)) return false;
        var hash = SHA256.HashData(File.ReadAllBytes(path));
        if (Matches(hash, stockHash)) return true;
        var name = Path.GetRelativePath(Settings.QuestPath, path).Replace('\\', '/');
        return QuestProse.TryGetValue(name, out var prose) &&
            prose.Source.Equals(stockHash, StringComparison.OrdinalIgnoreCase) &&
            (Matches(hash, prose.Updated) || prose.RecognizesPrevious(hash));
    }

    private static List<string> ReadProse(string name, Script script)
    {
        using var resource = Resource(script.Resource);
        if (!Matches(SHA256.HashData(resource), script.Updated))
            throw new InvalidDataException($"Incorrect embedded NPC prose {name}");
        return ReadLines(resource);
    }

    private static List<string> ReadLines(Stream stream)
    {
        stream.Position = 0;
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is string line) lines.Add(line);
        return lines;
    }
}
