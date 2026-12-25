// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

internal static class HelmetChecks
{
    public static void Run(Action<bool, string> check)
    {
        var saved = (Packet.IsServer, Settings.CheckVersion, Settings.VersionHashes);
        try
        {
            Packet.IsServer = true;
            byte[] hash = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
            Settings.VersionHashes = new() { hash };
            var hello = new C.ClientVersion { VersionHash = hash, ProtocolVersion = C.ClientVersion.CurrentProtocolVersion };
            var current = hello.GetPacketBytes().ToArray();
            check(current.Length == 26 && BitConverter.ToInt32(current, 4) == hash.Length &&
                  current[8..^2].SequenceEqual(hash) && current[^2..] is [3, 0],
                "Append protocol 3 as a little-endian UInt16 outside the approved hash");

            byte Result(params byte[] suffix)
            {
                var bytes = current[..^2].Concat(suffix).ToArray();
                BitConverter.GetBytes((ushort)bytes.Length).CopyTo(bytes, 0);
                var packet = (C.ClientVersion)Packet.ReceivePacket(bytes, out _);
                return MirConnection.VersionResult(packet);
            }
            foreach (bool compare in new[] { true, false })
            {
                Settings.CheckVersion = compare;
                check(Result(3, 0) == 1, "Accept the current wire version with an approved digest");
                check(Result() == 2 && Result(3) == 2 && Result(3, 0, 0) == 2 && Result(3, 0, 0, 0) == 2,
                    "Reject missing, truncated and oversized protocol fields");
                check(Result(0, 0) == 2 && Result(1, 0) == 2 && Result(2, 0) == 2 && Result(4, 0) == 2 && Result(0, 3) == 2,
                    "Reject reserved, old, newer and byte-swapped wire versions");
                current[8]++;
                check(Result(3, 0) == (compare ? 0 : 1) && Result() == 2,
                    "Keep hash checking independent and report protocol mismatches first");
                current[8]--;
            }

            Packet.IsServer = false;
            var hero = new S.ObjectHero { OwnerName = "Owner", HelmetImage = 123 };
            check(Packet.ReceivePacket(hero.GetPacketBytes().ToArray(), out _) is S.ObjectHero { OwnerName: "Owner", HelmetImage: 0 },
                "Do not extend ObjectHero's inherited payload");
            var world = Envir.Main;
            var map = new Map(world.MapInfoList.Single(m => m.FileName == "0"));
            var viewer = new RecordingSightPlayer { Info = new CharacterInfo(), CurrentMap = map, CurrentLocation = new Point(124, 100) };
            map.Players.Add(viewer);
            UserItem Helmet(string name) => new(world.GetItemInfo(name)) { CurrentDura = 100, UniqueID = 12345 };
            foreach (var job in Enum.GetValues<MirClass>())
            {
                var player = new RecordingSightPlayer
                {
                    Info = new CharacterInfo { Class = job, Level = 50, Name = "Wearer" },
                    Account = new AccountInfo(), Stats = new Stats(), CurrentMap = map, CurrentLocation = new Point(100, 100)
                };
                player.Info.Mount = new MountInfo(player);
                void Wear(UserItem item, ushort expected, bool changed)
                {
                    viewer.Packets.Clear();
                    player.Info.Equipment[(int)EquipmentSlot.Helmet] = item;
                    player.RefreshStats();
                    player.SendPlayerSightTo(viewer);
                    var sight = viewer.Packets.OfType<S.ObjectPlayer>().Single().GetPacketBytes().ToArray();
                    check(BitConverter.ToUInt16(sight, sight.Length - 2) == expected &&
                          Packet.ReceivePacket(sight, out _) is S.ObjectPlayer p && p.HelmetImage == expected,
                        $"{job} entry must report helmet image {expected}");
                    var updates = viewer.Packets.OfType<S.PlayerUpdate>().ToArray();
                    check(updates.Length == (changed ? 1 : 0), $"{job} appearance changes dispatch once at 24 tiles");
                    if (!changed) return;
                    var bytes = updates[0].GetPacketBytes().ToArray();
                    check(bytes.Length == 18 && BitConverter.ToUInt16(bytes, 16) == expected &&
                          Packet.ReceivePacket(bytes, out _) is S.PlayerUpdate u && u.ObjectID == player.ObjectID && u.HelmetImage == expected,
                        "PlayerUpdate appends exactly the visual ID");
                }
                if (job is MirClass.Assassin or MirClass.Archer)
                {
                    Wear(Helmet("BronzeHelmet"), 0, false);
                    continue;
                }
                Wear(Helmet("BronzeHelmet"), 100, true);
                Wear(Helmet("MagicHelmet"), 100, false);
                var swap = Helmet("SpiritHelmet");
                Wear(swap, 110, true);
                swap.CurrentDura = 0;
                Wear(swap, 0, true);
                swap.CurrentDura = 100;
                Wear(swap, 110, true);
                viewer.Packets.Clear();
                player.Report = new Reporting(player);
                player.RemoveItem(MirGridType.Inventory, swap.UniqueID + 1, 6);
                check(viewer.Packets.Count == 0 && player.Info.Equipment[(int)EquipmentSlot.Helmet] == swap,
                    "Refused removal leaves the public appearance alone");
                player.RemoveItem(MirGridType.Inventory, swap.UniqueID, 6);
                check(player.Info.Inventory[6] == swap && viewer.Packets is [S.PlayerUpdate { HelmetImage: 0 }],
                    "Removal returns the item privately and clears the public image once");
                player.SendPlayerSightTo(viewer);
                check(viewer.Packets.Last() is S.ObjectPlayer { HelmetImage: 0 }, "Removal stays cleared on re-entry");
            }
            VerifyHeroSight(map, Helmet, check);

        }
        finally
        {
            (Packet.IsServer, Settings.CheckVersion, Settings.VersionHashes) = saved;
        }
    }

    private static void VerifyHeroSight(Map map, Func<string, UserItem> helmet, Action<bool, string> check)
    {
        // Use the real native enqueue path and inspect its outgoing order without
        // an operating-system listener or background socket receive in this suite.
        var sink = (MirConnection)RuntimeHelpers.GetUninitializedObject(typeof(MirConnection));
        sink.Observers = new();
        var outgoing = new ConcurrentQueue<Packet>();
        typeof(MirConnection).GetField("_sendList", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(sink, outgoing);

        foreach (var job in Enum.GetValues<MirClass>())
        {
            var owner = new RecordingSightPlayer
            {
                Info = new CharacterInfo { Name = "HeroOwner", Class = job, Level = 50 },
                Account = new AccountInfo(), Stats = new Stats(), CurrentMap = map
            };
            owner.Info.Mount = new MountInfo(owner);
            var info = new HeroInfo(new C.NewHero { Name = "HelmetHero", Class = job })
            {
                Level = 50
            };
            var equipped = helmet("BronzeHelmet");
            var hero = new HeroObject(info, owner) { CurrentMap = map, CurrentLocation = new Point(100, 100) };
            info.Equipment[(int)EquipmentSlot.Helmet] = equipped;
            hero.RefreshStats();
            var expected = job is MirClass.Warrior or MirClass.Wizard or MirClass.Taoist ? (ushort)100 : (ushort)0;
            var sight = (S.ObjectHero)hero.GetInfo();
            check(sight.HelmetImage == expected, $"{job} computes the public hero helmet for its exact gear");
            sink.Enqueue(sight);
            check(outgoing.TryDequeue(out var first) && ReferenceEquals(first, sight) &&
                  Packet.ReceivePacket(first.GetPacketBytes().ToArray(), out _) is S.ObjectHero
                      { OwnerName: "HeroOwner", HelmetImage: 0 },
                "Hero sight queues first and keeps the unchanged OwnerName tail");
            if (expected != 0)
            {
                check(outgoing.TryDequeue(out var second) &&
                      Packet.ReceivePacket(second.GetPacketBytes().ToArray(), out _) is S.PlayerUpdate update &&
                      update.ObjectID == sight.ObjectID && update.HelmetImage == expected &&
                      update.Light == sight.Light && update.Weapon == sight.Weapon &&
                      update.WeaponEffect == sight.WeaponEffect && update.Armour == sight.Armour &&
                      update.WingEffect == sight.WingEffect,
                    "Existing S56 immediately follows legacy S25 with only the same hero's public appearance");
            }
            check(outgoing.IsEmpty, "No duplicate or unsupported hero appearance packet");
            equipped.CurrentDura = 0;
            hero.RefreshStats();
            check(((S.ObjectHero)hero.GetInfo()).HelmetImage == 0, "Broken hero helmet stays hidden on fresh sight");
        }
        var ordinary = new S.ObjectPlayer { HelmetImage = 100 };
        sink.Enqueue(ordinary);
        check(outgoing.TryDequeue(out var playerSight) && ReferenceEquals(playerSight, ordinary) && outgoing.IsEmpty,
            "Ordinary player sight still queues just its existing S24");
    }

}
