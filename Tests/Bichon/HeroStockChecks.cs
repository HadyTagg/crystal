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

internal static class HeroStockChecks
{
    private sealed class CastingPlayer : PlayerObject
    {
        public void Complete(DelayedAction action) => CompleteMagic(action.Params);
    }

    internal static void Run(Envir world, Action<bool, string> check)
    {
        var fireBounce = world.GetItemInfo("FireBounce");
        check(fireBounce is { Index: 1639, Shape: 154, Image: 3641, RequiredAmount: 15, Price: 5000 }
            && world.ItemIndex == 1639, "Exact Fire Bounce definition and allocation");
        check(world.MagicInfoList.Single(m => m.Spell == Spell.FireBounce).Need1 == 2000,
            "Fire Bounce uses unchanged native skill");
        var magicInfo = world.MagicInfoList.Single(m => m.Spell == Spell.Blink);
        check(magicInfo.Range == 9 && world.GetItemInfo("Blink").Index == 1013 &&
            world.GetItemInfo("FastMove").Shape == 54, "Blink and Fast Move stay separate");
        var originalShop = world.GameShopList.ToArray();
        check(originalShop.Length == 105 && world.GameshopIndex == 107, "Started with the exact stock catalogue");
        world.GameshopLog.Add(108, 3);
        BichonGameShop.ApplyEggOffers(world);
        check(world.GameShopList.SequenceEqual(originalShop), "Do not reuse a historical GameShop ID");
        world.GameshopLog.Remove(108);
        var stockRow = originalShop.Single(g => g.GIndex == 54);
        stockRow.GoldPrice++;
        BichonGameShop.ApplyEggOffers(world);
        check(world.GameShopList.SequenceEqual(originalShop), "Do not change a customized native catalogue");
        stockRow.GoldPrice--;
        var blocking = new CharacterInfo();
        blocking.GSpurchases.Add(109, 1);
        world.CharacterList.Add(blocking);
        BichonGameShop.ApplyEggOffers(world);
        check(world.GameShopList.SequenceEqual(originalShop), "Respect character purchase history as well");
        world.CharacterList.Remove(blocking);
        // This is the actual startup account and history loader, not a manual catalogue injection.
        world.LoadAccounts();
        var eggs = world.GameShopList.Skip(105).ToArray();
        check(world.GameshopIndex == 113 && world.GameShopList.Take(105).SequenceEqual(originalShop)
            && eggs.Select(g => g.GIndex).SequenceEqual(Enumerable.Range(108, 6))
            && eggs.Select(g => g.ItemIndex).SequenceEqual(new[] { 944, 945, 946, 948, 949, 950 })
            && eggs.All(g => g.GoldPrice == 1500000 && g.CanBuyGold && !g.CanBuyCredit && g.CreditPrice == 0
                && g.Count == 1 && g.Stock == 0 && g.Class == "All" && g.Category == "Creature"),
            "Startup retains all 105 original rows and offers exactly six unlimited gold-only eggs");
        check(originalShop.Where(g => g.ItemIndex is >= 941 and <= 951).Select(g => g.ItemIndex)
            .SequenceEqual(new[] { 942, 947, 951 }) && originalShop.Where(g => g.ItemIndex is 942 or 947 or 951)
            .All(g => g.GoldPrice == 2970000 && g.CreditPrice == 14999 && g.CanBuyCredit && g.CanBuyGold),
            "Chick, Black Kitten and Frog retain both original prices");

        NPCObject Spawn(int id)
        {
            var info = world.NPCInfoList.Single(n => n.Index == id);
            var map = new Map(world.MapInfoList.Single(m => m.Index == info.MapIndex));
            var npc = new NPCObject(info) { CurrentMap = map };
            map.NPCs.Add(npc);
            return npc;
        }
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        using var socket = listener.AcceptTcpClient();
        listener.Stop();
        var player = new RecordingSightPlayer
        {
            Info = new CharacterInfo { Index = 973, Name = "StockCheck", Class = MirClass.Wizard, Gender = MirGender.Female, Level = 14 },
            Account = new AccountInfo { Gold = 2000000 },
            Connection = new MirConnection(77698, socket),
            Stats = new Stats { [Stat.BagWeight] = 60000 },
            MaxExperience = long.MaxValue
        };
        player.Report = new Reporting(player);
        player.Info.Mount = new MountInfo(player);
        void Open(NPCObject npc, string key)
        {
            player.CurrentMap = npc.CurrentMap;
            player.CurrentLocation = npc.CurrentLocation;
            npc.CheckVisible(player, true);
            player.CallNPC(npc.ObjectID, NPCScript.MainKey);
            player.CallNPC(npc.ObjectID, key);
        }
        var board = Spawn(35);
        player.Info.MaximumHeroCount = 2;
        player.Info.Heroes = new[] {
            new HeroInfo(new ClientPackets.NewHero { Name = "Briar", Class = MirClass.Warrior }) { Index = 453 },
            new HeroInfo(new ClientPackets.NewHero { Name = "Thorne", Class = MirClass.Taoist }) { Index = 454 }
        };
        player.CurrentHero = player.Info.Heroes[0];
        Open(board, "[@MANAGEHERO]");
        var roster = player.Packets.OfType<S.ManageHeroes>().Last();
        check(roster.MaximumCount == 2 && roster.CurrentHero.Index == 453 && roster.Heroes.Length == 1
            && roster.Heroes[0].Index == 454, "Board sends native current and stored heroes");
        player.Info.Heroes[1] = null;
        Open(board, "[@MANAGEHERO]");
        roster = player.Packets.OfType<S.ManageHeroes>().Last();
        check(roster.Heroes.Length == 1 && roster.Heroes[0] == null,
            "Explicit visit refreshes even on the same connection and clears stale storage");

        var andy = Spawn(58);
        Open(andy, "[@BUY]");
        var andyStock = player.Packets.OfType<S.NPCGoods>().Last();
        check(andyStock.Rate == 1F && andyStock.List.Select(good => good.ItemIndex).SequenceEqual(new[] {941,943})
            && andyStock.List.All(good => good.Info.Price == 500000), "Andy offers only his two unchanged original eggs");
        world.CharacterList.Add(player.Info);
        player.Account.Credit = 20000;
        player.Account.Gold = 1499999;
        player.GameshopBuy(108, 1, 1);
        check(player.Account.Gold == 1499999 && player.Info.Mail.Count == 0, "Insufficient gold cannot buy the egg");
        player.Account.Gold = 2000000;
        player.GameshopBuy(108, 1, 0);
        check(player.Account.Credit == 20000 && player.Account.Gold == 2000000 && player.Info.Mail.Count == 0,
            "Credits cannot buy the relocated gold-only egg");
        player.GameshopBuy(108, 1, 1);
        var mail = player.Info.Mail.Single();
        check(mail.Sender == "Gameshop" && mail.Items.Single().ItemIndex == 944 && mail.Items.Single().Count == 1
            && player.Account.Gold == 500000 && player.Account.Credit == 20000 && world.GameshopLog[108] == 1,
            "Native GameShop purchase debits the exact gold and mails one egg");
        check(!mail.Collected, "Stock GameShop attachments require parcel collection");
        player.CollectMail(mail.MailID);
        check(mail.Items.Count == 1, "Inbox cannot bypass the stock parcel gate");
        Open(Spawn(32), "[@COLLECTPARCEL]");
        check(mail.Collected, "InnKeeper Mary's normal parcel route releases the purchased egg");
        player.CollectMail(mail.MailID);
        check(mail.Items.Count == 0, "Native mailbox attachment collection moves the egg to Bag");
        var owned = player.Info.Inventory.Single(item => item?.ItemIndex == 944);
        var skeleton = eggs.Single(g => g.GIndex == 108);
        player.Info.Level = 34;
        player.UseItem(owned.UniqueID);
        check(player.Info.IntelligentCreatures.Count == 0 && player.Info.Inventory.Contains(owned),
            "Level 34 cannot hatch a level-35 egg");
        player.Info.Level = 35;
        player.UseItem(owned.UniqueID);
        check(player.Info.IntelligentCreatures.Single().PetType == IntelligentCreatureType.BabySkeleton
            && !player.Info.Inventory.Contains(owned), "Level 35 hatches the exact creature through UseItem");
        var duplicate = world.CreateFreshItem(skeleton.Info);
        player.Info.Inventory[6] = duplicate;
        player.UseItem(duplicate.UniqueID);
        check(player.Info.IntelligentCreatures.Count == 1 && player.Info.Inventory.Contains(duplicate),
            "A duplicate does not consume its egg");

        var steven = Spawn(45);
        Open(steven, "[@BUYSELL]");
        var spellBooks = player.Packets.OfType<S.NPCGoods>().Last();
        var book = spellBooks.List.Single(item => item.ItemIndex == 1639);
        var blink = spellBooks.List.Single(item => item.ItemIndex == 1013);
        check(spellBooks.Rate == 1F && book.Info.Price == 5000 && blink.Info.Price == 100000
            && spellBooks.List.All(item => item.ItemIndex != 1015), "Verified Steven stock and prices");
        player.Stats[Stat.BagWeight] = 60000;
        player.BuyItem(book.UniqueID, 1, PanelType.Buy);
        var study = player.Info.Inventory.Single(item => item?.ItemIndex == 1639);
        check(player.Account.Gold == 495000, "Normal Buy charges 5,000 for Fire Bounce");
        player.Info.Level = 14;
        player.UseItem(study.UniqueID);
        check(player.GetMagic(Spell.FireBounce) == null && player.Info.Inventory.Contains(study),
            "Cannot learn early");
        player.Info.Level = 15;
        player.Info.Class = MirClass.Taoist;
        player.UseItem(study.UniqueID);
        check(player.GetMagic(Spell.FireBounce) == null && player.Info.Inventory.Contains(study),
            "Non-Wizards cannot learn it");
        player.Info.Class = MirClass.Wizard;
        player.UseItem(study.UniqueID);
        check(player.GetMagic(Spell.FireBounce)?.Spell == Spell.FireBounce && !player.Info.Inventory.Contains(study),
            "Female Wizard learns the original Fire Bounce through normal UseItem");
        player.Stats[Stat.BagWeight] = 60000;
        player.BuyItem(blink.UniqueID, 1, PanelType.Buy);
        var blinkStudy = player.Info.Inventory.Single(item => item?.ItemIndex == 1013);
        check(player.Account.Gold == 395000, "Normal Buy charges 100,000 for Blink");
        player.Info.Level = 40;
        player.UseItem(blinkStudy.UniqueID);
        check(player.GetMagic(Spell.Blink) == null && player.Info.Inventory.Contains(blinkStudy),
            "Blink keeps the existing book level gate");
        player.Info.Level = 41;
        player.UseItem(blinkStudy.UniqueID);
        check(player.GetMagic(Spell.Blink)?.Spell == Spell.Blink && !player.Info.Inventory.Contains(blinkStudy),
            "Crystal grants Blink 151, not Fast Move 54");
        check(player.GetMagic(Spell.FastMove) == null, "Fast Move did not become a fallback");

        var battlefield = new Map(world.MapInfoList.First(map => map.FileName == "0"));
        check(battlefield.Load(), "Load actual Bichon map for the stock attack handler");
        var centre = Enumerable.Range(318, 14).SelectMany(x => Enumerable.Range(260, 13).Select(y => new Point(x, y)))
            .First(tile => Enumerable.Range(0, 3).All(dx => battlefield.ValidPoint(tile.X + dx, tile.Y)));
        var caster = new CastingPlayer { Info = player.Info, Account = player.Account, Connection = player.Connection,
            CurrentMap = battlefield, CurrentLocation = centre, Stats = new Stats { [Stat.MP] = 100, [Stat.MinMC] = 5, [Stat.MaxMC] = 5 } };
        caster.Info.Mount = new MountInfo(caster);
        caster.MP = 100;
        caster.GetMagic(Spell.FireBounce).CastTime = -10000;
        var observer = new RecordingSightPlayer { Info = new CharacterInfo(), CurrentMap = battlefield, CurrentLocation = centre };
        battlefield.Players.Add(observer);
        var live = new LinkedList<MapObject>();
        caster.Node = live.AddLast(caster);
        var definition = world.MonsterInfoList.First(info => info.Name == "Hen");
        MonsterObject Target(int offset)
        {
            var target = MonsterObject.GetMonster(definition);
            target.CurrentMap = battlefield;
            target.CurrentLocation = new Point(centre.X + offset, centre.Y);
            target.HP = 500;
            target.Stats[Stat.HP] = 500;
            target.ArmourRate = target.DamageRate = 1;
            target.Node = live.AddLast(target);
            battlefield.AddObject(target);
            return target;
        }
        var firstTarget = Target(1);
        var secondTarget = Target(2);
        caster.Magic(Spell.FireBounce, MirDirection.Right, firstTarget.ObjectID, firstTarget.CurrentLocation);
        var initial = observer.Packets.OfType<S.ObjectMagic>().Single(packet => packet.Spell == Spell.FireBounce);
        var delayed = caster.ActionList.Single(action => action.Type == DelayedType.Magic);
        check(initial.Cast && initial.TargetID == firstTarget.ObjectID && caster.MP == 95
            && (MapObject)delayed.Params[2] == firstTarget, "Native cast announces its exact first target and uses five mana");
        caster.Complete(delayed);
        var next = observer.Packets.OfType<S.ObjectProjectile>().Single(packet => packet.Spell == Spell.FireBounce);
        check(next.Source == firstTarget.ObjectID && next.Destination == secondTarget.ObjectID
            && firstTarget.HP < 500 && secondTarget.HP == 500, "Server applies first damage and announces exact bounce");
        caster.Complete(caster.ActionList.Last());
        check(secondTarget.HP < 500 && observer.Packets.OfType<S.ObjectProjectile>().Count() == 1,
            "Rank-zero Fire Bounce strikes two targets only");

        foreach (var npc in new[] {board, steven, andy})
        {
            var path = Path.Combine(Settings.NPCPath, npc.Info.FileName + ".txt");
            var stock = File.ReadAllBytes(path);
            File.AppendAllText(path, "\n;Fixture operator edit\n");
            var script = NPCScript.Get(npc.ScriptID);
            script.LoadInfo();
            check(!script.NPCPages.Any(p => p.Key.Equals("[@MANAGEHERO]", StringComparison.OrdinalIgnoreCase))
                && !script.Goods.Any(good => good.ItemIndex is 1639 or 1013 or 944),
                $"Custom {npc.Name} is untouched");
            File.WriteAllBytes(path, stock);
        }

        // Learnings and hatched pets use the stock character persistence format.
        // The roster was fixture-only; it is tested above via real packets.
        player.Info.MaximumHeroCount = 0;
        player.Info.Heroes = Array.Empty<HeroInfo>();
        player.Info.CurrentHeroIndex = 0;
        player.Info.CreationIP = "127.0.0.1";
        using (var buffer = new MemoryStream())
        using (var writer = new BinaryWriter(buffer))
        {
            player.Info.Save(writer);
            writer.Flush();
            buffer.Position = 0;
            using var reader = new BinaryReader(buffer);
            var restored = new CharacterInfo(reader, Envir.Version, Envir.CustomVersion);
            check(restored.Magics.Select(magic => magic.Spell).ToHashSet().SetEquals(new[] {Spell.FireBounce, Spell.Blink})
                && restored.IntelligentCreatures.Single().PetType == IntelligentCreatureType.BabySkeleton,
                "Stock account persistence retains learned Fire Bounce, Blink and the hatched pet");
        }
        world.SaveDB();
        check(world.LoadDB() && world.ItemInfoList.Count(x => x.Index == 1639) == 1 &&
            world.GetItemInfo("FireBounce").Price == 5000, "Fire Bounce definition persists without duplicating on reload");
        world.GameshopLog.Clear();
        world.LoadAccounts();
        check(world.GameshopIndex == 113 && world.GameShopList.Count == 111
            && world.GameShopList.Select(row => row.GIndex).Distinct().Count() == 111
            && world.GameShopList.Count(row => row.GIndex == 108 && row.ItemIndex == 944) == 1,
            "GameShop save and account/world reload do not duplicate or renumber the six rows");

    }
}
