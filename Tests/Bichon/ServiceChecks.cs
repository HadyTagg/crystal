// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json;
using Server;
using Server.Library.MirDatabase;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using S = ServerPackets;

internal static class ServiceChecks
{
    public static void Run(string jev, string fixes, Action<bool, string> check)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(fixes, "world-scripts.json")));
        var world = Envir.Main;
        foreach (var id in new[] { 162, 205, 218, 121, 202 })
        {
            var info = world.NPCInfoList.Single(n => n.Index == id);
            var name = info.FileName.Replace('\\', '/') + ".txt";
            var resource = manifest.RootElement.GetProperty(name).GetProperty("resource").GetString();
            var source = File.ReadAllBytes(Path.Combine(jev, "Envir", "NPCs", name));
            var repaired = File.ReadAllBytes(Path.Combine(fixes, "NPCs", resource));
            var path = Path.Combine(Settings.NPCPath, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, source);
            var map = new Map(world.MapInfoList.Single(m => m.Index == info.MapIndex));
            var npc = new NPCObject(info) { CurrentMap = map };
            map.NPCs.Add(npc);
            var script = NPCScript.Get(npc.ScriptID);
            script.LoadInfo();
            var pages = script.NPCPages.ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);
            NPCSegment Page(string key) => pages[$"[@{key}]"].SegmentList.Single();
            var player = new RecordingSightPlayer {
                Info = new CharacterInfo { Name = "Visitor" }, Account = new AccountInfo(),
                CurrentMap = map, CurrentLocation = info.Location
            };
            void Call(string key) => player.CallNPC(npc.ObjectID, $"[@{key}]");

            Call("main");
            if (id == 121)
            {
                Call("next2");
                check(Page("next2").ActList.Count == 0 && player.NPCPage == pages["[@next2]"],
                    "Examining the Tree Path socket takes no item and grants no reward");
                Call("next");
                check(player.NPCPage == pages["[@next]"] && Page("next").ActList.Count == 0,
                    "Preview the passage before moving");
                var move = Page("move1").ActList.Single();
                check(move.Type == ActionType.Move && move.Params.SequenceEqual(new[] { "hell301s", "272", "275" }),
                    "Keep Jev's one-way Lunar entrance");
                var landing = world.MapInfoList.Single(m => m.Index == 135 && m.FileName == "Hell301s");
                File.Copy(Path.Combine(jev, "Maps", "Hell301S.map"), Path.Combine(Settings.MapPath, landing.FileName + ".map"), true);
                var lunar = new Map(landing);
                check(lunar.Load() && lunar.ValidPoint(272, 275) && lunar.ValidPoint(271, 275), "Walkable Lunar landing");
            }
            else if (id == 202)
            {
                Call("sell");
                check(player.Packets.OfType<S.NPCSell>().Any() && script.Types.SequenceEqual(new[] { ItemType.Nothing })
                    && script.SellItems.SetEquals(new[] { "TimeStonePiece" }), "OddOldMan offers a restricted sale");
                var piece = world.GetItemInfo("TimeStonePiece");
                check(piece.Index == 849 && piece.Type == ItemType.Nothing && piece.Price == 25000
                    && !piece.Bind.HasFlag(BindMode.DontSell), "TimeStonePiece uses the stock resale rules");
                var other = new ItemInfo { Index = 99999, Name = "Other", Price = 25000, Type = piece.Type };
                check(script.AcceptsSale(piece) && !script.AcceptsSale(other),
                    "Check the exact item in addition to the Jev type");
                player.Info.Inventory[6] = new UserItem(other) { UniqueID = 100 };
                player.Info.Inventory[7] = new UserItem(piece) { UniqueID = 101 };
                player.SellItem(100, 1);
                check(player.Info.Inventory[6] != null && player.Account.Gold == 0
                    && !player.Packets.OfType<S.SellItem>().Last().Success, "Refuse another item of the same type");
                player.Account.Gold = uint.MaxValue;
                player.SellItem(101, 1);
                check(player.Info.Inventory[7] != null && player.Account.Gold == uint.MaxValue
                    && !player.Packets.OfType<S.SellItem>().Last().Success, "Refuse a sale when the wallet is full");
                player.Account.Gold = 0;
                player.SellItem(101, 1);
                check(player.Info.Inventory[7] == null && player.Account.Gold == 12500
                    && player.Packets.OfType<S.SellItem>().Last().Success, "Sell one eligible piece at half price");
                player.SellItem(101, 1);
                check(player.Account.Gold == 12500 && !player.Packets.OfType<S.SellItem>().Last().Success,
                    "A stale item ID cannot pay twice");
            }
            else
            {
                Call("rent");
                check(player.NPCSpeech.Any(line => line.Contains(Settings.BuyGTGold.ToString())),
                    $"Show the configured guild rent at {name}");
                Call("agitreg");
                check(!player.NPCSuccess[Page("agitreg")] && Page("agitreg").ActList.Single().Type == ActionType.BuyGT,
                    $"Refuse unguilded rental at {name}");
                Call("main");
                Call("move");
                Call("agitmove");
                check(player.CurrentMap == map && Page("agitmove").ActList.Single().Type == ActionType.TeleportGT
                    && player.Packets.OfType<S.Chat>().Any(), $"Refuse unguilded travel at {name}");
                Call("main");
                Call("trade");
                Call("agittrade");
                Call("GuildTerritory");
                check(player.Packets.OfType<S.GuildTerritoryPage>().Count() == 1, $"Show live listings at {name}");

                var guild = new GuildObject(new GuildInfo(player, "Renters") { GuildIndex = id, NeedSave = false });
                player.MyGuild = guild;
                player.MyGuildRank = new GuildRank { Index = 1 };
                var court = new GTMap { Index = id, Owner = "None" };
                world.GTMapList.Insert(0, court);
                uint fee = (uint)Settings.BuyGTGold;
                guild.Gold = 2 * fee;
                void Rent()
                {
                    Call("main");
                    Call("rent");
                    Call("agitreg");
                }
                Rent();
                check(!guild.NeedSave && !guild.HasGT && guild.Gold == 2 * fee, $"Reject a non-leader at {name}");
                player.MyGuildRank = guild.Ranks[0];
                Rent();
                check(guild.NeedSave && guild.HasGT && guild.Gold == fee && court.Owner == guild.Name
                    && guild.GTIndex == court.Index && guild.GTKey == court.Key, $"Rent at {name}");
                Rent();
                check(guild.Gold == fee && player.Packets.OfType<S.GuildStorageGoldChange>().Count() == 1,
                    $"Do not charge twice for an existing territory at {name}");
                world.GTMapList.Remove(court);
                world.Guilds.Remove(guild);
            }

            check(File.ReadAllBytes(path).SequenceEqual(source), $"Keep disk bytes for {name}");
            File.WriteAllBytes(path, repaired);
            script.LoadInfo();
            check(script.NPCPages.Count == pages.Count, $"Reload installed repair for {name}");
            if (id == 202)
            {
                File.WriteAllText(path, "[@MAIN]\n#SAY\nCustom\n[SellItems]\n");
                script.LoadInfo();
                check(!script.AcceptsSale(world.GetItemInfo("TimeStonePiece")), "An explicit empty sale list accepts nothing");
            }
            File.WriteAllText(path, "[@MAIN]\n#SAY\nCustom");
            script.LoadInfo();
            check(script.NPCPages.Single().SegmentList.Single().Say.SequenceEqual(new[] { "Custom" })
                && script.SellItems == null, $"Preserve operator override and clear stale filters at {name}");
        }
    }
}
