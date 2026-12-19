// SPDX-License-Identifier: GPL-3.0-only
// Exercise the real packet reader and purchase handler with in-memory guilds.
using System.Runtime.CompilerServices;
using Server.Library.MirDatabase;
using Server.MirDatabase;
using Server.MirEnvir;
using Server.MirObjects;
using C = ClientPackets;
using S = ServerPackets;

int checks = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    checks++;
}

const string owner = "East Court";
const int price = 2_250_000;
Packet.IsServer = true;
var request = new C.PurchaseGuildTerritory { Owner = owner }.GetPacketBytes().ToArray();
var next = new C.GuildTerritoryPage().GetPacketBytes().ToArray();
Check(BitConverter.ToInt16(request, 2) == 148, "C148 must retain its wire ID");
Check(Packet.ReceivePacket(request[..^1], out var rest) == null && rest.SequenceEqual(request[..^1]),
    "An incomplete purchase must wait for the rest of its frame");
var decoded = Packet.ReceivePacket(request.Concat(next).ToArray(), out rest);
Check(decoded is C.PurchaseGuildTerritory { Owner: owner }, "Server must decode C148 and preserve the seller name");
Check(rest.SequenceEqual(next) && Packet.ReceivePacket(rest, out _) is C.GuildTerritoryPage,
    "A following directory request must survive purchase decoding");

TestPlayer Leader(int id, string guildName)
{
    var p = (TestPlayer)RuntimeHelpers.GetUninitializedObject(typeof(TestPlayer));
    p.Packets = new();
    p.Info = new CharacterInfo { Index = id, Name = $"Leader{id}" };
    p.MyGuild = new GuildObject(new GuildInfo(p, guildName) { GuildIndex = id, NeedSave = false });
    p.MyGuildRank = p.MyGuild.Ranks[0];
    return p;
}

var buyer = Leader(1, "West");
var seller = Leader(2, owner);
var from = seller.MyGuild;
var to = buyer.MyGuild;
var court = new GTMap { Index = 7, Key = 625, Owner = owner, Price = price };
Envir.Main.GTMapList.Add(court);
from.GTIndex = court.Index;
from.GTKey = court.Key;
from.GTRent = DateTime.Now.AddDays(3);
from.GTPrice = price;
from.Gold = 300;
to.Gold = price + 100;

void Refuse(string reason, string target = owner)
{
    var before = (from.Gold, to.Gold, from.GTIndex, to.GTIndex, court.Owner, court.Price, court.Key);
    buyer.PurchaseGuildTerritory(target);
    Check(before == (from.Gold, to.Gold, from.GTIndex, to.GTIndex, court.Owner, court.Price, court.Key),
        $"Unexpected transfer for {reason}");
    Check(!buyer.Packets.Concat(seller.Packets).OfType<S.GuildStorageGoldChange>().Any(),
        $"Unexpected balance message for {reason}");
}

court.Owner = "None";
Refuse("unowned rental", "None");
court.Owner = "Missing";
Refuse("missing guild", "Missing");
court.Owner = owner;
var duplicate = new GTMap { Index = 8, Owner = owner };
Envir.Main.GTMapList.Add(duplicate);
Refuse("ambiguous seller");
Envir.Main.GTMapList.Remove(duplicate);
from.GTKey++;
Refuse("stale key");
from.GTKey = court.Key;
from.GTPrice++;
Refuse("stale price");
from.GTPrice = court.Price;
from.GTRent = DateTime.Now.AddDays(-1);
Refuse("expired lease");
from.GTRent = DateTime.Now.AddDays(3);
from.GTBegin = DateTime.Now.AddDays(1);
Refuse("pending lease");
from.GTBegin = DateTime.MinValue;
court.Price = from.GTPrice = 0;
Refuse("withdrawn listing");
court.Price = from.GTPrice = 1;
Refuse("below minimum");
court.Price = from.GTPrice = price;
from.Gold = uint.MaxValue - price + 1;
Refuse("seller balance overflow");
from.Gold = 300;
buyer.MyGuildRank = null;
Refuse("missing buyer rank");
buyer.MyGuildRank = new GuildRank { Index = 1 };
Refuse("non-leader");
buyer.MyGuildRank = to.Ranks[0];
to.Gold = price - 1;
Refuse("insufficient balance");
to.Gold = price + 100;
to.GTRent = DateTime.Now.AddDays(1);
Refuse("buyer already owns territory");
to.GTRent = DateTime.MinValue;

var earliestAccess = DateTime.Now.AddDays(1);
buyer.PurchaseGuildTerritory(((C.PurchaseGuildTerritory)decoded).Owner);
Check(from.Gold == price + 300 && to.Gold == 100, "Both balances must settle at the listed price");
Check(buyer.Packets.OfType<S.GuildStorageGoldChange>().Single() is { Type: 2, Amount: price } &&
      seller.Packets.OfType<S.GuildStorageGoldChange>().Single() is { Type: 3, Amount: price },
    "Send both guilds their respective balance receipts");
Check(from.NeedSave && to.NeedSave, "Both guilds must participate in the next incremental save");
Check(from.GTIndex == -1 && !from.HasGT && from.GTPrice == 0 && court.Owner == to.Name &&
      court.Price == 0 && to.GTIndex == court.Index && court.Key == to.GTKey && to.GTBegin >= earliestAccess,
    "Move the lease, clear the sale and preserve the 24-hour wait");
buyer.Packets.Clear();
seller.Packets.Clear();
Refuse("duplicate purchase");
Console.WriteLine($"Guild territory checks passed ({checks})");

sealed class TestPlayer : PlayerObject
{
    public List<Packet> Packets;
    public override void Enqueue(Packet p) => Packets.Add(p);
    public override void ReceiveChat(string text, ChatType type) { }
}
