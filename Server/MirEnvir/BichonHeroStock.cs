// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Server.MirDatabase;

namespace Server.MirEnvir;

internal static class BichonHeroStock
{
    private const int FireBounceBookId = 1639; // first unused ID after the highest bundled Jev item
    private const string FireBounceBookName = "FireBounce";
    private static readonly (int Id, short Shape, string Name)[] Eggs =
    {
        (944, 3, "SkeletonEgg"), (945, 4, "BaekdonEgg"), (946, 5, "WimaenEgg"),
        (948, 7, "BabyDragonEgg"), (949, 8, "OlympicEgg"), (950, 9, "SnowManEgg")
    };

    private static bool StockRole(NPCInfo npc, int id, int map, int x, int y, ushort image, string file, string name) =>
        npc != null && npc.Index == id && npc.MapIndex == map && npc.Location == new Point(x, y)
        && npc.Image == image && npc.Name == name && npc.FileName == "BichonProvince/BichonWall/" + file
        && npc.Rate == 100 && npc.FlagNeeded == 0 && npc.MinLev == 0 && npc.MaxLev == 0
        && npc.ClassRequired == "" && !npc.TimeVisible && npc.Conquest == 0;

    private static bool StockBoard(NPCInfo npc) => StockRole(npc, 35, 1, 334, 259, 45, "Board", "BichonWall_Board");
    private static bool StockSteven(NPCInfo npc) => StockRole(npc, 45, 6, 5, 8, 2, "BookStore", "Librarian_Steven");
    private static bool StockAndy(NPCInfo npc) => StockRole(npc, 58, 8, 17, 16, 25, "PetStore", "PetMaster_Andy");

    private static bool StockBook(ItemInfo item, int id, Spell spell, int level, uint price, string name) =>
        item != null && item.Index == id && item.Name == name && item.Type == ItemType.Book
        && item.Shape == (short)spell && item.Image == 3641 && item.RequiredType == RequiredType.Level
        && item.RequiredClass == RequiredClass.Wizard && item.RequiredGender == RequiredGender.None
        && item.RequiredAmount == level && item.Price == price && item.StackSize == 1;

    internal static void ApplyItems(Envir world)
    {
        var steven = world.NPCInfoList.FirstOrDefault(StockSteven);
        if (steven == null || !BichonPatches.IsRecognizedQuestNpc(
                Path.Combine(Settings.NPCPath, steven.FileName + ".txt"), ""))
            return;

        if (!StockBook(world.GetItemInfo("GreatFireBall"), 993, Spell.GreatFireBall, 15, 5000, "GreatFireBall")
            || !world.MagicInfoList.Any(m => m.Spell == Spell.FireBounce && m.Name == FireBounceBookName && m.Level1 == 15))
            return;

        // An occupied ID, customised name or another book for the same spell takes priority.
        if (world.ItemInfoList.Any(item => item.Index == FireBounceBookId ||
            item.Name.Equals(FireBounceBookName, StringComparison.OrdinalIgnoreCase) ||
            (item.Type == ItemType.Book && item.Shape == (short)Spell.FireBounce)))
            return;
        // Do not reuse an index allocated (even if subsequently removed) by an operator.
        if (world.ItemIndex >= FireBounceBookId || world.ItemInfoList.Any(item => item.Index > FireBounceBookId))
            return;

        world.ItemInfoList.Add(new ItemInfo
        {
            Index = FireBounceBookId, Name = FireBounceBookName, Type = ItemType.Book,
            Shape = (short)Spell.FireBounce, RequiredAmount = 15, RequiredClass = RequiredClass.Wizard,
            RequiredGender = RequiredGender.None, Image = 3641, Weight = 1, Durability = 14, Price = 5000,
            RandomStatsId = byte.MaxValue, ToolTip = "Sends fire leaping from one nearby enemy to another."
        });
        world.ItemIndex = FireBounceBookId;
    }

    internal static List<string> ApplyLines(string path, NPCInfo npc, List<string> lines, Envir world)
    {
        bool board = StockBoard(npc), andy = StockAndy(npc), steven = StockSteven(npc);
        if (!(board || andy || steven) || path != Path.Combine(Settings.NPCPath, npc.FileName + ".txt")
            || !BichonPatches.IsRecognizedQuestNpc(path, ""))
            return lines;

        if (board)
        {
            int link = lines.IndexOf("<<Create Hero/@CreateHero/Green>>");
            if (link >= 0 && !lines.Any(line => line.Contains("@ManageHero", StringComparison.OrdinalIgnoreCase)))
            {
                lines.Insert(link + 1, "<Manage Heroes/@ManageHero>");
                // Include a real page: Crystal only dispatches native special actions for parsed pages.
                lines.AddRange(new[] { "", "[@ManageHero]", "#SAY", "Here is the company you keep.",
                    "", "<Back/@Main>   <Close/@Exit>" });
            }
            return lines;
        }

        int trade = lines.FindIndex(line => line.Equals("[Trade]", StringComparison.OrdinalIgnoreCase));
        if (trade < 0) return lines;
        int next = lines.FindIndex(trade + 1, line => line.StartsWith('['));
        if (next < 0) next = lines.Count;
        var additions = new List<string>();
        if (andy)
        {
            foreach (var egg in Eggs)
            {
                var item = world.GetItemInfo(egg.Name);
                if (item != null && item.Index == egg.Id && item.Type == ItemType.Pets && item.Shape == egg.Shape
                    && item.Price == 1500000 && item.RequiredType == RequiredType.Level && item.RequiredAmount == 35
                    && item.RequiredClass == RequiredClass.None && item.RequiredGender == RequiredGender.None)
                    additions.Add(egg.Name);
            }
        }
        else
        {
            if (StockBook(world.GetItemInfo(FireBounceBookName), FireBounceBookId, Spell.FireBounce, 15,
                    5000, FireBounceBookName))
                additions.Add(FireBounceBookName);
            if (StockBook(world.GetItemInfo("Blink"), 1013, Spell.Blink, 41, 100000, "Blink"))
                additions.Add("Blink");
        }
        lines.InsertRange(next, additions.Where(name => !lines.Skip(trade + 1).Take(next - trade - 1)
            .Any(line => line.Split(' ')[0].Equals(name, StringComparison.OrdinalIgnoreCase))).ToArray());
        return lines;
    }
}
