// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

var cwd = Directory.GetCurrentDirectory();
var temp = Directory.CreateTempSubdirectory("crystal-attributes-");
Directory.SetCurrentDirectory(temp.FullName);
AppDomain.CurrentDomain.ProcessExit += (_, _) => { Directory.SetCurrentDirectory(cwd); temp.Delete(true); };
int checks = 0;
void Check(bool ok, string label)
{
    if (!ok) throw new InvalidOperationException(label);
    checks++;
}
var flags = BindingFlags.Instance | BindingFlags.NonPublic;
var readyField = typeof(PlayerObject).GetField("_effectiveAttributesReady", flags)!;
var sendField = typeof(MirConnection).GetField("_sendList", flags)!;
var countsField = typeof(MirConnection).GetField("_queuedSendPackets", flags)!;
Envir.Main.BuffInfoList = BuffInfo.Load();

(MirConnection Connection, PlayerObject Player, ConcurrentQueue<Packet> Queue) Fixture(bool supported)
{
    var conn = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
    conn.Observers = new List<MirConnection>();
    var queue = new ConcurrentQueue<Packet>();
    sendField.SetValue(conn, queue);
    conn.Stage = GameStage.Login;
    var player = new PlayerObject
    {
        Info = new CharacterInfo { Class = MirClass.Warrior, Level = 50, Name = "Disposable" },
        Account = new AccountInfo(), Stats = new Stats(), Connection = conn
    };
    player.Info.AccountInfo = player.Account;
    player.Info.Mount = new MountInfo(player);
    player.RefreshStats(); // Load: no character identity advertised yet.
    conn.Player = player;
    conn.Stage = GameStage.Game;
    readyField.SetValue(player, supported);
    player.PublishEffectiveAttributes();
    return (conn, player, queue);
}
S.EffectiveAttributes Drain((MirConnection Connection, PlayerObject Player, ConcurrentQueue<Packet> Queue) f)
{
    S.EffectiveAttributes last = null;
    while (f.Queue.TryDequeue(out var packet))
    {
        if (packet is EffectiveAttributesFlush marker)
        {
            Check(ReferenceEquals(marker.Owner, f.Player), "Owner binding");
            var current = marker.Publisher.Take();
            if (current != null)
            {
                Check(last == null, "At most one snapshot per flush");
                last = current;
            }
        }
    }
    countsField.SetValue(f.Connection, 0);
    return last;
}
int V(S.EffectiveAttributes p, Stat stat) => p.Values.FirstOrDefault(x => x.Key == stat).Value;
Buff Effect(BuffType type, Stats stats) => new(type) { Stats = stats, Values = Array.Empty<int>() };
void Exact(PlayerObject player, S.EffectiveAttributes packet, string label)
{
    Check(packet != null && packet.ObjectID == player.ObjectID && packet.Values.SequenceEqual(player.Stats.Values), label);
    Check(!packet.Observable, "Only owner may receive stats");
    Packet.IsServer = false;
    var bytes = packet.GetPacketBytes().ToArray();
    Check(BitConverter.ToInt16(bytes, 2) == 281 && bytes.Length == 10 + packet.Values.Length * 5,
        "Stable exact signed sparse wire shape");
    var parsed = (S.EffectiveAttributes)Packet.ReceivePacket(bytes, out var remainder);
    Check(remainder.Length == 0 && parsed.ObjectID == packet.ObjectID && parsed.Values.SequenceEqual(packet.Values), "Native packet round-trip");
}
{
    var old = Fixture(false);
    Check(Drain(old) == null, "Unentered/baseline fixture receives no stats");
    var f = Fixture(true);
    var player = f.Player;
    var initial = Drain(f);
    Exact(player, initial, "Initial owner attributes");
    int hp = V(initial, Stat.HP), dc = V(initial, Stat.MaxDC), accuracy = V(initial, Stat.Accuracy);
    player.RefreshStats();
    Check(Drain(f) == null, "Identical refresh sends no packet");
    player.PublishEffectiveAttributes();
    Check(Drain(f) == null, "Repeated unchanged initial request emits no duplicate");

    var boost = Effect(BuffType.Impact, new Stats { [Stat.MaxDC] = 12, [Stat.HPRatePercent] = 20, [Stat.BagWeight] = 50 });
    player.Buffs.Add(boost);
    player.RefreshStats();
    var buffed = Drain(f);
    Exact(player, buffed, "Applied active buff");
    Check(V(buffed, Stat.HP) == hp + hp * 20 / 100 && V(buffed, Stat.MaxDC) == dc + 12
        && V(buffed, Stat.BagWeight) == V(initial, Stat.BagWeight) + 50, "Final combined rates and capacities");
    var curse = Effect(BuffType.Blindness, new Stats { [Stat.Accuracy] = -3, [Stat.MaxDC] = -1000 });
    player.Buffs.Add(curse);
    player.RefreshStats();
    var debuffed = Drain(f);
    Exact(player, debuffed, "Debuff applied and capped");
    Check(V(debuffed, Stat.Accuracy) == accuracy - 3 && V(debuffed, Stat.MaxDC) == 0 &&
        V(debuffed, Stat.MinDC) == 0, "Real negative and caps, not uncapped guesses");
    curse.Paused = true;
    player.RefreshStats();
    Exact(player, Drain(f), "Paused debuff removed from final");
    curse.Paused = false;
    player.RefreshStats();
    Exact(player, Drain(f), "Resumed debuff restored");
    // Use the native expiration path, not a synthetic direct removal.
    curse.ExpireTime = boost.ExpireTime = 0;
    curse.NextTime = boost.NextTime = 0;
    typeof(HumanObject).GetMethod("ProcessBuffs", flags)!.Invoke(player, null);
    var expired = Drain(f);
    Exact(player, expired, "Expired/removed buffs");
    Check(expired.Values.SequenceEqual(initial.Values), "Expired restores original totals");

    var gear = new UserItem(new ItemInfo { Type = ItemType.Bracelet, Name = "TestBracelet", Durability = 100,
        Stats = new Stats { [Stat.MaxDC] = 5, [Stat.HP] = 20 } }) { CurrentDura = 100 };
    player.Info.Equipment[(int)EquipmentSlot.BraceletL] = gear;
    player.RefreshStats();
    var equipped = Drain(f);
    Exact(player, equipped, "Live equipment stats");
    Check(V(equipped, Stat.MaxDC) == dc + 5 && V(equipped, Stat.HP) == hp + 20, "Equipment changes totals");
    gear.CurrentDura = 0;
    player.RefreshStats();
    var broken = Drain(f);
    Exact(player, broken, "Broken gear");
    Check(broken.Values.SequenceEqual(initial.Values), "Broken gear contributes no stats");
    player.Info.Equipment[(int)EquipmentSlot.BraceletL] = null;

    // Passive skills and genuine paired set bonus are part of the same
    // native calculation; neither is inferable by adding visible gear.
    var fencing = new UserMagic(Spell.Fencing) { Level = 2 };
    player.Info.Magics.Add(fencing);
    player.RefreshStats();
    var skilled = Drain(f);
    Exact(player, skilled, "Passive skill rank");
    Check(V(skilled, Stat.Accuracy) == accuracy + 6, "Native Fencing rank 2");
    var bracelet = new UserItem(new ItemInfo { Type = ItemType.Bracelet, Name = "SmashBracelet", Set = ItemSet.Smash });
    var ring = new UserItem(new ItemInfo { Type = ItemType.Ring, Name = "SmashRing", Set = ItemSet.Smash });
    player.Info.Equipment[(int)EquipmentSlot.BraceletL] = bracelet;
    player.Info.Equipment[(int)EquipmentSlot.RingL] = ring;
    player.RefreshStats();
    var set = Drain(f);
    Exact(player, set, "Native two-item set bonus");
    Check(V(set, Stat.AttackSpeed) == V(skilled, Stat.AttackSpeed) + 2, "Smash pair grants native speed bonus");
    player.Info.Equipment[(int)EquipmentSlot.BraceletL] = null;
    player.Info.Equipment[(int)EquipmentSlot.RingL] = null;
    player.Info.Magics.Remove(fencing);

    player.Level++;
    player.RefreshStats();
    Exact(player, Drain(f), "Level growth");
    // Repeated changes before a single send pass produce only latest state.
    player.Buffs.Add(boost);
    player.RefreshStats();
    player.Buffs.Add(curse);
    player.RefreshStats();
    Check(f.Queue.Count(p => p is EffectiveAttributesFlush) == 1, "Only one queued marker");
    var latest = Drain(f);
    Exact(player, latest, "Coalesced latest state");
    player.Buffs.Remove(boost);
    player.RefreshStats();
    player.Buffs.Add(boost);
    player.RefreshStats();
    Check(Drain(f) == null, "Reverted before send emits no redundant frame");

    var other = Fixture(true);
    var otherSnapshot = Drain(other);
    Check(otherSnapshot.ObjectID != latest.ObjectID &&
        otherSnapshot.Values.SequenceEqual(initial.Values), "No other player's attributes leaked");
    Check(initial.Values.SequenceEqual(expired.Values), "Queued snapshots immutable across refreshes");
    // Simulate the native Select -> new PlayerObject -> Game lifecycle on
    // the same same connection, so the per-character publisher is new.
    f.Connection.Stage = GameStage.Select;
    f.Connection.Player = null;
    player.RefreshStats();
    Check(Drain(f) == null, "Departed character cannot publish");
    var next = new PlayerObject { Info = new CharacterInfo { Class = MirClass.Warrior, Level = 20, Name = "Second" },
        Account = new AccountInfo(), Stats = new Stats(), Connection = f.Connection };
    next.Info.Mount = new MountInfo(next);
    next.RefreshStats();
    f.Connection.Player = next; f.Connection.Stage = GameStage.Game;
    readyField.SetValue(next, true); next.PublishEffectiveAttributes();
    var nextFixture = (f.Connection, next, f.Queue);
    var relog = Drain(nextFixture);
    Exact(next, relog, "Fresh character on same connection sends new initial");
    Check(relog.ObjectID != initial.ObjectID, "No departed identity reused");
}
// Skill is a non-stacking binary equipment mode. Its infinite client buff
// advertises x3 but must never be added again as +3, including stale markers.
{
    var f = Fixture(true);
    var player = f.Player;
    var initialSkill = Drain(f);
    Exact(player, initialSkill, "Initial skill multiplier");
    Check(V(initialSkill, Stat.SkillGainMultiplier) == 1, "Normal skill gain x1");
    var random = (ThreadLocal<Random>)typeof(RandomProvider).GetField("RandomWrapper",
        BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
    var originalRandom = random.Value;
    var magic = new UserMagic(Spell.Fencing) { Info = new MagicInfo { Spell = Spell.Fencing,
        Name = "Disposable skill", Level1 = 1, Need1 = ushort.MaxValue } };
    void NativeGrant(int expectedRate, int seed, string label)
    {
        int roll = new Random(seed).Next(3) + 1;
        random.Value = new Random(seed);
        magic.Experience = 0;
        player.LevelMagic(magic);
        ushort expected = (ushort)Math.Min(byte.MaxValue, roll * expectedRate);
        var receipt = f.Queue.OfType<S.MagicLeveled>().Single();
        Check(magic.Experience == expected && receipt.Experience == expected && receipt.Level == 0,
            label + " exact skill XP and native owner receipt");
        Check(Drain(f) == null, "Skill training without rank change does not invent a stat update");
    }
    void RefreshRate(int expected, string label)
    {
        int previous = player.Stats[Stat.SkillGainMultiplier];
        player.RefreshStats();
        Check(player.Stats[Stat.SkillGainMultiplier] == expected, label + " effective total");
        var packet = Drain(f);
        if (previous != expected)
        {
            Exact(player, packet, label + " owner attributes");
            Check(V(packet, Stat.SkillGainMultiplier) == expected, label + " exact wire value");
        }
        else Check(packet == null, label + " no duplicate stat frame");
    }
    try
    {
        int seed = Enumerable.Range(0, 100).First(n => new Random(n).Next(3) == 2);
        NativeGrant(1, seed, "Base skill gain");
        var skillRing = new UserItem(new ItemInfo { Type = ItemType.Ring, Name = "Skill fixture ring",
            Unique = SpecialItemMode.Skill, Durability = 100 }) { CurrentDura = 100 };
        player.Info.Equipment[(int)EquipmentSlot.RingL] = skillRing;
        RefreshRate(3, "Usable equipment grants x3 before buff processing");
        NativeGrant(3, seed, "Equipment skill gain x3");
        typeof(HumanObject).GetMethod("ProcessBuffs", flags)!.Invoke(player, null);
        var marker = f.Queue.OfType<S.AddBuff>().Single(x => x.Buff.Type == BuffType.Skill);
        Check(marker.Buff.Infinite && marker.Buff.Stats[Stat.SkillGainMultiplier] == 3,
            "Native infinite Skill indicator advertises x3");
        Check(Drain(f) == null, "Indicator does not publish a false additive stat");
        RefreshRate(3, "Refreshing with active indicator does not double apply");
        NativeGrant(3, seed, "Indicator and equipment remain x3");

        var socket = new UserItem(new ItemInfo { Type = ItemType.Gem, Name = "Skill fixture socket",
            Unique = SpecialItemMode.Skill, Durability = 100 }) { CurrentDura = 100 };
        var holder = new UserItem(new ItemInfo { Type = ItemType.Ring, Name = "Fixture holder", Slots = 1,
            Durability = 100 }) { CurrentDura = 100 };
        holder.Slots[0] = socket;
        player.Info.Equipment[(int)EquipmentSlot.RingR] = holder;
        RefreshRate(3, "Equipment plus socket share one special mode");
        player.Info.Equipment[(int)EquipmentSlot.RingL] = null;
        RefreshRate(3, "Socket-only skill mode x3");
        NativeGrant(3, seed, "Socket-only actual x3");
        socket.CurrentDura = 0;
        RefreshRate(1, "Broken socket immediately loses bonus despite stale indicator");
        NativeGrant(1, seed, "Broken socket restores base XP");
        var indicator = player.Buffs.Single(b => b.Type == BuffType.Skill);
        indicator.NextTime = 0;
        typeof(HumanObject).GetMethod("ProcessBuffs", flags)!.Invoke(player, null);
        Check(f.Queue.OfType<S.RemoveBuff>().Any(x => x.Type == BuffType.Skill) && !player.HasBuff(BuffType.Skill),
            "Native buff tick retires stale equipment marker");
        Check(Drain(f) == null, "Marker retirement does not change already correct stat");

        socket.CurrentDura = 100;
        RefreshRate(3, "Repaired socket re-enables skill mode");
        holder.CurrentDura = 0;
        RefreshRate(1, "Broken holder excludes socket mode");
        holder.CurrentDura = 100;
        player.Info.Equipment[(int)EquipmentSlot.RingL] = skillRing;
        RefreshRate(3, "Repaired holder and ring still one mode");
        // The two independent additive sources must survive slot order.
        skillRing.Info.Stats[Stat.SkillGainMultiplier] = 1;
        var guild = new GuildObject(new GuildInfo(player, "Disposable skill guild"));
        guild.BuffList.Add(new GuildBuff { Active = true, Info = new GuildBuffInfo {
            Stats = new Stats { [Stat.SkillGainMultiplier] = 1 } } });
        player.MyGuild = guild;
        RefreshRate(5, "Equipment x3 plus independent item and guild modifiers");
        NativeGrant(5, seed, "Combined legitimate actual gain");
        player.Info.Equipment[(int)EquipmentSlot.RingR] = skillRing;
        player.Info.Equipment[(int)EquipmentSlot.RingL] = holder;
        RefreshRate(5, "Changing slot order preserves independent stats");
        skillRing.CurrentDura = 0;
        RefreshRate(4, "Broken special item drops its independent stat; socket remains");
        player.Info.Equipment[(int)EquipmentSlot.RingL] = null;
        RefreshRate(2, "Removing last special mode preserves guild modifier");
        player.Info.Equipment[(int)EquipmentSlot.RingR] = null;
        RefreshRate(2, "Removing broken gear does not alter independent guild modifier");
        player.MyGuild = null;
        Envir.Main.Guilds.Remove(guild);
        RefreshRate(1, "No equipment or guild bonus restores baseline");
        // High combined rate used to wrap the byte grant. Cap the effective
        // stat to its protocol limit and the actual byte grant before conversion.
        skillRing.CurrentDura = 100;
        skillRing.Info.Stats[Stat.SkillGainMultiplier] = 250;
        player.Info.Equipment[(int)EquipmentSlot.RingL] = skillRing;
        RefreshRate(253, "Large legitimate combined multiplier");
        NativeGrant(253, seed, "High combined rate saturates instead of wrapping");
        skillRing.Info.Stats[Stat.SkillGainMultiplier] = 1000;
        RefreshRate(255, "Effective multiplier cap matches native grant limit");
        NativeGrant(255, seed, "Capped high rate");
        skillRing.Info.Stats[Stat.SkillGainMultiplier] = -1000;
        RefreshRate(0, "Negative custom combined rate cannot wrap to positive");
        NativeGrant(0, seed, "Zero effective gain");
        player.Info.Equipment[(int)EquipmentSlot.RingL] = null;
        RefreshRate(1, "Final unequip restores x1");
    }
    finally { random.Value = originalRandom; }
}

Packet.IsServer = true;
var version = new C.ClientVersion { VersionHash = new byte[] { 1, 2, 3 }, ProtocolVersion = C.ClientVersion.CurrentProtocolVersion };
var bytesVersion = version.GetPacketBytes().ToArray();
Check(C.ClientVersion.CurrentProtocolVersion == 3 && bytesVersion[^2..].SequenceEqual(new byte[] { 3, 0 }), "Mandatory version 3 wire suffix");
var checkVersion = Settings.CheckVersion;
Settings.CheckVersion = false;
Check(MirConnection.VersionResult(version) == 1, "Protocol 3 accepted");
foreach (ushort old in new ushort[] { 0, 1, 2, 4, 65535 })
{
    version.ProtocolVersion = old;
    Check(MirConnection.VersionResult(version) == 2, "Reject outdated/incompatible protocol before game even with digest disabled");
}
Settings.CheckVersion = checkVersion;
Console.WriteLine($"PASS: {checks} authoritative attributes checks.");

if (!args.Contains("--benchmark")) return;

foreach (int count in new[] { 100, 200 })
foreach (bool burst in new[] { false, true })
{
    (double ms, long bytes, long allocations, int packets) Run(bool enabled)
    {
        var fixtures = Enumerable.Range(0, count).Select(_ => Fixture(enabled)).ToArray();
        var buffs = fixtures.Select(_ => Effect(BuffType.Impact, new Stats { [Stat.MaxDC] = 10, [Stat.HPRatePercent] = 20 })).ToArray();
        foreach (var f in fixtures) Drain(f);
        // Warm the same native refresh path before measuring the 120 simulated
        // one-second rounds (or 5 refreshes per round under a buff burst).
        for (int i = 0; i < count; i++) fixtures[i].Player.RefreshStats();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var cpu = Process.GetCurrentProcess();
        var beforeCpu = cpu.TotalProcessorTime;
        long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        long bytes = 0;
        int packets = 0;
        for (int round = 0; round < 120; round++)
        {
            for (int i = 0; i < count; i++)
            {
                var f = fixtures[i];
                var buff = buffs[i];
                if (!burst)
                {
                    // Normal: each player refreshes once per simulated second;
                    // one buff change every 12 seconds, staggered across players.
                    if ((round + i) % 12 == 0)
                    {
                        if (!f.Player.Buffs.Remove(buff)) f.Player.Buffs.Add(buff);
                    }
                    f.Player.RefreshStats();
                }
                else
                {
                    // Five different stat states before a normal send pass.
                    if (!f.Player.Buffs.Contains(buff)) f.Player.Buffs.Add(buff);
                    for (int change = 1; change <= 5; change++)
                    {
                        buff.Stats[Stat.MaxDC] = round * 5 + change;
                        f.Player.RefreshStats();
                    }
                }
                while (f.Queue.TryDequeue(out var packet))
                    if (packet is EffectiveAttributesFlush marker && marker.Publisher.Take() is { } update)
                    {
                        bytes += update.GetPacketBytes().ToArray().Length;
                        packets++;
                    }
                countsField.SetValue(f.Connection, 0);
            }
        }
        return ((cpu.TotalProcessorTime - beforeCpu).TotalMilliseconds, bytes,
            GC.GetAllocatedBytesForCurrentThread() - beforeAlloc, packets);
    }
    // Warm both modes, then take independent medians (alternate order).
    Run(false); Run(true);
    var oldRuns = new List<(double ms, long bytes, long allocations, int packets)>();
    var newRuns = new List<(double ms, long bytes, long allocations, int packets)>();
    for (int repeat = 0; repeat < 5; repeat++)
    {
        if (repeat % 2 == 0) { oldRuns.Add(Run(false)); newRuns.Add(Run(true)); }
        else { newRuns.Add(Run(true)); oldRuns.Add(Run(false)); }
    }
    var a = oldRuns.OrderBy(x => x.ms).ElementAt(2);
    var b = newRuns.OrderBy(x => x.ms).ElementAt(2);
    Console.WriteLine($"{count} players {(burst ? "burst" : "normal")}: simulated 120s, native RefreshStats baseline no-publisher CPU={a.ms:F0}ms alloc={a.allocations}B packets={a.packets} bytes={a.bytes}; protocol-3 CPU={b.ms:F0}ms alloc={b.allocations}B packets={b.packets} bytes={b.bytes}; rate {b.bytes / 120.0:F1}B/s across all players");
}
