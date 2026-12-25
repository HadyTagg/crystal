using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class RequestChecks
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }

        // Invoke the same packet dispatcher as the game loop, with a disposable
        // in-memory connection. There is no live socket, world or account data.
        var con = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
        var packets = new ConcurrentQueue<Packet>();
        typeof(MirConnection).GetField("_sendList", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(con, packets);
        var dispatch = typeof(MirConnection).GetMethod("ProcessPacket", BindingFlags.Instance | BindingFlags.NonPublic)!;
        con.Stage = GameStage.Game;
        con.Observers = new();
        con.SentItemInfo = new();
        con.SentMapInfo = new();
        con.SentRankings = new();
        var p = (PlayerObject)RuntimeHelpers.GetUninitializedObject(typeof(PlayerObject));
        p.Connection = con;
        con.Player = p;
        p.Info = new CharacterInfo { Index = 1, Name = "ReliabilityFixture", Level = 1, Heroes = new HeroInfo[2] };
        p.Search = new();

        void Request(Packet packet) => dispatch.Invoke(con, new object[] { packet });
        void Drain() { while (packets.TryDequeue(out _)) { } }

        // Unknown and stale map IDs cannot dereference null, but the ordinary
        // setup and subsequent valid request retain their established replies.
        Request(new C.RequestMapInfo { MapIndex = int.MaxValue });
        Check(packets.Count == 1 && packets.TryPeek(out var setup) && setup is S.WorldMapSetupInfo
            && con.SentMapInfo.Count == 0, "Unknown map sent metadata or lost initial setup");
        Drain();
        Request(new C.RequestMapInfo { MapIndex = -1 });
        Check(packets.IsEmpty && con.SentMapInfo.Count == 0, "Negative map request changed state");
        var mapInfo = new MapInfo { Index = 101, Title = "Test map" };
        var map = new Map(mapInfo) { Width = 8, Height = 8 };
        Envir.Main.MapInfoList.Add(mapInfo);
        Envir.Main.MapList.Add(map);
        Request(new C.RequestMapInfo { MapIndex = mapInfo.Index });
        Check(packets.TryPeek(out var knownMap) && knownMap is S.NewMapInfo { MapIndex: 101 }
            && con.SentMapInfo.Contains(mapInfo), "Valid map request stopped working");
        Drain();
        Request(new C.RequestMapInfo { MapIndex = mapInfo.Index });
        Check(packets.IsEmpty, "Known map metadata was duplicated");

        // Reject invalid hero indices before altering the current selection or
        // despawning a hero; the original client selects alternate slots (1+).
        var first = new HeroInfo(new C.NewHero { Name = "First" }) { Index = 1 };
        var second = new HeroInfo(new C.NewHero { Name = "Second" }) { Index = 2 };
        p.Info.Heroes[0] = first;
        p.Info.Heroes[1] = second;
        p.CurrentHero = first;
        foreach (int index in new[] { int.MinValue, -1, 0, 2, int.MaxValue })
        {
            Request(new C.ChangeHero { ListIndex = index });
            Check(p.CurrentHero == first && p.Info.Heroes[0] == first && p.Info.Heroes[1] == second
                && packets.IsEmpty, "Invalid hero request changed selection");
        }
        Request(new C.ChangeHero { ListIndex = 1 });
        Check(p.CurrentHero == second && p.Info.Heroes[0] == second && p.Info.Heroes[1] == first
            && packets.Any(packet => packet is S.ChangeHero { FromIndex: 0 })
            && packets.Any(packet => packet is S.UpdateHeroSpawnState { State: HeroSpawnState.Unsummoned }),
            "Valid alternate hero switch failed");
        Drain();

        // A rank request uses zero for overall, then one per actual class.
        for (int i = 0; i < Envir.Main.RankClass.Length; i++)
            Envir.Main.RankClass[i] = new();
        var rank = new RankCharacterInfo { PlayerId = 1, Name = "RankFixture", level = 1 };
        Envir.Main.RankTop.Add(rank);
        Envir.Main.RankClass[^1].Add(rank);
        foreach (bool onlineOnly in new[] { false, true })
        foreach (byte category in new byte[] { 6, 255 })
        {
            Request(new C.GetRanking { RankType = category, RankIndex = 0, OnlineOnly = onlineOnly });
            Check(packets.IsEmpty, "Unknown ranking category sent a response");
        }
        Request(new C.GetRanking { RankType = 0, RankIndex = 0 });
        Check(packets.TryPeek(out var overall) && overall is S.Rankings { RankType: 0 }
            && ((S.Rankings)overall).Listings.Count == 1, "Overall ranking stopped working");
        Drain();
        Request(new C.GetRanking { RankType = (byte)Envir.Main.RankClass.Length, RankIndex = 0 });
        Check(packets.TryPeek(out var topClass) && topClass is S.Rankings
            && ((S.Rankings)topClass).Listings.Count == 1, "Highest valid class ranking stopped working");
        Drain();

        // Signed page indices and overflow-sized values are rejected, without
        // advancing PageSent. Regular page zero and page one still work.
        p.MarketPanelType = MarketPanelType.GameShop;
        p.Search = Enumerable.Range(1, 11).Select(i => new AuctionInfo
        {
            AuctionID = (ulong)i,
            Item = new UserItem(new ItemInfo { Index = i, Name = $"Fixture {i}", StackSize = 1 }),
            ItemType = MarketItemType.GameShop,
            Price = 100
        }).ToList();
        foreach (int page in new[] { int.MinValue, -1, int.MaxValue, int.MaxValue / 10 + 1 })
        {
            Request(new C.MarketPage { Page = page });
            Check(packets.IsEmpty && p.PageSent == 0, "Invalid market page changed pagination");
        }
        Request(new C.MarketPage { Page = 0 });
        var firstPage = packets.OfType<S.NPCMarketPage>().Single();
        Check(firstPage.Listings.Count == 10 && firstPage.Listings[0].AuctionID == 1
            && firstPage.Listings[9].AuctionID == 10, "First market page changed");
        Drain();
        Request(new C.MarketPage { Page = 1 });
        var secondPage = packets.OfType<S.NPCMarketPage>().Single();
        Check(secondPage.Listings.Count == 1 && secondPage.Listings[0].AuctionID == 11
            && p.PageSent == 1, "Second market page changed");
        Drain();
        // Every learned persistent player toggle uses the existing native
        // owner S138 result, including duplicate requests with the same state.
        // The client must not invent on/off status from a successful send.
        var togglePlayer = new PlayerObject
        {
            Info = new CharacterInfo { Index = 2, Name = "ToggleFixture" },
            Connection = con
        };
        con.Player = togglePlayer;
        var modes = new[] { Spell.Thrusting, Spell.HalfMoon, Spell.CrossHalfMoon, Spell.DoubleSlash };
        foreach (var spell in modes)
        {
            Envir.Main.MagicInfoList.Add(new MagicInfo { Spell = spell });
            togglePlayer.Info.Magics.Add(new UserMagic(spell));
        }
        bool Mode(Spell spell) => spell switch
        {
            Spell.Thrusting => togglePlayer.Info.Thrusting,
            Spell.HalfMoon => togglePlayer.Info.HalfMoon,
            Spell.CrossHalfMoon => togglePlayer.Info.CrossHalfMoon,
            Spell.DoubleSlash => togglePlayer.Info.DoubleSlash,
            _ => false
        };
        foreach (var spell in modes)
        foreach (var active in new[] { true, true, false, false })
        {
            Request(new C.SpellToggle { Spell = spell, CanUse = active });
            Check(Mode(spell) == active && packets.Count == 1 &&
                packets.TryPeek(out var ack) && ack is S.SpellToggle receipt &&
                receipt.ObjectID == togglePlayer.ObjectID && receipt.Spell == spell &&
                receipt.CanUse == active, "Persistent toggle lacks matching native S138 owner state");
            Drain();
        }
        togglePlayer.Dead = true;
        Request(new C.SpellToggle { Spell = Spell.HalfMoon, CanUse = true });
        Check(packets.IsEmpty && !togglePlayer.Info.HalfMoon, "Dead player cannot claim a persistent toggle");
        togglePlayer.Dead = false;
        togglePlayer.Info.Magics.RemoveAll(m => m.Spell == Spell.HalfMoon);
        Request(new C.SpellToggle { Spell = Spell.HalfMoon, CanUse = true });
        Check(packets.IsEmpty && !togglePlayer.Info.HalfMoon, "Unlearned toggle has no false acknowledgement");

        return checks;
    }
}
