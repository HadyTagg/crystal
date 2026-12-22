// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using System.Net;
using System.Net.Sockets;
using Server;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirNetwork;
using Server.MirObjects;
using S = ServerPackets;

internal static class QuestChecks
{
    private static readonly (int id, int give, int finish)[] Routes =
    {
        (22, 37, 37), (23, 37, 37), (24, 37, 69), (25, 69, 37), (26, 37, 37), (27, 37, 52),
        (35, 52, 130), (36, 130, 130), (37, 130, 52),
        (51, 37, 55), (52, 55, 55), (53, 55, 37),
        (155, 46, 41), (156, 33, 31), (157, 31, 50)
    };

    internal static void Run(string jev, Action<bool, string> check)
    {
        var pristine = Path.Combine(jev, "Server.MirDB");
        File.Copy(pristine, "Server.MirDB", true);
        foreach (var dir in new[] { "NPCs", "Quests", "SystemScripts" })
        {
            var source = Path.Combine(jev, "Envir", dir);
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(Settings.EnvirPath, dir, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(file, destination, true);
            }
        }

        var world = Envir.Main;
        check(world.LoadDB(), "Load the quest repairs on the actual stock database");
        check(world.QuestInfoList.Count == 157 && world.QuestIndex == 312, "Three new reserved records; preserve allocation");
        check(world.GetQuestInfo(154).FileName == "999" && world.GetQuestInfo(154).Description.Count == 0
            && world.GetQuestInfo(154).CreditReward == 0, "Leave legacy Emperor quest unchanged");
        var antidote = world.GetQuestInfo(26);
        check(antidote.FileName.EndsWith("/4") && antidote.ItemTasks.Single().Item.Name == "PoisonSack"
            && antidote.ItemTasks.Single().Count == 10
            && antidote.FixedRewards.Single().Item.Name == "StrongLeatherBelt"
            && antidote.ExpReward == 500 && antidote.GoldReward == 125, "Load exact recovered antidote requirements and rewards");
        var errands = world.GetQuestInfo(27);
        check(errands.FileName.EndsWith("/5") && errands.Description.Count > 0
            && errands.ExpReward == 1104 && errands.GoldReward == 1200, "Load original Errands text and rewards");

        check(world.GetQuestInfo(35).TaskDescription.Any(line => line.Contains("{Nicole/LimeGreen}")),
            "Serpent Valley route names its real innkeeper in the task text");

        var npcs = new Dictionary<int, NPCObject>();
        var maps = new Dictionary<int, Map>();
        foreach (int id in Routes.SelectMany(r => new[] { r.give, r.finish }).Distinct())
        {
            var info = world.NPCInfoList.Single(n => n.Index == id);
            if (!maps.TryGetValue(info.MapIndex, out var map))
                maps[info.MapIndex] = map = new Map(world.MapInfoList.Single(m => m.Index == info.MapIndex));
            var npc = new NPCObject(info) { CurrentMap = map };
            map.NPCs.Add(npc);
            npcs[id] = npc;
        }
        world.DefaultNPC = NPCScript.GetOrAdd(9999999, "00Default", NPCScriptType.AutoPlayer);
        foreach (var (id, give, finish) in Routes)
        {
            var def = world.GetQuestInfo(id);
            check(def.NpcIndex == npcs[give].ObjectID && def.FinishNpcIndex == npcs[finish].ObjectID,
                $"Quest {id} gets exact offer and finish through real NPC script parser");
            foreach (var npc in new[] { npcs[give], npcs[finish] })
            {
                check(((S.ObjectNPC)npc.GetInfo()).QuestIDs.Count(i => i == id) == 1,
                    $"Quest {id} is advertised exactly once by {npc.Name}");
                NPCScript.Get(npc.ScriptID).LoadInfo();
            }
        }
        check(!((S.ObjectNPC)npcs[50].GetInfo()).QuestIDs.Contains(156), "Anne cannot offer dormant placeholder 156");
        check(NPCScript.Get(npcs[46].ScriptID).NPCPages.Any(p => p.Key.Equals(NPCScript.BuySellKey, StringComparison.OrdinalIgnoreCase)),
            "The blacksmith's real merchant page is unaffected");
        var history = new CharacterInfo {
            Index = 88, Name = "Ledger", Level = 16, Class = MirClass.Warrior, CreationIP = "127.0.0.1"
        };

        // Real local socket-backed world connection. Never touches a shared/live server.
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        using var socket = listener.AcceptTcpClient();
        listener.Stop();
        var player = new RecordingSightPlayer {
            Info = history, Connection = new MirConnection(8675309, socket), Account = new AccountInfo(),
            MaxExperience = long.MaxValue, Stats = new Stats { [Stat.BagWeight] = 60000 }
        };
        player.Report = new Reporting(player);

        void Visit(int id, bool close = true)
        {
            var npc = npcs[id];
            player.CurrentMap = npc.CurrentMap;
            player.CurrentLocation = close ? npc.CurrentLocation : new Point(npc.CurrentLocation.X + Globals.DataRange + 1, npc.CurrentLocation.Y);
            npc.CheckVisible(player, true);
            if (close) player.CallNPC(npc.ObjectID, NPCScript.MainKey);
        }
        bool Active(int id) => player.CurrentQuests.Any(q => q.Index == id);
        int AccountItems() => player.Info.Inventory.Where(x => x != null).Sum(x => x.Count);

        Visit(37);
        player.AcceptQuest(26);
        check(!Active(26), "Refuse Antidote before native prerequisite completion");
        player.Info.Level = 5;
        player.AcceptQuest(22);
        check(!Active(22), "Refuse Forest Yeti quest below stock level");
        player.Info.Level = 16;
        Visit(37, false);
        player.AcceptQuest(22);
        check(!Active(22), "Refuse a distant giver");

        CharacterInfo RoundTrip(CharacterInfo data)
        {
            data.MaximumHeroCount = 0;
            data.Heroes = Array.Empty<HeroInfo>();
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            data.Save(writer);
            writer.Flush();
            buffer.Position = 0;
            using var reader = new BinaryReader(buffer);
            return new CharacterInfo(reader, Envir.Version, Envir.CustomVersion);
        }

        foreach (var (id, give, finish) in Routes)
        {
            var def = world.GetQuestInfo(id);
            var beforeGold = player.Account.Gold;
            var beforeCredit = player.Account.Credit;
            var beforeXP = player.Experience;
            var beforeItems = AccountItems();
            Visit(give);
            player.AcceptQuest(id);
            check(Active(id) && player.Packets.OfType<S.ChangeQuest>().Last().Quest.Id == id,
                $"Quest {id} accepts via server and publishes its progress packet");
            player.AcceptQuest(id);
            check(player.CurrentQuests.Count(q => q.Index == id) == 1, $"Quest {id} is not accepted twice");

            if (def.KillTasks.Count > 0 || def.ItemTasks.Count > 0)
            {
                Visit(finish);
                player.FinishQuest(id);
                check(Active(id) && !player.CompletedQuests.Contains(id), $"Quest {id} rejects incomplete progress");
            }
            foreach (var task in def.KillTasks)
                for (int i = 0; i < task.Count; i++)
                    player.CheckGroupQuestKill(task.Monster);
            foreach (var task in def.ItemTasks)
                for (int i = 0; i < task.Count; i++)
                {
                    check(player.CheckGroupQuestItem(world.CreateFreshItem(task.Item)), $"Quest {id} accepts its actual quest drop");
                    if (id != 26 || i != 4) continue;
                    var prior = player.CompletedQuests.ToArray();
                    player.Info = RoundTrip(player.Info);
                    var restored = player.CurrentQuests.Single(q => q.Index == 26);
                    restored.Init(player);
                    check(restored.ItemTaskCount.Single().Count == 5 && !restored.Completed
                        && player.CompletedQuests.SequenceEqual(prior), "Log in with 5/10 Poison Sacks and prior quest history intact");
                    player.FinishQuest(26);
                    check(Active(26), "Restored partial progress does not allow an early hand-in");
                }
            foreach (var carry in def.CarryItems)
                check(player.Info.QuestInventory.Where(x => x?.Info == carry.Item).Sum(x => x.Count) == carry.Count,
                    $"Quest {id} supplies original quest carry items");

            Visit(finish, false);
            player.FinishQuest(id);
            check(Active(id), $"Quest {id} refuses out-of-range hand-in");
            if (give != finish)
            {
                Visit(give);
                // A different nearby NPC cannot supply the finish. If both are
                // visible and within range, Crystal deliberately authorizes the
                // correct recipient even without its dialogue selected.
                npcs[finish].VisibleLog.Remove(player.Info.Index);
                player.FinishQuest(id);
                check(Active(id), $"Quest {id} does not resolve through a visible non-recipient");
            }
            Visit(finish);
            player.FinishQuest(id, def.SelectRewards.Count > 0 ? 0 : -1);
            check(!Active(id) && player.CompletedQuests.Count(x => x == id) == 1,
                $"Quest {id} completes once with the expected recipient");
            check(player.Account.Gold == beforeGold + (uint)(def.GoldReward * Settings.DropRate)
                && player.Experience == beforeXP + (uint)(def.ExpReward * Settings.ExpRate)
                && player.Account.Credit == beforeCredit + def.CreditReward, $"Quest {id} preserves the configured reward amounts");
            if (id >= 155)
                check(def.GoldReward == 0 && def.ExpReward == 0 && def.CreditReward == 0 && AccountItems() == beforeItems
                    && def.Description.Count > 0 && def.CompletionDescription.Count > 0, $"Quest {id} is readable and pays nothing");
            if (id == 37)
                check(player.Info.Inventory.Any(x => x?.Info.Name == "BrokenSword" && x.Count == 1),
                    "Wine delivery awards the one stock BrokenSword despite terminal padding in its source");
            if (id == 26)
                check(player.Info.Inventory.Any(x => x?.Info.Name == "StrongLeatherBelt"),
                    "Antidote awards its original belt after ten quest drops");
            player.FinishQuest(id);
            Visit(give);
            player.AcceptQuest(id);
            check(!Active(id) && player.CompletedQuests.Count(x => x == id) == 1, $"Quest {id} cannot pay twice");
        }

        var completed = RoundTrip(player.Info);
        check(completed.CompletedQuests.SequenceEqual(player.CompletedQuests) && completed.CurrentQuests.Count == 0,
            "Both original chains and authored favours persist as completed across character save/reload");

        world.SaveDB();
        check(world.LoadDB() && world.QuestInfoList.Count == 157 && world.GetQuestInfo(157).CompletionDescription.Count > 0,
            "Read an upgraded saved world without duplicating quests or losing embedded prose");

        var peterPath = Path.Combine(Settings.NPCPath, "BichonProvince", "BichonWall", "MirGuide.txt");
        File.AppendAllText(peterPath, "\n; Operator edit\n");
        check(world.LoadDB(), "Open customized world");
        var peter = world.NPCInfoList.Single(x => x.Index == 37);
        var peterLines = File.ReadAllLines(peterPath);
        check(ReferenceEquals(world.QuestRepairs.LinkNpc(peter, peterLines), peterLines)
            && File.ReadAllText(peterPath).Contains("Operator edit"), "Custom Peter is not modified or supplemented");
        var annePath = Path.Combine(Settings.NPCPath, "BichonProvince", "BichonWall", "Clothing.txt");
        File.AppendAllText(annePath, "\n; Operator edit\n");
        File.Copy(pristine, "Server.MirDB", true);
        check(world.LoadDB() && world.GetQuestInfo(155) == null && world.GetQuestInfo(156) == null && world.GetQuestInfo(157) == null,
            "Do not repurpose story IDs when an endpoint has been customized");

        foreach (var relative in new[] { "BichonWall/MirGuide.txt", "BichonWall/Clothing.txt" })
        {
            var path = Path.Combine("BichonProvince", relative);
            File.Copy(Path.Combine(jev, "Envir", "NPCs", path), Path.Combine(Settings.NPCPath, path), true);
        }
        var unrelated = Path.Combine(Settings.NPCPath, "BichonProvince", "BichonWall", "Potion1.txt");
        var foreign = Path.Combine(Settings.EnvirPath, "custom-quest-links.txt");
        File.WriteAllText(unrelated, "[@MAIN]\n#SAY\nOperator quest.\n#INSERT [custom-quest-links.txt]\n");
        File.WriteAllText(foreign, "[Quests]\n26\n-26\n");
        var inserted = NPCScript.ProbeQuestLinks(File.ReadAllLines(unrelated)).ToArray();
        check(inserted.SequenceEqual(new[] { 26, -26 }), "Preflight sees the same expanded signed quest links as the normal parser");
        check(world.LoadDB(), "Read the operator's inserted-link world");
        var guarded = world.QuestRepairs.LinkNpc(world.GetNPCInfo(37), File.ReadAllLines(peterPath));
        var peterOffers = NPCScript.ProbeQuestLinks(guarded.ToArray()).ToArray();
        check(!peterOffers.Contains(26) && peterOffers.Contains(51), "An operator's inserted link takes precedence over the matching stock chain only");
        check(world.GetQuestInfo(155) != null, "The unrelated authored quests remain enabled");

        world.GetQuestInfo(155).Name = "Operator-owned 155";
        world.SaveDB();
        check(world.LoadDB() && world.GetQuestInfo(155).Name == "Operator-owned 155",
            "Keep the operator's replacement definition at an otherwise reserved ID");
        var restoredAnne = world.NPCInfoList.Single(n => n.Index == 50);
        check(!NPCScript.ProbeQuestLinks(world.QuestRepairs.LinkNpc(restoredAnne, File.ReadAllLines(annePath)).ToArray()).Contains(156),
            "A saved authored 156 never reverts to the known stock dangling Anne link");

        player.Connection.Disconnect(0);
        foreach (var npc in npcs.Values)
        {
            world.NPCs.Remove(npc);
            world.Scripts.Remove(npc.ScriptID);
        }
    }
}
