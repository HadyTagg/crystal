// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;

namespace Server.MirEnvir;

internal static class BichonGameShop
{
    private const int StockSize = 105;
    private const int StockIndex = 107;
    private const uint EggPrice = 1500000;
    private const string StockOfferHash = "2AA9BAD890DA0CA9D6CD993BF3AA721CBF23E6A88E3061FC84802A068D0A9F17";
    private static readonly (int Id, short Shape, string Name)[] Eggs =
    {
        (944, 3, "SkeletonEgg"), (945, 4, "BaekdonEgg"), (946, 5, "WimaenEgg"),
        (948, 7, "BabyDragonEgg"), (949, 8, "OlympicEgg"), (950, 9, "SnowManEgg")
    };

    internal static void ApplyEggOffers(Envir world)
    {
        // Do not overwrite a custom catalogue or reuse old product IDs. Saved
        // copies already containing the six offers also bypass this migration.
        if (world.GameshopIndex != StockIndex || world.GameShopList.Count != StockSize
            || world.GameshopLog.Keys.Any(id => id > StockIndex)
            || world.CharacterList.Any(ch => ch.GSpurchases.Keys.Any(id => id > StockIndex))
            || !MatchesStock(world.GameShopList) || !BichonHeroStock.HasStockAndy(world))
            return;

        var offers = new List<GameShopItem>(Eggs.Length);
        for (var i = 0; i < Eggs.Length; i++)
        {
            var egg = Eggs[i];
            var item = world.GetItemInfo(egg.Name);
            if (item == null || item.Index != egg.Id || item.Name != egg.Name
                || item.Type != ItemType.Pets || item.Shape != egg.Shape || item.Price != EggPrice
                || item.RequiredType != RequiredType.Level || item.RequiredAmount != 35
                || item.RequiredClass != RequiredClass.None || item.RequiredGender != RequiredGender.None
                || item.StackSize != 1 || item.Bind != (BindMode.DontSell | BindMode.DestroyOnDrop))
                return;

            offers.Add(new GameShopItem
            {
                ItemIndex = item.Index, Info = item, GIndex = StockIndex + i + 1,
                GoldPrice = EggPrice, CanBuyGold = true, CreditPrice = 0, CanBuyCredit = false,
                Count = 1, Class = "All", Category = "Creature", Stock = 0, Date = world.Now
            });
        }

        world.GameShopList.AddRange(offers);
        world.GameshopIndex = StockIndex + offers.Count;
    }

    private static bool MatchesStock(List<GameShopItem> catalogue)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        foreach (var item in catalogue.OrderBy(item => item.GIndex))
        {
            // Compare the entire original offer catalogue; Date is display-only.
            writer.Write(item.ItemIndex);
            writer.Write(item.GIndex);
            writer.Write(item.GoldPrice);
            writer.Write(item.CreditPrice);
            writer.Write(item.Count);
            writer.Write(item.Class);
            writer.Write(item.Category);
            writer.Write(item.Stock);
            writer.Write(item.iStock);
            writer.Write(item.Deal);
            writer.Write(item.TopItem);
            writer.Write(item.CanBuyCredit);
            writer.Write(item.CanBuyGold);
        }
        writer.Flush();
        return Convert.ToHexString(SHA256.HashData(data.ToArray())) == StockOfferHash;
    }
}
