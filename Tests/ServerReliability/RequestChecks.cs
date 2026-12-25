using System.Collections.Concurrent;
using System.Drawing;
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
    // Uninitialized recording subclass exercises virtual native Enqueue
    // call sites while keeping real hero load/account data out of the fixture.
    private sealed class RecordingHero : HeroObject
    {
        public RecordingHero(CharacterInfo info, PlayerObject owner) : base(info, owner) { }
        public List<Packet> Receipts;
        public bool AttackAllowed;
        public override bool CanAttack => AttackAllowed;
        public override void Enqueue(Packet p) => Receipts.Add(p);
        public override void Broadcast(Packet p) { }
        protected override void SendHealthChanged() { }
    }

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

        // Prepared skill acknowledgements use the real owner C69 and C14
        // dispatcher, exact native attack target loop, and expiry transition.
        Drain();
        togglePlayer.Info.Class = MirClass.Warrior;
        togglePlayer.Info.Level = 60;
        togglePlayer.Stats = new Stats { [Stat.HP] = 200, [Stat.MP] = 200, [Stat.MinDC] = 10, [Stat.MaxDC] = 10 };
        togglePlayer.Info.Mount = new MountInfo(togglePlayer);
        togglePlayer.HP = togglePlayer.MP = 100;
        togglePlayer.CurrentMap = new Map(new MapInfo { Index = 102, Title = "Prepared fixture" })
        {
            Width = 12, Height = 12, Cells = new Cell[12,12], DoorIndex = new DoorCellIndex(12,12)
        };
        var combatMap = togglePlayer.CurrentMap;
        for (int x = 0; x < combatMap.Width; x++)
        for (int y = 0; y < combatMap.Height; y++)
            combatMap.Cells[x,y] = new Cell { Attribute = CellAttribute.Walk };
        togglePlayer.CurrentLocation = new Point(4, 4);
        togglePlayer.Node = new LinkedListNode<MapObject>(togglePlayer);
        combatMap.AddObject(togglePlayer);
        var prepared = new[] { Spell.TwinDrakeBlade, Spell.CounterAttack, Spell.FlamingSword, Spell.Slaying };
        S.SpellToggle[] Receipts() => packets.OfType<S.SpellToggle>().ToArray();
        bool Receipt(Spell spell, bool state) => Receipts().Length == 1 &&
            Receipts()[0].ObjectID == togglePlayer.ObjectID && Receipts()[0].Spell == spell && Receipts()[0].CanUse == state;
        var snapshot = typeof(HumanObject).GetMethod("SendPreparedSpellSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var expiry = typeof(HumanObject).GetMethod("ExpirePreparedSpells", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void Expire(long now) => expiry.Invoke(togglePlayer, new object[] { now });
        void Snapshot(params bool[] expected)
        {
            snapshot.Invoke(togglePlayer, null);
            var rows = Receipts();
            Check(rows.Length == 4 && rows.Select(r => r.Spell).SequenceEqual(prepared) &&
                rows.Select(r => r.CanUse).SequenceEqual(expected) &&
                rows.All(r => r.ObjectID == togglePlayer.ObjectID && r.ObjectID != 0),
                "Prepared snapshot does not report four actual owner states in support-marker order");
            Drain();
        }
        Snapshot(false, false, false, false); // unlearned rows still mark support
        foreach (var spell in prepared)
        {
            Envir.Main.MagicInfoList.Add(new MagicInfo { Spell = spell, BaseCost = 1 });
            togglePlayer.Info.Magics.Add(new UserMagic(spell) { Level = 3 });
        }
        Envir.Main.BuffInfoList.AddRange(BuffInfo.Load());
        // No Slaying reproc while testing Flame and Twin independently.
        var slayingMagic = togglePlayer.GetMagic(Spell.Slaying);
        togglePlayer.Info.Magics.Remove(slayingMagic);
        foreach (var spell in prepared.Take(3))
        {
            Request(new C.SpellToggle { Spell = spell, canUse = (SpellToggleState)2 });
            Check(Receipts().Length == 0, "Invalid owner C69 produced prepared receipt");
            Drain();
        }
        Check(!togglePlayer.TwinDrakeBlade && !togglePlayer.CounterAttack && !togglePlayer.FlamingSword,
            "Malformed C69 changed prepared gameplay state");
        togglePlayer.MP = 0;
        Request(new C.SpellToggle { Spell = Spell.TwinDrakeBlade, CanUse = true });
        Check(Receipts().Length == 0 && !togglePlayer.TwinDrakeBlade, "Insufficient mana prepared Twin");
        Drain();
        togglePlayer.MP = 100;
        uint attackRequest = 0;
        void Attack(Spell spell)
        {
            togglePlayer.ActionTime = togglePlayer.AttackTime = 0;
            Request(new C.Attack { Direction = MirDirection.Right, Spell = spell, RequestID = ++attackRequest });
        }
        var target = MonsterObject.GetMonster(new MonsterInfo { Name = "Prepared target", AI = 0 });
        target.CurrentMap = combatMap;
        target.CurrentLocation = new Point(5, 4);
        target.Node = new LinkedListNode<MapObject>(target);
        foreach (var spell in new[] { Spell.TwinDrakeBlade, Spell.FlamingSword })
        {
            Request(new C.SpellToggle { Spell = spell, CanUse = true });
            Check(Receipt(spell, true), "Successful preparation lacks exact native owner true");
            Drain();
            Request(new C.SpellToggle { Spell = spell, CanUse = true });
            Check(Receipts().Length == 0, "Duplicate preparation produces extra receipt");
            Drain();
            Attack(spell);
            Check(Receipts().Length == 0 && packets.OfType<S.MeleeAttackResult>().Single().Accepted &&
                (spell == Spell.TwinDrakeBlade ? togglePlayer.TwinDrakeBlade : togglePlayer.FlamingSword),
                "Accepted empty melee swing incorrectly consumes preparation");
            Drain();
            combatMap.AddObject(target);
            Attack(spell);
            Check(Receipt(spell, false) && packets.OfType<S.MeleeAttackResult>().Single().Accepted &&
                !(spell == Spell.TwinDrakeBlade ? togglePlayer.TwinDrakeBlade : togglePlayer.FlamingSword),
                "Valid target attack did not confirm actual prepared consumption");
            Check(Array.FindIndex(packets.ToArray(), q => q is S.MeleeAttackResult) <
                Array.FindIndex(packets.ToArray(), q => q is S.SpellToggle), "Consumption precedes accepted attack receipt");
            combatMap.RemoveObject(target);
            togglePlayer.ActionList.Clear();
            Drain();
        }
        togglePlayer.FlamingSwordTime = 0;
        Request(new C.SpellToggle { Spell = Spell.FlamingSword, CanUse = true });
        Check(Receipt(Spell.FlamingSword, true), "Flame cannot prepare after its native recast gate");
        Drain();
        Expire(togglePlayer.FlamingSwordTime - 1);
        Check(packets.IsEmpty && togglePlayer.FlamingSword, "Flame expires prematurely");
        Expire(togglePlayer.FlamingSwordTime);
        Check(Receipt(Spell.FlamingSword, false) && !togglePlayer.FlamingSword, "Flame expiry lacks native false");
        Drain();
        Expire(togglePlayer.FlamingSwordTime);
        Check(packets.IsEmpty, "Expired Flame produces duplicate state");
        Request(new C.SpellToggle { Spell = Spell.CounterAttack, CanUse = true });
        Check(Receipt(Spell.CounterAttack, true) && togglePlayer.CounterAttack &&
            packets.OfType<S.AddBuff>().Any(), "Counter preparation lacks matching owner state and defence buff");
        Drain();
        // Real proc path: out-of-range cannot consume; the actual native RNG
        // gate is deterministic here and restored after test. Never change
        // gameplay random generation or force a production action.
        var counterCast = typeof(HumanObject).GetMethod("CounterAttackCast", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var counterMagic = togglePlayer.GetMagic(Spell.CounterAttack);
        target.CurrentLocation = new Point(8, 8);
        counterCast.Invoke(togglePlayer, new object[] { counterMagic, target });
        Check(packets.IsEmpty && togglePlayer.CounterAttack, "Out-of-range Counter incorrectly consumes");
        target.CurrentLocation = new Point(5, 4);
        var threadRng = (ThreadLocal<Random>)typeof(RandomProvider).GetField("RandomWrapper", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var originalRng = threadRng.Value;
        try
        {
            threadRng.Value = new Random(42);
            for (int i = 0; i < 100 && togglePlayer.CounterAttack; i++)
                counterCast.Invoke(togglePlayer, new object[] { counterMagic, target });
            Check(Receipt(Spell.CounterAttack, false) && !togglePlayer.CounterAttack &&
                packets.OfType<S.ObjectMagic>().Any(p => p.Spell == Spell.CounterAttack && p.Cast),
                "Actual Counter proc lacks authoritative false");
            Drain();
            togglePlayer.ActionList.Clear();
            togglePlayer.CounterAttackTime = 0;
            togglePlayer.MP = 100;
            Request(new C.SpellToggle { Spell = Spell.CounterAttack, CanUse = true });
            Check(Receipt(Spell.CounterAttack, true), "Counter may prepare again after native gate");
            Drain();
            Expire(togglePlayer.CounterAttackTime);
            Check(Receipt(Spell.CounterAttack, false) && !togglePlayer.CounterAttack, "Counter expiry lacks authoritative false");
            Drain();
            Expire(togglePlayer.CounterAttackTime);
            Check(packets.IsEmpty, "Expired Counter sends duplicate false");

            togglePlayer.Info.Magics.Add(slayingMagic);
            bool sawReproc = false, sawNoReproc = false;
            for (int i = 0; i < 100 && !(sawReproc && sawNoReproc); i++)
            {
                togglePlayer.Slaying = true;
                Attack(Spell.Slaying);
                var slayingRows = Receipts();
                Check(slayingRows.Length == (togglePlayer.Slaying ? 2 : 1) &&
                    slayingRows.All(r => r.Spell == Spell.Slaying && r.ObjectID == togglePlayer.ObjectID) &&
                    !slayingRows[0].CanUse && (!togglePlayer.Slaying || slayingRows[1].CanUse),
                    "Slaying consumption/reproc order not false then actual true");
                sawReproc |= togglePlayer.Slaying;
                sawNoReproc |= !togglePlayer.Slaying;
                Drain();
            }
            Check(sawReproc && sawNoReproc, "Both Slaying reproc and non-reproc were not exercised");
        }
        finally { threadRng.Value = originalRng; }
        togglePlayer.Slaying = true;
        togglePlayer.CurrentPoison = PoisonType.Paralysis;
        Attack(Spell.Slaying);
        Check(Receipt(Spell.Slaying, false) && !togglePlayer.Slaying &&
            !packets.OfType<S.MeleeAttackResult>().Single().Accepted, "Rejected Slaying cancellation lacks native false");
        Drain();
        togglePlayer.CurrentPoison = PoisonType.None;
        // Snapshot preserves actual booleans even while dead; UI decides
        // whether the owner may display a usable preparation.
        togglePlayer.Slaying = togglePlayer.TwinDrakeBlade = true;
        togglePlayer.Dead = true;
        Snapshot(true, false, false, true);
        togglePlayer.Dead = false;
        Snapshot(true, false, false, true);
        // Even a stale temporary-skill boolean is not proof the owner still
        // knows the skill. Do not change the native flag when snapshotting.
        var learnedPrepared = togglePlayer.Info.Magics.Where(m => prepared.Contains(m.Spell)).ToArray();
        togglePlayer.Info.Magics.RemoveAll(m => prepared.Contains(m.Spell));
        togglePlayer.CounterAttack = togglePlayer.FlamingSword = true;
        Snapshot(false, false, false, false);
        Check(togglePlayer.TwinDrakeBlade && togglePlayer.CounterAttack && togglePlayer.FlamingSword && togglePlayer.Slaying,
            "Unlearned snapshot mutated native preparation flags");
        Attack(Spell.Slaying);
        Check(Receipt(Spell.Slaying, false) && !togglePlayer.Slaying &&
            packets.OfType<S.MeleeAttackResult>().Single() is { Accepted: true, Spell: Spell.None },
            "Stale unlearned Slaying must clear safely and fall back to plain melee");
        Drain();
        togglePlayer.Info.Magics.AddRange(learnedPrepared);
        togglePlayer.Slaying = true;
        togglePlayer.CounterAttack = togglePlayer.FlamingSword = false;
        var hero = (RecordingHero)RuntimeHelpers.GetUninitializedObject(typeof(RecordingHero));
        hero.Receipts = new();
        hero.Info = new CharacterInfo { Index = 999, Name = "PreparedHero", Level = 60, Class = MirClass.Warrior };
        hero.Owner = togglePlayer;
        hero.Stats = new Stats { [Stat.HP] = 200, [Stat.MP] = 200, [Stat.MinDC] = 10, [Stat.MaxDC] = 10 };
        hero.Info.Mount = new MountInfo(hero);
        hero.Info.Magics.AddRange(learnedPrepared);
        hero.CurrentMap = combatMap;
        hero.CurrentLocation = new Point(4, 4);
        hero.MP = 100;
        bool HeroReceipt(Spell spell, bool active) => hero.Receipts.OfType<S.SpellToggle>()
            .SingleOrDefault() is { } row && row.Spell == spell && row.CanUse == active;
        snapshot.Invoke(hero, null);
        Check(hero.Receipts.Count == 0 && packets.IsEmpty, "Hero emitted new owning player prepared snapshot");
        hero.SpellToggle(Spell.FlamingSword, SpellToggleState.None);
        Check(hero.FlamingSword && HeroReceipt(Spell.FlamingSword, true), "Legacy hero Flame ready Enqueue was removed");
        hero.Receipts.Clear();
        expiry.Invoke(hero, new object[] { hero.FlamingSwordTime });
        Check(!hero.FlamingSword && HeroReceipt(Spell.FlamingSword, false), "Legacy hero Flame expiry Enqueue was removed");
        hero.Receipts.Clear();
        hero.CounterAttack = true;
        expiry.Invoke(hero, new object[] { hero.CounterAttackTime });
        Check(!hero.CounterAttack && hero.Receipts.Count == 0, "New Counter owner receipt leaked to hero");
        hero.Slaying = true;
        hero.Attack(MirDirection.Right, Spell.Slaying, 1);
        Check(!hero.Slaying && HeroReceipt(Spell.Slaying, false), "Legacy hero correlated rejected Slaying Enqueue was removed");
        hero.Receipts.Clear();
        hero.AttackAllowed = true;
        try
        {
            threadRng.Value = new Random(42);
            for (int i = 0; i < 100 && !hero.Slaying; i++)
                hero.Attack(MirDirection.Right, Spell.None);
            Check(hero.Slaying && HeroReceipt(Spell.Slaying, true), "Legacy hero Slaying ready Enqueue was removed");
        }
        finally { threadRng.Value = originalRng; }
        hero.Receipts.Clear();
        // New snapshot and new Twin/Counter transitions must not mirror
        // owner state to spectators. Historic Flame/Slaying notifications
        // retain their original observer path.
        var observer = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
        var observed = new ConcurrentQueue<Packet>();
        typeof(MirConnection).GetField("_sendList", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(observer, observed);
        observer.Stage = GameStage.Game;
        observer.Observers = new();
        con.Observers.Add(observer);
        Snapshot(true, false, false, true);
        Check(observed.IsEmpty, "New support snapshot leaked to observer");
        togglePlayer.CounterAttack = true;
        Expire(togglePlayer.CounterAttackTime);
        Check(Receipt(Spell.CounterAttack, false) && observed.IsEmpty, "Counter expiry leaked to observer");
        Drain();
        togglePlayer.FlamingSword = true;
        Expire(togglePlayer.FlamingSwordTime);
        Check(Receipt(Spell.FlamingSword, false) && observed.OfType<S.SpellToggle>().Single().Spell == Spell.FlamingSword,
            "Existing Flame spectator expiry stopped working");
        Drain();
        con.Observers.Clear();
        combatMap.RemoveObject(togglePlayer);

        // Scale only the new message production and existing byte framing,
        // not a live-world or full 200-player latency benchmark. Every
        // independent native connection is drained; no state may leak.
        var sendSnapshot = snapshot.CreateDelegate<Action<HumanObject>>();
        var expirePrepared = expiry.CreateDelegate<Action<HumanObject, long>>();
        var players = new PlayerObject[200];
        var queues = new ConcurrentQueue<Packet>[players.Length];
        var sendField = typeof(MirConnection).GetField("_sendList", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (int i = 0; i < players.Length; i++)
        {
            var connection = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
            connection.Stage = GameStage.Game;
            connection.Observers = new();
            queues[i] = new ConcurrentQueue<Packet>();
            sendField.SetValue(connection, queues[i]);
            players[i] = new PlayerObject
            {
                Connection = connection,
                Info = new CharacterInfo { Index = 1000 + i, Name = $"PreparedCapacity{i}" },
                FlamingSword = true, CounterAttack = true, FlamingSwordTime = 100, CounterAttackTime = 100
            };
            players[i].Info.Magics.Add(new UserMagic(Spell.FlamingSword));
            players[i].Info.Magics.Add(new UserMagic(Spell.CounterAttack));
            connection.Player = players[i];
        }
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        int packetsSent = 0, bytes = 0;
        for (int i = 0; i < players.Length; i++)
        {
            sendSnapshot(players[i]);
            expirePrepared(players[i], 100);
            var rows = queues[i].OfType<S.SpellToggle>().ToArray();
            Check(rows.Length == 6 && rows.All(r => r.ObjectID == players[i].ObjectID) &&
                rows.Select(r => r.Spell).SequenceEqual(prepared.Concat(new[] { Spell.FlamingSword, Spell.CounterAttack })) &&
                rows.Select(r => r.CanUse).SequenceEqual(new[] { false, true, true, false, false, false }),
                "Independent owner snapshot/expiry fanout invalid");
            while (queues[i].TryDequeue(out var packet))
            {
                packetsSent++;
                bytes += packet.GetPacketBytes().Count();
            }
        }
        var burstMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        start = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int iteration = 0; iteration < 1000; iteration++)
        foreach (var player in players)
            expirePrepared(player, 101);
        var idleMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Check(packetsSent == 1200 && bytes == 12000 && queues.All(q => q.IsEmpty),
            "Prepared fanout incorrect or idle expiration checks produced traffic");
        Console.WriteLine($"PASS: 200 isolated owner queues, {packetsSent} framed receipts ({bytes} bytes) in {burstMs:F2} ms; 200,000 idle checks in {idleMs:F2} ms, zero packets.");
        Console.WriteLine("PASS: native prepared owner C69, accepted empty and target melee, proc/expiry, ordered Slaying and snapshot.");

        return checks;
    }
}
